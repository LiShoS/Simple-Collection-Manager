using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using Scm.Core;

namespace Scm.Desktop;
// A read-only session over the one explicitly opened media assignment.
// Zip entries are never extracted to disk; each request opens its own archive handle.
internal sealed class WebReaderSession
{
    const long MaxPage = ImageBounds.MaxCompressed;
    static readonly HashSet<string> Ext = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".bmp",
        ".gif",
        ".tif",
        ".tiff",
        ".webp",
        ".avif",
        ".ico"
    };
    // Browser-native formats bypass WPF's codec limitations. Only explicitly assigned files are served.
    public static string? BrowserMime(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".bmp" => "image/bmp",
        ".webp" => "image/webp",
        ".avif" => "image/avif",
        ".ico" => "image/x-icon",
        ".gif" => "image/gif",
        _ => null
    };
    static byte[] ReadPage(Stream source, long length, CancellationToken token)
    {
        if (length <= 0 || length > MaxPage)
            throw new InvalidDataException("Image is empty or exceeds 128 MiB.");
        var bytes = GC.AllocateUninitializedArray<byte>((int)length);
        int offset = 0;
        while (offset < bytes.Length)
        {
            token.ThrowIfCancellationRequested();
            int n = source.Read(bytes, offset, Math.Min(65536, bytes.Length - offset));
            if (n == 0)
                throw new EndOfStreamException("Image changed or is truncated.");
            offset += n;
        }

        if (source.ReadByte() != -1)
            throw new InvalidDataException("Image length changed while opening.");
        return bytes;
    }

    public static async Task<Stream> ReadBrowserFileAsync(string path, CancellationToken token)
    {
        await Workers.WaitAsync(token);
        try
        {
            return await Task.Run<Stream>(() =>
            {
                using var file = File.OpenRead(path);
                var bytes = ReadPage(file, file.Length, token);
                ImageBounds.Validate(bytes, Path.GetExtension(path));
                return new MemoryStream(bytes, false);
            }, token);
        }
        finally
        {
            Workers.Release();
        }
    }

    static readonly SemaphoreSlim Workers = new(2);
    sealed record Page(string Name, string Path, int? ZipIndex);
    readonly List<Page> pages = new();
    readonly ComicArchiveCache? archiveCache;
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public bool Manga { get; }
    public string[] Names => pages.Select(p => p.Name).ToArray();

    static string Natural(string name) => Regex.Replace(name, @"\d+", m => m.Value.PadLeft(20, '0'));
    public WebReaderSession(string path, bool manga)
    {
        Manga = manga;
        if (Directory.Exists(path))
        {
            foreach (var file in Directory.EnumerateFiles(path).Where(f => Ext.Contains(Path.GetExtension(f))).OrderBy(Natural, StringComparer.OrdinalIgnoreCase))
                pages.Add(new(Path.GetFileName(file), file, null));
        }
        else if (new[]
        {
            ".zip",
            ".cbz"
        }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(path);
            foreach (var item in zip.Entries.Select((entry, i) => (entry, i)).Where(x => Ext.Contains(Path.GetExtension(x.entry.Name)) && x.entry.Length <= MaxPage).OrderBy(x => Natural(x.entry.FullName), StringComparer.OrdinalIgnoreCase))
                pages.Add(new(item.entry.FullName, path, item.i));
        }
        else if (ComicArchive.Supports(path))
        {
            archiveCache = new ComicArchiveCache(path, MaxPage);
            foreach (var page in ComicArchive.Pages(path, Ext, MaxPage).OrderBy(p => Natural(p.Name), StringComparer.OrdinalIgnoreCase))
                pages.Add(new(page.Name, path, page.Index));
        }
        else if (Ext.Contains(Path.GetExtension(path)))
            pages.Add(new(Path.GetFileName(path), path, null));
        if (pages.Count == 0)
            throw new InvalidDataException("No supported images found. Select an image folder, image, ZIP, CBZ, RAR, CBR, 7z or CB7.");
    }

    public async Task<(Stream Content, string Mime)?> ReadAsync(int index, bool thumbnail, CancellationToken token)
    {
        if (index < 0 || index >= pages.Count)
            return null;
        var page = pages[index];
        await Workers.WaitAsync(token);
        try
        {
            return await Task.Run<(Stream Content, string Mime)?>(() =>
            {
                token.ThrowIfCancellationRequested();
                byte[] bytes;
                if (ComicArchive.Supports(page.Path) && page.ZipIndex is int indexInArchive)
                {
                    bytes = archiveCache!.Read(page.Name, indexInArchive, token);
                }
                else
                {
                    using var zip = page.ZipIndex.HasValue ? ZipFile.OpenRead(page.Path) : null;
                    if (zip != null && (page.ZipIndex!.Value >= zip.Entries.Count || zip.Entries[page.ZipIndex.Value].FullName != page.Name))
                        throw new InvalidDataException("The archive changed while open.");
                    using var source = zip != null ? zip.Entries[page.ZipIndex!.Value].Open() : File.OpenRead(page.Path);
                    var length = zip != null ? zip.Entries[page.ZipIndex!.Value].Length : source.Length;
                    bytes = ReadPage(source, length, token);
                }

                ImageBounds.Validate(bytes, Path.GetExtension(page.Name));
                using var mem = new MemoryStream(bytes, false);
                var nativeMime = BrowserMime(page.Name);
                if (nativeMime != null && !thumbnail)
                    return (new MemoryStream(bytes, false), nativeMime);
                System.Windows.Media.Imaging.BitmapSource decoded;
                try
                {
                    decoded = NativeImageDecoder.Decode(mem, thumbnail ? 220 : 0);
                }
                catch (Exception ex)when (nativeMime != null && (ex is NotSupportedException or System.IO.FileFormatException or System.Runtime.InteropServices.COMException))
                {
                    return (new MemoryStream(bytes, false), nativeMime);
                }

                var result = new MemoryStream();
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(decoded));
                encoder.Save(result);
                result.Position = 0;
                return (result, "image/png");
            }, token);
        }
        finally
        {
            Workers.Release();
        }
    }
}
