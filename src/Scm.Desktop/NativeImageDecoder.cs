using System.IO;
using System.Windows.Media.Imaging;
using Scm.Core;

namespace Scm.Desktop;
internal static class NativeImageDecoder
{
    static readonly object CacheLock = new();
    static readonly SemaphoreSlim ThumbnailWorkers = new(2);
    static readonly Dictionary<(string, int, long, long), (BitmapSource Image, long Used, long Bytes)> cache = new();
    const long BitmapCacheLimit = 64L * 1024 * 1024;
    static long clock, cacheBytes;
    public static async Task<BitmapSource?> LoadThumbnailAsync(string root, string path, int width, CancellationToken token)
    {
        await ThumbnailWorkers.WaitAsync(token);
        try
        {
            return await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                return LoadImageAt(root, path, width);
            }, token);
        }
        finally
        {
            ThumbnailWorkers.Release();
        }
    }

    static BitmapSource? LoadImageAt(string root, string path, int width)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;
            path = Paths.Resolve(root, path);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > 128L * 1024 * 1024)
                return null;
            var key = (path, width, info.LastWriteTimeUtc.Ticks, info.Length);
            bool cacheable = width > 0 && width <= 480;
            if (cacheable)
                lock (CacheLock)
                {
                    if (cache.TryGetValue(key, out var hit))
                    {
                        cache[key] = (hit.Image, ++clock, hit.Bytes);
                        return hit.Image;
                    }
                }

            using var stream = File.OpenRead(path);
            var b = Decode(stream, width);
            if (cacheable)
            {
                long size = (long)b.PixelWidth * b.PixelHeight * Math.Max(4, (b.Format.BitsPerPixel + 7) / 8);
                if (size <= BitmapCacheLimit / 4)
                    lock (CacheLock)
                    {
                        if (cache.Remove(key, out var old))
                            cacheBytes -= old.Bytes;
                        while (cache.Count >= 256 || cacheBytes + size > BitmapCacheLimit)
                        {
                            var oldest = cache.MinBy(x => x.Value.Used);
                            cacheBytes -= oldest.Value.Bytes;
                            cache.Remove(oldest.Key);
                        }

                        cache[key] = (b, ++clock, size);
                        cacheBytes += size;
                    }
            }

            return b;
        }
        catch
        {
            return null;
        }
    }

    public static BitmapSource Decode(Stream stream, int width = 0)
    {
        int height = 0;
        if (stream.CanSeek)
        {
            var start = stream.Position;
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            var frame = decoder.Frames[0];
            ImageBounds.Check(frame.PixelWidth, frame.PixelHeight);
            if (width > 0 && Math.Max(frame.PixelHeight, frame.PixelWidth) <= width)
                width = 0;
            if (width > 0 && frame.PixelHeight > frame.PixelWidth)
            {
                height = width;
                width = 0;
            }

            stream.Position = start;
        }

        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        if (width > 0)
            b.DecodePixelWidth = width;
        else if (height > 0)
            b.DecodePixelHeight = height;
        b.StreamSource = stream;
        b.EndInit();
        b.Freeze();
        return b;
    }
}
