using System.Text.Json;
namespace Scm.Core;

// Global journal: shared templates and per-library files have a single recovery owner.
public static class SettingsRecovery
{
    public sealed record Journal(string Id, string Profile, byte[]? Settings, byte[]? Backup, byte[]? Templates);
    static string JournalPath(string root) => Path.Combine(root, "Settings.pending.json");
    static string Stage(string root, string id) => Path.Combine(root, ".settings-" + id);
    static byte[]? Read(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;
    static void AtomicWrite(string path, byte[] bytes)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(true); }
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static void RequireClean(string root)
    {
        if (File.Exists(JournalPath(root))) throw new IOException("An interrupted settings change must be recovered first.");
    }

    public static string Begin(string root, string dir)
    {
        RequireClean(root);
        string name = Path.GetFileName(dir);
        if (!Path.GetFullPath(dir).Equals(Path.GetFullPath(ProfileStore.DirectoryFor(root, name)), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid settings transaction profile.");
        var j = new Journal(Guid.NewGuid().ToString("N"), name, Read(Path.Combine(dir,"Settings.json")),
            Read(Path.Combine(dir,"Settings.json.bak")), Read(Path.Combine(root,"Templates.json")));
        AtomicWrite(JournalPath(root), JsonSerializer.SerializeToUtf8Bytes(j));
        return j.Id;
    }

    static Journal? Pending(string root)
    {
        var path = JournalPath(root);
        if (!File.Exists(path)) return null;
        var j = JsonSerializer.Deserialize<Journal>(File.ReadAllBytes(path)) ?? throw new InvalidDataException("Invalid settings journal.");
        if (!Guid.TryParseExact(j.Id, "N", out _) || !ProfileName.IsValid(j.Profile))
            throw new InvalidDataException("Invalid settings transaction identity.");
        return j;
    }

    public static string StageArtwork(string root, string id, string collectionRoot, string reference)
    {
        if (ArtworkStore.IsManaged(reference) || string.IsNullOrWhiteSpace(reference))
            return ArtworkStore.Copy(root, collectionRoot, reference, ArtworkStore.IsManaged(reference));
        if (Pending(root)?.Id != id) throw new InvalidOperationException("Settings transaction is no longer active.");
        return ArtworkStore.Copy(Stage(root,id), collectionRoot, reference);
    }

    public static void PublishArtwork(string root, string id)
    {
        if (Pending(root)?.Id != id) throw new InvalidOperationException("Settings transaction is no longer active.");
        var artwork = Path.Combine(Stage(root,id), "Artwork");
        if (!Directory.Exists(artwork)) return;
        // Publication precedes the database commit, so committed references always exist.
        // Once published, immutable files may be shared or referenced by external backups.
        foreach (var file in Directory.EnumerateFiles(artwork))
        {
            var name = Path.GetFileName(file);
            var reference = ArtworkStore.Prefix + name;
            if (!ArtworkStore.Matches(ArtworkStore.Resolve(root, reference), name))
                ArtworkStore.Repair(root, reference, file);
        }
    }

    public static void RecoverPending(string root)
    {
        var j = Pending(root);
        if (j == null) return;
        var dir = ProfileStore.DirectoryFor(root, j.Profile);
        var dbPath = Path.Combine(dir, "Library.db");
        if (!File.Exists(dbPath)) throw new IOException("Cannot recover settings: the owning library is missing.");
        if (new[] { Path.Combine(root,"Profiles"),dir,dbPath }.Any(p=>File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint)))
            throw new IOException("Cannot recover settings through a linked library path.");
        var db = new Library(dbPath);
        Recover(root, dir, db);
    }

    public static void Recover(string root, string dir, Library db)
    {
        var j = Pending(root);
        if (j == null) return;
        if (!Path.GetFullPath(dir).Equals(Path.GetFullPath(ProfileStore.DirectoryFor(root,j.Profile)), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Settings journal belongs to another library.");
        if (!db.HasSettingsCommit(j.Id))
        {
            void Restore(string target, byte[]? bytes) { if (bytes == null) File.Delete(target); else AtomicWrite(target,bytes); }
            Restore(Path.Combine(dir,"Settings.json"),j.Settings);
            Restore(Path.Combine(dir,"Settings.json.bak"),j.Backup);
            Restore(Path.Combine(root,"Templates.json"),j.Templates);
        }
        // Only delete the private staging directory. Never infer ownership from a shared directory listing.
        var stage = Stage(root,j.Id);
        if (Directory.Exists(stage)) Directory.Delete(stage,true);
        File.Delete(JournalPath(root));
    }
}
