using Microsoft.Data.Sqlite;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Scm.Core;
// A portable snapshot of the entire SCM data directory (not original assigned media).
// Never writes to live database files or traverses junctions/symlinks.
public static class BackupService
{
    const int BackupVersion = 8;
    public sealed record BackupReport(IReadOnlyList<string> SkippedDamagedArtwork);
    public static BackupReport Create(string dataRoot, string destination)
    {
        var root = Path.GetFullPath(dataRoot);
        var output = Path.GetFullPath(destination);
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (output.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || string.Equals(root, output, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Save the backup outside the active SCM data folder.");
        if (!Path.GetExtension(output).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a ZIP backup file.");
        var stage = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        var profileNames = BackupProfiles.Discover(root);
        SettingsRecovery.RequireClean(root);
        var requiredArtwork = new HashSet<string>(StringComparer.Ordinal);
        var skippedArtwork = new List<string>();
        void Require(string reference)
        {
            if (ArtworkStore.IsManaged(reference))
                requiredArtwork.Add(Path.GetFileName(ArtworkStore.Resolve(root, reference)));
        }

        try
        {
            using (var zip = ZipFile.Open(stage, ZipArchiveMode.Create))
            {
                bool Safe(string p) => (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0;
                void Add(string source, string name, bool optional = false, bool scanSettings = false)
                {
                    if (optional)
                    {
                        try
                        {
                            File.GetAttributes(source);
                        }
                        catch (FileNotFoundException)
                        {
                            return;
                        }
                    }

                    if (!Safe(source))
                        throw new IOException("Backup cannot follow a linked file: " + name);
                    using var file = File.OpenRead(source);
                    var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                    using var stream = entry.Open();
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    using var captured = scanSettings ? new MemoryStream() : null;
                    var buffer = new byte[65536];
                    int n;
                    while ((n = file.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        stream.Write(buffer, 0, n);
                        hash.AppendData(buffer, 0, n);
                        captured?.Write(buffer, 0, n);
                    }

                    manifest.Add(name, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
                    if (captured != null)
                    {
                        captured.Position = 0;
                        using var reader = new StreamReader(captured);
                        Preferences.ParseSettings(reader.ReadToEnd());
                    }
                }

                void Database(string dir, string name)
                {
                    var source = Path.Combine(dir, "Library.db");
                    if (!File.Exists(source))
                        throw new FileNotFoundException("Cannot complete backup. Missing or inaccessible profile database: " + source, source);
                    if (!Safe(source))
                        throw new IOException("Backup cannot follow a linked database.");
                    var snapshot = Path.Combine(Path.GetTempPath(), "SCM-backup-" + Guid.NewGuid().ToString("N") + ".db");
                    try
                    {
                        using (var a = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = source, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
                        using (var b = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = snapshot, Pooling = false }.ToString()))
                        {
                            a.Open();
                            b.Open();
                            a.BackupDatabase(b);
                            using var check = b.CreateCommand();
                            check.CommandText = "PRAGMA quick_check";
                            if (!string.Equals(check.ExecuteScalar()?.ToString(), "ok", StringComparison.Ordinal))
                                throw new InvalidDataException("Database backup integrity check failed.");
                        }

                        // Use the exact catalogue snapshot, not potentially changed live data.
                        Library.ScanArtworkReferences(snapshot, Require);
                        Add(snapshot, name + "Library.db");
                    }
                    finally
                    {
                        if (File.Exists(snapshot))
                            File.Delete(snapshot);
                    }
                }

                void Profile(string dir, string name)
                {
                    if (!Safe(dir))
                        throw new IOException("Backup cannot follow a linked profile.");
                    Database(dir, name);
                    foreach (var settingsName in new[]
                    {
                        "Settings.json",
                        "Settings.json.bak"
                    }

                    )
                    {
                        var settings = Path.Combine(dir, settingsName);
                        Add(settings, name + settingsName, true, scanSettings: true);
                    }
                }

                Add(Path.Combine(root, "ActiveProfile.txt"), "ActiveProfile.txt", true);
                Add(Path.Combine(root, "custom.css"), "custom.css", true);
                Add(Path.Combine(root, "Templates.json"), "Templates.json", true);
                foreach (var name in profileNames)
                    Profile(Path.Combine(root, "Profiles", name), "Profiles/" + name + "/");
                var artwork = Path.Combine(root, "Artwork");
                if (Directory.EnumerateFileSystemEntries(root).Any(p => Path.GetFileName(p).Equals("Artwork", StringComparison.OrdinalIgnoreCase)))
                {
                    if (!Safe(artwork))
                        throw new IOException("Backup cannot follow linked artwork.");
                    foreach (var file in Directory.EnumerateFiles(artwork))
                    {
                        var name = Path.GetFileName(file);
                        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[0-9a-f]{64}\.[a-z0-9]+\z"))
                            continue;
                        // Damaged files that no included profile/settings/history references
                        // cannot prevent saving otherwise recoverable catalogues. Retain all
                        // valid images, and never remove anything from the live store.
                        if (!requiredArtwork.Contains(name) && !ArtworkStore.Matches(file, name))
                        {
                            skippedArtwork.Add(name);
                            continue;
                        }

                        Add(file, "Artwork/" + name);
                    }
                }

                if (!manifest.Keys.Any(k => k.EndsWith("/Library.db", StringComparison.Ordinal)))
                    throw new InvalidDataException("No catalogue was found.");
                using var writer = new StreamWriter(zip.CreateEntry("SCM-backup-manifest.json").Open());
                writer.Write(JsonSerializer.Serialize(new { version = BackupVersion, created = DateTimeOffset.UtcNow, profiles = profileNames, skippedDamagedArtwork = skippedArtwork, files = manifest }));
            }

            Verify(stage);
            if (!new HashSet<string>(profileNames, StringComparer.OrdinalIgnoreCase).SetEquals(BackupProfiles.Discover(root)))
                throw new IOException("The profile list changed during backup. Try again.");
            File.Move(stage, output, true);
            return new BackupReport(skippedArtwork.AsReadOnly());
        }
        finally
        {
            if (File.Exists(stage))
                File.Delete(stage);
        }
    }

    public static void Verify(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        VerifyArchive(zip);
    }

    static void VerifyArchive(ZipArchive zip, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        const long maxTotal = 64L * 1024 * 1024 * 1024;
        const long maxEntry = 16L * 1024 * 1024 * 1024;
        if (zip.Entries.Count > 250000) throw new InvalidDataException("Too many backup entries.");
        long total = 0;
        foreach (var candidate in zip.Entries)
        {
            if (candidate.Length > maxEntry || candidate.Length > maxTotal - total)
                throw new InvalidDataException("Backup exceeds extraction limits.");
            total += candidate.Length;
        }
        var entry = zip.GetEntry("SCM-backup-manifest.json") ?? throw new InvalidDataException("Missing backup manifest.");
        if (entry.Length > 64L * 1024 * 1024) throw new InvalidDataException("Backup manifest is too large.");
        using var input = entry.Open();
        using var manifest = JsonDocument.Parse(input);
        if (manifest.RootElement.GetProperty("version").GetInt32() != BackupVersion)
            throw new InvalidDataException("Unsupported backup format.");
        var properties = manifest.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
        if (properties.Distinct(StringComparer.OrdinalIgnoreCase).Count() != properties.Length)
            throw new InvalidDataException("Duplicate backup manifest property.");
        var files = manifest.RootElement.GetProperty("files");
        var listed = files.EnumerateObject().Select(f => f.Name).ToArray();
        var actual = zip.Entries.Where(e => e.FullName != "SCM-backup-manifest.json").Select(e => e.FullName).ToArray();
        if (listed.Distinct(StringComparer.OrdinalIgnoreCase).Count() != listed.Length || zip.Entries.Select(e => e.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != zip.Entries.Count || !new HashSet<string>(listed, StringComparer.Ordinal).SetEquals(actual) || zip.Entries.Count != listed.Length + 1)
            throw new InvalidDataException("Unexpected, missing or duplicate archive entries.");
        if (!files.EnumerateObject().Any(f => f.Name.EndsWith("/Library.db", StringComparison.Ordinal)))
            throw new InvalidDataException("No catalogue in backup.");
        var required = new HashSet<string>(StringComparer.Ordinal);
        void Require(string reference)
        {
            if (!ArtworkStore.IsManaged(reference))
                return;
            var name = Path.GetFileName(ArtworkStore.Resolve("SCM", reference));
            required.Add("Artwork/" + name);
        }

        foreach (var file in files.EnumerateObject())
        {
            cancellation.ThrowIfCancellationRequested();
            var parts = file.Name.Split('/');
            if (file.Name.Contains('\\') || file.Name.StartsWith('/') || parts.Any(s => s.Length == 0 || s.EndsWith('.') || s.EndsWith(' ') || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) || file.Name.Contains(':'))
                throw new InvalidDataException("Unsafe backup entry.");
            bool ProfileFile(string name) => name is "Library.db" or "Settings.json" or "Settings.json.bak";
            if (!(parts.Length == 1 && (parts[0] is "ActiveProfile.txt" or "custom.css" or "Templates.json") || parts.Length == 3 && parts[0] == "Profiles" && ProfileFile(parts[2]) || parts.Length == 2 && parts[0] == "Artwork" && System.Text.RegularExpressions.Regex.IsMatch(parts[1], @"\A[0-9a-f]{64}\.[a-z0-9]+\z")))
                throw new InvalidDataException("Unexpected backup file: " + file.Name);
            var item = zip.GetEntry(file.Name) ?? throw new InvalidDataException("Missing backup entry.");
            using var data = item.Open();
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            long remaining = item.Length;
            int count;
            while ((count = data.Read(buffer,0,buffer.Length)) != 0) {
                cancellation.ThrowIfCancellationRequested();
                if (count > remaining) throw new InvalidDataException("Archive entry exceeds declared length.");
                digest.AppendData(buffer,0,count); remaining -= count;
            }
            if (remaining != 0) throw new InvalidDataException("Truncated archive entry.");
            var hash = Convert.ToHexString(digest.GetHashAndReset()).ToLowerInvariant();
            if (hash != file.Value.GetString())
                throw new InvalidDataException("Backup checksum mismatch: " + file.Name);
            if (parts[0] == "Artwork" && hash != Path.GetFileNameWithoutExtension(parts[1]))
                throw new InvalidDataException("Damaged managed artwork. Open Storage maintenance to repair " + parts[1]);
            if (file.Name == "Templates.json") { using var reader = new StreamReader(item.Open()); TemplateStore.Parse(reader.ReadToEnd()); }
            if (parts[^1] == "Library.db")
            {
                var db = Path.Combine(Path.GetTempPath(), "SCM-art-check-" + Guid.NewGuid().ToString("N") + ".db");
                try
                {
                    ExtractBounded(item,db,cancellation);
                    Library.ValidateBackupFile(db);
                    Library.ScanArtworkReferences(db, Require);
                }
                finally
                {
                    if (File.Exists(db))
                        File.Delete(db);
                }
            }
            else if (parts[^1] is "Settings.json" or "Settings.json.bak")
            {
                using var settings = new StreamReader(item.Open());
                Preferences.ParseSettings(settings.ReadToEnd());
            }
        }

        required.ExceptWith(actual);
        if (required.Count > 0)
            throw new InvalidDataException($"Missing {required.Count} managed image(s), including {required.First()}. Open Storage maintenance to repair.");
        BackupProfiles.Verify(zip, manifest.RootElement, listed);
    }

    static void ExtractBounded(ZipArchiveEntry entry,string path,CancellationToken cancellation)
    {
        using var input = entry.Open();
        using var output = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        var buffer = new byte[81920];
        long remaining = entry.Length;
        int count;
        while ((count = input.Read(buffer,0,buffer.Length)) != 0) {
            cancellation.ThrowIfCancellationRequested();
            if (count > remaining) throw new InvalidDataException("Archive entry exceeds declared length.");
            output.Write(buffer,0,count); remaining -= count;
        }
        if (remaining != 0) throw new InvalidDataException("Truncated archive entry.");
    }

    public static void Extract(string archive, string destination, CancellationToken cancellation = default)
    {
        var target = Path.GetFullPath(destination);
        if (Directory.Exists(target) || File.Exists(target))
            throw new IOException("Restore destination must not exist.");
        var stage = target + ".stage-" + Guid.NewGuid().ToString("N");
        try
        {
            using var zip = ZipFile.OpenRead(archive);
            VerifyArchive(zip,cancellation);
            var drive = new DriveInfo(Path.GetPathRoot(target)!);
            if (drive.AvailableFreeSpace < zip.Entries.Sum(e=>e.Length)) throw new IOException("Insufficient free space for restore.");
            Directory.CreateDirectory(stage);
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName == "SCM-backup-manifest.json")
                    continue;
                var file = Path.GetFullPath(Path.Combine(stage, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
                if (!file.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Unsafe restore path.");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                ExtractBounded(entry,file,cancellation);
            }

            foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith("/Library.db", StringComparison.Ordinal)))
            {
                cancellation.ThrowIfCancellationRequested();
                Library.ValidateBackupFile(Path.Combine(stage, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
            }
            cancellation.ThrowIfCancellationRequested();
            Directory.Move(stage, target);
        }
        finally
        {
            if (Directory.Exists(stage))
                Directory.Delete(stage, true);
        }
    }
}
