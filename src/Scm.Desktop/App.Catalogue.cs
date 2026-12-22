using System.IO;
using Scm.Core;

namespace Scm.Desktop;
public partial class App
{
    public static void CollectArtwork(CatalogueItem w, CatalogueItem? previous = null)
    {
        var old = new HashSet<string>(previous == null ? Array.Empty<string>() : previous.Previews.Append(previous.Cover), StringComparer.OrdinalIgnoreCase);
        CustomList.Collect(w, Pref.EditorProfile(w.Type), p => ArtworkStore.Copy(DataDir, Pref.Root, p, ArtworkStore.IsManaged(p)));
        ArtworkStore.Collect(w, p => ArtworkStore.Copy(DataDir, Pref.Root, p, old.Contains(p)));
    }

    public static void CollectArtwork(PartyProfile p, PartyProfile? previous = null)
    {
        var old = new HashSet<string>(previous == null ? Array.Empty<string>() : new[] { previous.Portrait, previous.SmallLogo, previous.FullLogo }, StringComparer.OrdinalIgnoreCase);
        ArtworkStore.Collect(p, v => ArtworkStore.Copy(DataDir, Pref.Root, v, old.Contains(v)));
    }

    public static void RestoreCatalogue(string source)
    {
        var db = Db;
        var next = CatalogueSettings.Clone(Pref);
        // Validate the staged catalogue before replacing the active database.
        db.Restore(source, staged =>
        {
            CatalogueSettings.Apply(next, staged.ReadCatalogueSettings());
        });
        Pref = next; // Layout is unchanged; catalogue settings are authoritative in SQLite.
    }

    public static void CommitCatalogue(IEnumerable<CatalogueItem> works, Preferences next, string label, bool insertOnly = false, string? copyFrom = null, string? settingsTransaction = null, IReadOnlySet<string>? recycledIds = null)
    {
        Db.SaveMany(works, insertOnly, label, next, copyFrom, settingsTransaction,recycledIds);
        Pref = next;
    }

    public static void ReplaceLayoutPreferences(Preferences next)
    {
        next.Save(SettingsFile);
        Pref = next;
    }

    public static bool ReplayCatalogue(bool redo)
    {
        var changed = redo ? Db.Redo() : Db.Undo();
        if (changed)
        {
            var next = CatalogueSettings.Clone(Pref);
            CatalogueSettings.Apply(next, Db.ReadCatalogueSettings());
            Pref = next;
        }

        return changed;
    }

    public static string ActiveProfile { get; private set; } = "Default";
    public static string ProfileDir => DirectoryFor(ActiveProfile);
    public static string SettingsFile => Path.Combine(ProfileDir, "Settings.json");

    static string DirectoryFor(string name) => ProfileStore.DirectoryFor(DataDir, name);
    public static string[] ProfileNames() => ProfileStore.Names(DataDir);

    public static void EnsureBackupDestination(string path)
    {
        var full = Path.GetFullPath(path);
        if (!new[]
        {
            ".db",
            ".bak"
        }.Contains(Path.GetExtension(full), StringComparer.OrdinalIgnoreCase))
            throw new IOException("Backups must use a .db or .bak extension.");
        if (ProfileNames().Any(n => string.Equals(Path.GetFullPath(Path.Combine(DirectoryFor(n), "Library.db")), full, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Choose a backup file, not a live profile database.");
    }

    static void Adopt(ProfileStore.Session session)
    {
        ActiveProfile = session.Name;
        Pref = session.Settings;
        Db = session.Database;
    }

    public static void SwitchProfile(string name, bool create = false, Preferences? initial = null) =>
        Adopt(ProfileStore.Open(DataDir, name, create ? initial ?? new Preferences() : null));

    public static void ManageProfile(string source, string operation, string name)
    {
        if (ProfileStore.Manage(DataDir, ActiveProfile, source, operation, name) is { } updated)
            Adopt(updated);
    }

    public static Preferences Pref { get; private set; } = new();
    public static Library Db { get; private set; } = null !;
}
