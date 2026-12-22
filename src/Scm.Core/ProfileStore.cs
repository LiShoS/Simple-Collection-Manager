using Microsoft.Data.Sqlite;

namespace Scm.Core;
public static class ProfileStore
{
    static void RejectLink(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Linked profiles cannot be managed.");
    }

    public sealed record Session(string Name, Library Database, Preferences Settings);
    static readonly StringComparer NamesComparer = StringComparer.OrdinalIgnoreCase;
    public static string DirectoryFor(string root, string name)
    {
        ProfileName.Validate(name);
        return Path.Combine(root, "Profiles", name);
    }

    public static string[] Names(string root)
    {
        if (File.Exists(Path.Combine(root, "Library.db")) || File.Exists(Path.Combine(root, "Settings.json")) || File.Exists(Path.Combine(root, "Settings.json.bak")))
            throw new InvalidDataException("This data folder uses an unsupported storage layout. Choose a new SCM data folder.");
        var profiles = Path.Combine(root, "Profiles");
        var names = new List<string>();
        if (Directory.Exists(profiles))
        {
            RejectLink(profiles);
            names.AddRange(Directory.GetDirectories(profiles).Select(x => Path.GetFileName(x)!).OrderBy(x => x));
        }
        if (names.Distinct(NamesComparer).Count() != names.Count)
            throw new InvalidDataException("Duplicate library names in the data folder.");
        return names.ToArray();
    }

    public static string? StartupName(string root)
    {
        SettingsRecovery.RecoverPending(root);
        var marker = Path.Combine(root, "ActiveProfile.txt");
        if (File.Exists(marker)) return File.ReadAllText(marker).Trim();
        return Names(root).FirstOrDefault();
    }

    internal static string ExistingDatabase(string root, string name)
    {
        var dir = DirectoryFor(root, name);
        RejectLink(dir);
        var path = Path.Combine(dir, "Library.db");
        if (!File.Exists(path) || new FileInfo(path).Length == 0)
            throw new FileNotFoundException("The selected library database is missing or empty.", path);
        RejectLink(path);
        return path;
    }

    static Session Load(string root, string name)
    {
        var dir = DirectoryFor(root, name);
        var db = new Library(ExistingDatabase(root, name));
        var settings = Preferences.Load(Path.Combine(dir, "Settings.json"));
        CatalogueSettings.Apply(settings, db.ReadCatalogueSettings());
        db.PrimeActiveSnapshot(db.All());
        return new(name, db, settings);
    }

    static Session Activate(string root, Session session)
    {
        var marker = Path.Combine(root, "ActiveProfile.txt");
        var tmp = marker + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, session.Name);
            File.Move(tmp, marker, true);
            return session;
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    public static Session Open(string root, string name, Preferences? create = null)
    {
        ProfileName.Validate(name);
        SettingsRecovery.RecoverPending(root);
        var existing = Names(root).FirstOrDefault(x => NamesComparer.Equals(x, name));
        if (create == null)
            return Activate(root, Load(root, existing ?? throw new ArgumentException("Library not found.")));
        if (existing != null)
            throw new ArgumentException("Library already exists.");
        var profiles = Directory.CreateDirectory(Path.Combine(root, "Profiles")).FullName;
        RejectLink(profiles);
        var stage = Path.Combine(root, ".new-" + Guid.NewGuid().ToString("N"));
        var target = Path.Combine(profiles, name);
        try
        {
            _ = new Library(Path.Combine(stage, "Library.db"), create);
            create.Save(Path.Combine(stage, "Settings.json"));
            Directory.Move(stage, target);
            try { return Activate(root, Load(root, name)); }
            catch
            {
                Directory.Move(target, stage);
                throw;
            }
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
        }
    }

    // Only return a new session when the caller's active library changed.
    public static Session? Manage(string root, string active, string source, string op, string name)
    {
        ProfileName.Validate(source);
        SettingsRecovery.RecoverPending(root);
        var names = Names(root);
        if (!names.Contains(source) || !names.Contains(active))
            throw new ArgumentException("Library not found.");
        var from = DirectoryFor(root, source);
        RejectLink(from);
        var profiles = Directory.CreateDirectory(Path.Combine(root, "Profiles")).FullName;
        RejectLink(profiles);
        if (op == "delete")
        {
            if (names.Length < 2)
                throw new InvalidOperationException("Keep at least one library. Create another before deleting this one.");
            // Establish a working successor before moving any files.
            Session? successor = null;
            if (active == source)
            {
                foreach (var other in names.Where(n => n != source))
                {
                    try { successor = Load(root, other); break; }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or SqliteException or UnauthorizedAccessException)
                    {
                        DiagnosticLog.Write(root, "Open replacement library", ex);
                    }
                }
                if (successor == null)
                    throw new InvalidOperationException("Open or create another working library before deleting this one.");
            }
            var removed = Directory.CreateDirectory(Path.Combine(root, "RemovedProfiles")).FullName;
            RejectLink(removed);
            return Relocate(root, from, Path.Combine(removed, source + "-" + Guid.NewGuid().ToString("N")),
                () => successor == null ? null : Activate(root, successor));
        }

        ProfileName.Validate(name);
        if (names.Any(n => NamesComparer.Equals(n, name) && !(op == "rename" && n == source)))
            throw new ArgumentException("Library already exists.");
        var target = Path.Combine(profiles, name);
        if (op == "rename")
        {
            if (source == name) return null;
            return Relocate(root, from, target, () => active == source ? Activate(root, Load(root, name)) : null);
        }

        if (op != "duplicate")
            throw new ArgumentException("Invalid library action.");
        var stage = Path.Combine(root, ".copy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            var db = Path.Combine(from, "Library.db");
            RejectLink(db);
            var copy = Path.Combine(stage, "Library.db");
            using (var src = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            using (var dst = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = copy, Pooling = false }.ToString()))
            {
                src.Open();
                dst.Open();
                src.BackupDatabase(dst);
            }

            Library.ValidateBackupFile(copy);
            foreach (var file in new[]
            {
                "Settings.json",
                "Settings.json.bak"
            }

            )
            {
                var path = Path.Combine(from, file);
                if (File.Exists(path))
                {
                    RejectLink(path);
                    File.Copy(path, Path.Combine(stage, file));
                }
            }

            Directory.Move(stage, target);
        }
        finally
        {
            if (Directory.Exists(stage))
                Directory.Delete(stage, true);
        }
        return null;
    }

    static Session? Relocate(string root, string from, string target, Func<Session?> finish)
    {
        // Use an intermediate directory for case-only renames on Windows.
        {
            var temporary = NamesComparer.Equals(from, target)
                ? Path.Combine(root, ".rename-" + Guid.NewGuid().ToString("N")) : target;
            Directory.Move(from, temporary);
            try
            {
                if (temporary != target) Directory.Move(temporary, target);
                return finish();
            }
            catch
            {
                if (!Directory.Exists(temporary)) Directory.Move(target, temporary);
                Directory.Move(temporary, from);
                throw;
            }
        }

    }
}
