namespace Scm.Core;
/// <summary>Recover one unavailable catalogue without opening or overwriting its original until validation succeeds.</summary>
public static class ProfileRecovery
{
    public sealed record Result(string? SafetyCopy, int UnavailableArtwork, string? SettingsWarning);
    static void CheckDirectory(string dir)
    {
        if (Path.Exists(dir) && (!Directory.Exists(dir) || File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)))
            throw new IOException("Cannot recover into linked or invalid directory: " + dir);
    }

    public static Result Restore(string root, string profile, string source)
    {
        ProfileName.Validate(profile);
        root = Path.GetFullPath(root);
        source = Path.GetFullPath(source);
        CheckDirectory(root);
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException(root);
        SettingsRecovery.RecoverPending(root);
        ProfileStore.Names(root);
        var profiles = Path.Combine(root, "Profiles");
        CheckDirectory(profiles);
        if (Directory.Exists(profiles))
            profile = Directory.EnumerateDirectories(profiles).Select(Path.GetFileName).FirstOrDefault(n => string.Equals(n, profile, StringComparison.OrdinalIgnoreCase)) ?? profile;
        var target = Path.Combine(profiles, profile);
        CheckDirectory(target);
        var safetyRoot = Path.Combine(root, "RecoveryCopies");
        var safetyDir = Path.Combine(safetyRoot, profile);
        CheckDirectory(safetyRoot);
        CheckDirectory(safetyDir);
        var destination = Path.Combine(target, "Library.db");
        var staging = Path.Combine(Path.GetTempPath(), "SCM-recovery-" + Guid.NewGuid().ToString("N"));
        bool newTarget = !Directory.Exists(target);
        try
        {
            string database = source;
            string? archiveProfile = null;
            var ext = Path.GetExtension(source).ToLowerInvariant();
            if (ext == ".zip")
            {
                BackupService.Extract(source, staging);
                var archivedProfiles = Path.Combine(staging, "Profiles");
                if (Directory.Exists(archivedProfiles))
                    archiveProfile = Directory.EnumerateDirectories(archivedProfiles).FirstOrDefault(d => string.Equals(Path.GetFileName(d), profile, StringComparison.OrdinalIgnoreCase));

                if (archiveProfile == null || !File.Exists(Path.Combine(archiveProfile, "Library.db")))
                    throw new InvalidDataException("This archive does not contain profile " + profile + ".");
                database = Path.Combine(archiveProfile, "Library.db");
            }
            else if (ext is not (".db" or ".bak"))
                throw new InvalidDataException("Choose a SQLite database backup or full SCM backup ZIP.");
            if (string.Equals(database, destination, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a backup, not the live database.");
            Library.ValidateBackupFile(database);
            var references = new HashSet<string>(StringComparer.Ordinal);
            void Require(string reference)
            {
                if (ArtworkStore.IsManaged(reference))
                    references.Add(reference);
            }

            CheckDirectory(Path.Combine(root, "Artwork"));
            // Restore layout/media-root only if no local settings or settings backup exists.
            var settingsPath = Path.Combine(target, "Settings.json");
            var restoreSettings = archiveProfile != null && !Path.Exists(settingsPath) && !Path.Exists(settingsPath + ".bak");
            string? archivedSettings = null;
            if (restoreSettings)
            {
                foreach (var name in new[]
                {
                    "Settings.json",
                    "Settings.json.bak"
                }

                )
                {
                    var candidate = Path.Combine(archiveProfile!, name);
                    if (File.Exists(candidate))
                    {
                        Preferences.ParseSettings(File.ReadAllText(candidate));
                        archivedSettings ??= candidate;
                    }
                }
            }

            // Work against the exact validated staging database, not a backup
            // that another process might change between verification and recovery.
            int unavailable = 0;
            Directory.CreateDirectory(target);
            var safety = Library.RestoreDatabase(destination, database, staged =>
            {
                staged.VisitArtworkReferences(Require);
                // Merge only required content-addressed artwork. A failed operation
                // may leave valid immutable files, but never changes other catalogues.
                foreach (var reference in references)
                {
                    var image = ArtworkStore.Resolve(root, reference);
                    if (ArtworkStore.Matches(image, Path.GetFileName(image)))
                        continue;
                    if (archiveProfile != null)
                        ArtworkStore.Repair(root, reference, ArtworkStore.Resolve(staging, reference));
                    else
                        unavailable++;
                }
            }, safetyDir);
            string? warning = null;
            if (archivedSettings != null)
            {
                // A layout-copy failure must not undo the already verified catalogue.
                var pendingSettings = settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.Copy(archivedSettings, pendingSettings);
                    File.Move(pendingSettings, settingsPath);
                }
                catch (Exception ex)when (ex is IOException or UnauthorizedAccessException)
                {
                    warning = "The catalogue was restored, but the archived layout/media-root settings could not be copied: " + ex.Message;
                }
                finally
                {
                    if (File.Exists(pendingSettings))
                        File.Delete(pendingSettings);
                }
            }

            return new(safety, unavailable, warning);
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, true);
            if (newTarget && Directory.Exists(target) && !Directory.EnumerateFileSystemEntries(target).Any())
                Directory.Delete(target);
        }
    }
}
