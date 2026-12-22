using System.Security.Cryptography;

namespace Scm.Core;
// Artwork is immutable and shared across profiles; history and recycle-bin references remain valid.
public static class ArtworkStore
{
    public const string Prefix = "scm-artwork:";
    static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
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
    public static bool IsManaged(string path) => path.StartsWith(Prefix, StringComparison.Ordinal);
    public static string Resolve(string dataRoot, string reference)
    {
        var name = reference[Prefix.Length..];
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[0-9a-f]{64}\.[a-z0-9]+\z") || !Extensions.Contains(Path.GetExtension(name)))
            throw new InvalidDataException("Invalid managed artwork reference.");
        if (string.IsNullOrWhiteSpace(dataRoot))
            throw new InvalidOperationException("Artwork storage is not initialized.");
        return Path.Combine(dataRoot, "Artwork", name);
    }

    internal static bool Matches(string path, string name)
    {
        if (!File.Exists(path))
            return false;
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Cannot verify a linked image.");
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase);
    }

    public static void Repair(string root, string reference, string source)
    {
        var destination = Resolve(root, reference);
        var directory = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Cannot repair linked artwork storage.");
        var temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (new FileInfo(source).Length > 128L * 1024 * 1024)
                throw new InvalidDataException("Artwork exceeds 128 MiB.");
            File.Copy(source, temp);
            if (!Matches(temp, Path.GetFileName(destination)) || !HasImageSignature(temp, Path.GetExtension(destination)))
                throw new InvalidDataException("Choose the exact original image. The selected file has different contents.");
            File.Move(temp, destination, true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public static string Copy(string dataRoot, string collectionRoot, string reference, bool keepMissing = false)
    {
        if (string.IsNullOrWhiteSpace(reference))
            return reference;
        if (IsManaged(reference))
        {
            var existing = Resolve(dataRoot, reference);
            if (!keepMissing && !File.Exists(existing))
                throw new FileNotFoundException("Managed artwork not found.", existing);
            if (File.Exists(existing) && !Matches(existing, Path.GetFileName(existing)))
                throw new InvalidDataException("Managed artwork is damaged. Repair the original image first.");
            return reference;
        }

        string source;
        try
        {
            source = Paths.Resolve(collectionRoot, reference);
        }
        catch (InvalidOperationException)when (keepMissing)
        {
            return reference;
        }

        if (!File.Exists(source))
        {
            if (keepMissing)
                return reference;
            throw new FileNotFoundException("Artwork file not found.", source);
        }

        var ext = Path.GetExtension(source).ToLowerInvariant();
        if (!Extensions.Contains(ext))
        {
            if (keepMissing)
                return reference;
            throw new InvalidDataException("Unsupported artwork format: " + ext);
        }

        if (new FileInfo(source).Length > 128L * 1024 * 1024)
        {
            if (keepMissing)
                return reference;
            throw new InvalidDataException("Artwork exceeds 128 MiB.");
        }

        var dir = Path.Combine(dataRoot, "Artwork");
        Directory.CreateDirectory(dir);
        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Cannot write linked artwork storage.");
        var temp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.Copy(source, temp);
            if (new FileInfo(temp).Length > 128L * 1024 * 1024)
            {
                if (keepMissing)
                    return reference;
                throw new InvalidDataException("Artwork exceeds 128 MiB.");
            }

            if (!HasImageSignature(temp, ext))
            {
                if (keepMissing)
                    return reference;
                throw new InvalidDataException("File content does not match the artwork format.");
            }

            string hash;
            using (var stream = File.OpenRead(temp))
                hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            ext = ext switch { ".jpeg" => ".jpg", ".tiff" => ".tif", _ => ext };
            var name = hash + ext;
            var destination = Path.Combine(dir, name);
            if (!Matches(destination, name))
                File.Move(temp, destination, true);
            return Prefix + name;
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    // Header checks are intentionally cheap; the viewer still handles decode failures.
    static bool HasImageSignature(string path, string ext)
    {
        using var stream = File.OpenRead(path);
        var b = new byte[256];
        int n = stream.Read(b, 0, b.Length);
        bool At(int pos, params byte[] bytes) => n >= pos + bytes.Length && b.AsSpan(pos, bytes.Length).SequenceEqual(bytes);
        bool Text(int pos, string text) => At(pos, System.Text.Encoding.ASCII.GetBytes(text));
        return ext switch
        {
            ".png" => At(0, 137, 80, 78, 71, 13, 10, 26, 10),
            ".jpg" or ".jpeg" => At(0, 255, 216, 255),
            ".bmp" => Text(0, "BM"),
            ".gif" => Text(0, "GIF87a") || Text(0, "GIF89a"),
            ".tif" or ".tiff" => At(0, 73, 73, 42, 0) || At(0, 77, 77, 0, 42) || At(0, 73, 73, 43, 0) || At(0, 77, 77, 0, 43),
            ".webp" => Text(0, "RIFF") && Text(8, "WEBP"),
            ".avif" => Text(4, "ftyp") && (Text(8, "avif") || Text(8, "avis") || Enumerable.Range(4, Math.Max(0, n / 4 - 4)).Any(i => Text(i * 4, "avif") || Text(i * 4, "avis"))),
            ".ico" => At(0, 0, 0, 1, 0) && n >= 6 && (b[4] != 0 || b[5] != 0),
            _ => false
        };
    }

    public static void Collect(CatalogueItem work, Func<string, string> copy)
    {
        work.Cover = copy(work.Cover);
        work.Previews = work.Previews.Select(copy).ToList();
    }

    public static void Collect(PartyProfile profile, Func<string, string> copy)
    {
        profile.Portrait = copy(profile.Portrait);
        profile.SmallLogo = copy(profile.SmallLogo);
        profile.FullLogo = copy(profile.FullLogo);
    }
}
