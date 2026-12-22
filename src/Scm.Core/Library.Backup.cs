using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Scm.Core;

public sealed partial class Library
{
    public void Backup(string destination)
    {
        destination = Path.GetFullPath(destination);
        if (string.Equals(destination, file, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a different backup path.");
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var a = OpenAt(file, SqliteOpenMode.ReadOnly))
            using (var b = OpenAt(temp, SqliteOpenMode.ReadWriteCreate))
            {
                a.BackupDatabase(b);
            }

            // Do not replace the last usable backup until this snapshot passes
            // the same checks as a restore.
            ValidateBackupFile(temp);
            File.Move(temp, destination, true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public void Restore(string source, Action<Library>? prepare = null)
    {
        RestoreDatabase(file, source, prepare);
        AdvanceRevision();
    }

    // Also used during startup, when constructing a Library for the damaged or
    // missing destination is impossible. The source is always opened read-only.
    internal static string? RestoreDatabase(string destination, string source, Action<Library>? prepare = null, string? safetyDirectory = null)
    {
        destination = Path.GetFullPath(destination);
        source = Path.GetFullPath(source);
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a backup, not the live database.");
        if (File.Exists(destination) && File.GetAttributes(destination).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Cannot replace a linked database.");
        // Never attach a stale journal to a restored database. A hot journal
        // may contain important recoverable data, so leave it untouched.
        void CheckSidecars()
        {
            foreach (var suffix in new[]
            {
                "-wal",
                "-shm",
                "-journal"
            }

            )
                if (Path.Exists(destination + suffix))
                    throw new IOException("A database journal is present. Close other database tools and preserve the database and its journal before recovery.");
        }

        CheckSidecars();
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            StageBackup(source, temp);
            var staged = new Library(temp);
            ValidateStaged(staged);
            if (prepare != null)
            {
                prepare(staged);
                ValidateStaged(staged);
            }

            CheckSidecars();
            if (!File.Exists(destination))
            {
                File.Move(temp, destination);
                return null;
            }

            var safetyBase = destination;
            if (safetyDirectory != null)
            {
                Directory.CreateDirectory(safetyDirectory);
                safetyBase = Path.Combine(safetyDirectory, Path.GetFileName(destination));
            }

            var safety = safetyBase + ".pre-restore-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff") + "-" + Guid.NewGuid().ToString("N")[..8] + ".bak";
            File.Replace(temp, destination, safety);
            return safety;
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    static void StageBackup(string source, string temp)
    {
        using var a = OpenAt(source, SqliteOpenMode.ReadOnly);
        using var check = a.CreateCommand();
        check.CommandText = "PRAGMA integrity_check";
        if (!string.Equals(check.ExecuteScalar()?.ToString(), "ok", StringComparison.Ordinal))
            throw new InvalidDataException("Backup integrity check failed.");
        check.CommandText = "PRAGMA user_version";
        var version = Convert.ToInt32(check.ExecuteScalar());
        ValidateSchema(a, null, version);
        using var b = OpenAt(temp, SqliteOpenMode.ReadWriteCreate);
        a.BackupDatabase(b);
        using var snapshotCheck = b.CreateCommand();
        snapshotCheck.CommandText = "PRAGMA integrity_check";
        if (!string.Equals(snapshotCheck.ExecuteScalar()?.ToString(), "ok", StringComparison.Ordinal))
            throw new InvalidDataException("Staged backup integrity check failed.");
    }

    static void ValidateStaged(Library staged)
    {
        var rules = new Preferences();
        var currentConfig = staged.ReadCatalogueSettings();
        CatalogueSettings.Apply(rules, currentConfig);
        var active = staged.All();
        var trash = staged.Trash();
        // Preserve the exact states Replay compares, before validation can normalize them.
        var current = active.Select(w => (Item: w, Deleted: false)).Concat(trash.Select(w => (Item: w, Deleted: true))).ToDictionary(x => x.Item.Id, x => new RecordState(JsonSerializer.Serialize(x.Item), x.Deleted), StringComparer.Ordinal);
        FieldRule.ValidateRows(active.Concat(trash), rules);
        void ReplayForValidation(HistoryEntry entry, Dictionary<string, RecordState> states, ref string config, bool redo)
        {
            var expectedConfig = redo ? entry.CatalogueBefore : entry.CatalogueAfter;
            if (expectedConfig != null)
            {
                if (config != expectedConfig)
                    throw new InvalidDataException($"Catalogue history mismatch at entry {entry.Id}.");
                config = (redo ? entry.CatalogueAfter : entry.CatalogueBefore)!;
            }

            foreach (var ch in entry.Changes)
            {
                var currentState = states.GetValueOrDefault(ch.Id) ?? new RecordState(null);
                if (currentState != (redo ? ch.Before : ch.After))
                    throw new InvalidDataException($"Record history mismatch at entry {entry.Id}: {ch.Id}.");
                var next = redo ? ch.After : ch.Before;
                if (next.Payload == null)
                    states.Remove(ch.Id);
                else
                    states[ch.Id] = next;
            }
        }

        // Applied commands are undone newest first; undone commands are redone
        // oldest first, both starting at the same live state. An abandoned branch
        // is not replayable and is checked for structural integrity only.
        var undoStates = new Dictionary<string, RecordState>(current, StringComparer.Ordinal);
        var undoConfig = currentConfig;
        bool sawApplied = false;
        foreach (var entry in staged.HistoryForValidation())
        {
            if (entry.Id <= 0 || entry.State is not ("Applied" or "Undone" or "Abandoned") || entry.Changes.Any(ch => ch == null) || entry.Changes.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != entry.Changes.Count || (entry.CatalogueBefore == null) != (entry.CatalogueAfter == null))
                throw new InvalidDataException("Invalid backup history.");
            foreach (var ch in entry.Changes)
            {
                if (!Guid.TryParseExact(ch.Id, "N", out _))
                    throw new InvalidDataException("Invalid history record identifier.");
                foreach (var state in new[] { ch.Before, ch.After })
                {
                    if (state == null || state.Payload == null && state.Deleted)
                        throw new InvalidDataException("Invalid history state.");
                    if (state.Payload != null)
                    {
                        var item = Parse(state.Payload);
                        if (item.Id != ch.Id)
                            throw new InvalidDataException("History work ID mismatch.");

                        if (entry.State != "Abandoned" && JsonSerializer.Serialize(item) != state.Payload)
                            throw new InvalidDataException($"Non-canonical history state at entry {entry.Id}.");
                    }
                }
            }

            if (entry.CatalogueBefore != null)
            {
                CatalogueSettings.Apply(new Preferences(), entry.CatalogueBefore);
                CatalogueSettings.Apply(new Preferences(), entry.CatalogueAfter!);
            }

            if (entry.State == "Applied")
            {
                sawApplied = true;
                ReplayForValidation(entry, undoStates, ref undoConfig, false);
            }
            else if (entry.State == "Undone" && sawApplied)
                throw new InvalidDataException("History contains an invalid undo/redo order.");
        }

        var redoConfig = currentConfig;
        foreach (var entry in staged.HistoryForValidation(true))
            ReplayForValidation(entry, current, ref redoConfig, true);
        using var connection = staged.Open();
        using var indexCheck = Cmd(connection, null, HistoryIndex.HasMismatch);
        if (Convert.ToInt32(indexCheck.ExecuteScalar()) != 0)
            throw new InvalidDataException("The backup's item history index does not match the journal.");
    }

    public static void ValidateBackupFile(string source)
    {
        // Inspect a private temporary copy, never migrate or modify the supplied backup.
        var temp = Path.Combine(Path.GetTempPath(), "SCM-verify-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            StageBackup(source, temp);
            ValidateStaged(new Library(temp));
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }
}
