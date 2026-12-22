using System.Text.RegularExpressions;

namespace Scm.Core;
// Read-only inventory: external backups may refer to apparently unused artwork.
public static class StorageReview
{
    public sealed record ArtworkInventory(long Files, long Bytes, long UnreferencedFiles, long UnreferencedBytes, int Databases, List<string> Missing, List<string> Damaged);
    static readonly Regex Name = new(@"\A[0-9a-f]{64}\.[a-z0-9]+\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Reference = new(@"scm-artwork:([0-9a-f]{64}\.[a-z0-9]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static void CheckPath(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Storage review cannot follow linked files or folders: " + path);
    }

    static bool IsDatabase(string path, string name)
    {
        if (name.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
            return true;
        if (!name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) || name.Equals("Settings.json.bak", StringComparison.OrdinalIgnoreCase))
            return false;
        // A damaged SCM safety copy must still be reported. Other applications
        // can also leave non-SQLite .bak files in a profile directory.
        if (name.StartsWith("Library.db.pre-", StringComparison.OrdinalIgnoreCase))
            return true;
        CheckPath(path);
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[16];
        return stream.ReadAtLeast(header, 16, throwOnEndOfStream: false) == 16 && header.SequenceEqual("SQLite format 3\0"u8);
    }

    public static ArtworkInventory Scan(string root)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int databases = 0;
        void Collect(string json)
        {
            foreach (Match match in Reference.Matches(json))
                seen.Add(match.Groups[1].Value);
        }

        void Profile(string dir)
        {
            CheckPath(dir);
            if (!File.Exists(Path.Combine(dir, "Library.db")))
                throw new InvalidDataException("Missing profile database: " + dir);
            foreach (var path in Directory.EnumerateFiles(dir))
            {
                var name = Path.GetFileName(path);
                if (IsDatabase(path, name))
                {
                    CheckPath(path);
                    Library.ScanArtworkReferences(path, Collect);
                    databases++;
                }
            }
        }

        SettingsRecovery.RequireClean(root);
        var profiles = Path.Combine(root, "Profiles");
        if (Directory.Exists(profiles))
        {
            CheckPath(profiles);
            foreach (var dir in Directory.EnumerateDirectories(profiles))
                Profile(dir);
        }

        var removed = Path.Combine(root, "RemovedProfiles");
        if (Directory.Exists(removed))
        {
            CheckPath(removed);
            foreach (var dir in Directory.EnumerateDirectories(removed))
                Profile(dir);
        }

        if (databases == 0)
            throw new InvalidDataException("No catalogue database found.");
        var missing = new HashSet<string>(seen, StringComparer.OrdinalIgnoreCase);
        var damaged = new List<string>();
        long files = 0, bytes = 0, unused = 0, unusedBytes = 0;
        var artwork = Path.Combine(root, "Artwork");
        if (Directory.Exists(artwork))
        {
            CheckPath(artwork);
            foreach (var path in Directory.EnumerateFiles(artwork))
            {
                var name = Path.GetFileName(path);
                if (!Name.IsMatch(name))
                    continue;
                CheckPath(path);
                missing.Remove(name);
                if (!ArtworkStore.Matches(path, name))
                    damaged.Add(ArtworkStore.Prefix + name);
                long length = new FileInfo(path).Length;
                files++;
                bytes += length;
                if (!seen.Contains(name))
                {
                    unused++;
                    unusedBytes += length;
                }
            }
        }

        return new(files, bytes, unused, unusedBytes, databases, missing.Select(n => ArtworkStore.Prefix + n).ToList(), damaged);
    }
}
