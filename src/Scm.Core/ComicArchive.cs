using SharpCompress.Archives;

namespace Scm.Core;
// Keep member names as metadata. Never resolve them as filesystem paths.
public static class ComicArchive
{
    public static bool Supports(string path) => Path.GetExtension(path).ToLowerInvariant()is ".rar" or ".cbr" or ".7z" or ".cb7";
    public static List<(string Name, int Index)> Pages(string path, ISet<string> extensions, long limit)
    {
        using var archive = ArchiveFactory.OpenArchive(path);
        var pages = new List<(string, int)>();
        int index = 0;
        foreach (var e in archive.Entries)
        {
            if (index >= 100000)
                throw new InvalidDataException("Too many archive entries.");
            if (!e.IsDirectory && e.Key != null && extensions.Contains(Path.GetExtension(e.Key)) && e.Size > 0 && e.Size <= limit)
            {
                if (e.IsEncrypted)
                    throw new InvalidDataException("Password-protected images are unsupported.");
                pages.Add((e.Key, index));
            }

            index++;
        }

        return pages;
    }

    static byte[] ReadMember(Stream stream, long size, long limit, CancellationToken token)
    {
        if (size <= 0 || size > limit)
            throw new InvalidDataException("Invalid page size.");
        var bytes = new byte[checked((int)size)];
        for (int offset = 0; offset < bytes.Length;)
        {
            token.ThrowIfCancellationRequested();
            int count = stream.Read(bytes, offset, Math.Min(65536, bytes.Length - offset));
            if (count == 0)
                throw new EndOfStreamException();
            offset += count;
        }

        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Incorrect archive page size.");
        return bytes;
    }

    public static byte[] Read(string path, string name, int index, long limit, CancellationToken token) => ReadAhead(path, name, index, limit, 0, token)[index].Bytes;
    // Read a requested member and, for solid archives, up to three subsequent
    // image members in the same decoder pass, within the caller's byte budget.
    internal static Dictionary<int, (string Name, byte[] Bytes)> ReadAhead(string path, string name, int index, long limit, long extraBudget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var archive = ArchiveFactory.OpenArchive(path);
        var entries = archive.Entries.Take(100001).ToArray();
        if (entries.Length > 100000 || index < 0 || index >= entries.Length)
            throw new InvalidDataException("Invalid archive page index.");
        var entry = entries[index];
        if (entry.Key != name || entry.IsDirectory || entry.IsEncrypted || entry.Size <= 0 || entry.Size > limit)
            throw new InvalidDataException("Archive changed while open.");
        var result = new Dictionary<int, (string Name, byte[] Bytes)>();
        if (!archive.IsSolid)
        {
            using var stream = entry.OpenEntryStream();
            result[index] = (name, ReadMember(stream, entry.Size, limit, token));
            return result;
        }

        // Directory entries may have a different enumeration order in a solid
        // reader. Match file occurrences, including duplicate names and sizes.
        var indices = new Dictionary<(string Name, long Size), Queue<int>>();
        for (int i = 0; i < entries.Length; i++)
        {
            var item = entries[i];
            if (item.IsDirectory || item.Key == null)
                continue;
            var key = (item.Key, item.Size);
            if (!indices.TryGetValue(key, out var queue))
                indices[key] = queue = new Queue<int>();
            queue.Enqueue(i);
        }

        using var reader = archive.ExtractAllEntries();
        try
        {
            while (reader.MoveToNextEntry())
            {
                token.ThrowIfCancellationRequested();
                var item = reader.Entry;
                if (item.IsDirectory || item.Key == null || !indices.TryGetValue((item.Key, item.Size), out var queue) || queue.Count == 0)
                    continue;
                int current = queue.Dequeue();
                if (current == index)
                {
                    using var stream = reader.OpenEntryStream();
                    result[index] = (name, ReadMember(stream, item.Size, limit, token));
                    if (extraBudget <= 0)
                        break;
                }
                else if (result.ContainsKey(index) && current > index)
                {
                    if (!MediaSelection.IsImage(item.Key) || item.IsEncrypted || item.Size <= 0 || item.Size > limit || item.Size > extraBudget)
                        break;
                    using var stream = reader.OpenEntryStream();
                    result[current] = (item.Key, ReadMember(stream, item.Size, limit, token));
                    extraBudget -= item.Size;
                    if (result.Count >= 4 || extraBudget <= 0)
                        break;
                }
            }
        }
        catch (Exception ex)when (result.ContainsKey(index) && ex is not OperationCanceledException && ex is not OutOfMemoryException)
        {
        // A bad optional read-ahead member must not hide a good requested page.
        }

        if (!result.ContainsKey(index))
            throw new InvalidDataException("Archive page missing.");
        return result;
    }
}

// One cache per open reader. No archive handles survive a request.
// Thumbnail/full requests reuse the same raw member; all reads remain cancellable.
public sealed class ComicArchiveCache
{
    const long Budget = 32L * 1024 * 1024;
    readonly string path;
    readonly long length, limit;
    readonly DateTime stamp;
    readonly SemaphoreSlim gate = new(1, 1);
    readonly Dictionary<int, (string Name, byte[] Bytes)> cache = new();
    readonly LinkedList<int> recent = new();
    long bytes;
    public ComicArchiveCache(string path, long limit)
    {
        this.path = path;
        this.limit = limit;
        var info = new FileInfo(path);
        length = info.Length;
        stamp = info.LastWriteTimeUtc;
    }

    void CheckFile()
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != length || info.LastWriteTimeUtc != stamp)
            throw new InvalidDataException("The archive changed while open. Reopen it.");
    }

    void Touch(int index)
    {
        recent.Remove(index);
        recent.AddLast(index);
    }

    public byte[] Read(string name, int index, CancellationToken token)
    {
        gate.Wait(token);
        try
        {
            CheckFile();
            if (cache.TryGetValue(index, out var found))
            {
                if (found.Name != name)
                    throw new InvalidDataException("Archive page mismatch.");
                Touch(index);
                return found.Bytes;
            }

            var pages = ComicArchive.ReadAhead(path, name, index, limit, Budget / 2, token);
            CheckFile();
            foreach (var pair in pages.OrderBy(pair => pair.Key == index ? 1 : 0))
            {
                if (cache.ContainsKey(pair.Key) || pair.Value.Bytes.LongLength > Budget)
                    continue;
                while (recent.First is { } first && (cache.Count >= 4 || bytes + pair.Value.Bytes.LongLength > Budget))
                {
                    bytes -= cache[first.Value].Bytes.LongLength;
                    cache.Remove(first.Value);
                    recent.RemoveFirst();
                }

                cache[pair.Key] = pair.Value;
                bytes += pair.Value.Bytes.LongLength;
                Touch(pair.Key);
            }

            // Prefer to retain the page just requested, even after read-ahead.
            var target = pages[index];
            if (cache.ContainsKey(index))
                Touch(index);
            return target.Bytes;
        }
        finally
        {
            gate.Release();
        }
    }
}
