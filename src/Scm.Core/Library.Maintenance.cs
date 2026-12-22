using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Scm.Core;

public sealed partial class Library
{
    public sealed record DatabaseStorage(long Bytes, long ReusableBytes);
    public DatabaseStorage DatabaseStats()
    {
        using var c = Open();
        long Read(string pragma)
        {
            using var cmd = Cmd(c, null, pragma);
            return Convert.ToInt64(cmd.ExecuteScalar());
        }

        var pageSize = Read("PRAGMA page_size");
        return new(pageSize * Read("PRAGMA page_count"), pageSize * Read("PRAGMA freelist_count"));
    }

    // Explicit, separate operation. SQLite handles the atomic rewrite.
    public DatabaseStorage Compact()
    {
        using (var c = Open())
        using (var cmd = Cmd(c, null, "VACUUM"))
            cmd.ExecuteNonQuery();
        return DatabaseStats();
    }

    public sealed record HistoryStorage(long Applied, long Undone, long Abandoned);
    public sealed record HistoryTrim(long Removed, string? BackupPath);
    public HistoryStorage HistoryStats()
    {
        using var c = Open();
        using var cmd = Cmd(c, null, "SELECT COUNT(CASE WHEN state='Applied' THEN 1 END),COUNT(CASE WHEN state='Undone' THEN 1 END),COUNT(CASE WHEN state='Abandoned' THEN 1 END) FROM journal");
        using var r = cmd.ExecuteReader();
        r.Read();
        return new(r.GetInt64(0), r.GetInt64(1), r.GetInt64(2));
    }

    // Keep an unbroken suffix of applied commands and ALL redo commands.
    // History maintenance is explicit, never automatic, and has a safety copy.
    public HistoryTrim TrimHistory(int keepApplied, bool removeAbandoned)
    {
        if (keepApplied < 0 || keepApplied > 1_000_000)
            throw new ArgumentOutOfRangeException(nameof(keepApplied));
        var stats = HistoryStats();
        if (stats.Applied <= keepApplied && (!removeAbandoned || stats.Abandoned == 0))
            return new(0, null);
        var backup = file + ".pre-maintenance-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff") + "-" + Guid.NewGuid().ToString("N")[..8] + ".bak";
        Backup(backup);
        using var c = Open();
        using var tx = c.BeginTransaction();
        using (var setup = Cmd(c, tx, "CREATE TEMP TABLE prune_ids(seq INTEGER PRIMARY KEY); INSERT INTO prune_ids SELECT seq FROM journal WHERE state='Applied' ORDER BY seq DESC LIMIT -1 OFFSET $keep;", ("$keep", keepApplied)))
            setup.ExecuteNonQuery();
        if (removeAbandoned)
        {
            using var abandoned = Cmd(c, tx, "INSERT INTO prune_ids SELECT seq FROM journal WHERE state='Abandoned'");
            abandoned.ExecuteNonQuery();
        }

        using var count = Cmd(c, tx, "SELECT COUNT(*) FROM prune_ids");
        long removed = Convert.ToInt64(count.ExecuteScalar());
        using (var delete = Cmd(c, tx, "DELETE FROM journal_config WHERE seq IN (SELECT seq FROM prune_ids); DELETE FROM journal WHERE seq IN (SELECT seq FROM prune_ids);"))
            delete.ExecuteNonQuery();
        tx.Commit();
        return new(removed, backup);
    }

    internal static void ScanArtworkReferences(string database, Action<string> visit)
    {
        using var c = OpenAt(database, SqliteOpenMode.ReadOnly);
        using var meta = Cmd(c, null, "PRAGMA user_version");
        ValidateSchema(c, null, Convert.ToInt32(meta.ExecuteScalar()));
        using (var art = Cmd(c, null, "SELECT DISTINCT reference FROM item_artwork"))
        using (var refs = art.ExecuteReader())
            while (refs.Read())
                visit(refs.GetString(0));
        using (var fields = Cmd(c,null,"SELECT value FROM item_fields WHERE value LIKE 'scm-artwork:%' UNION SELECT creator FROM items UNION SELECT developer FROM items UNION SELECT circle FROM items UNION SELECT date FROM items UNION SELECT engine FROM items UNION SELECT collection FROM items UNION SELECT franchise FROM items UNION SELECT rj FROM items UNION SELECT re FROM items UNION SELECT notes FROM items UNION SELECT value FROM item_genres"))
        using (var values = fields.ExecuteReader())
            while (values.Read()) if (ArtworkStore.IsManaged(values.GetString(0))) visit(values.GetString(0));
        using (var history = Cmd(c, null, "SELECT changes FROM journal"))
        using (var reader = history.ExecuteReader())
        {
            while (reader.Read())
            {
                var changes = JsonSerializer.Deserialize<List<RecordChange>>(reader.GetString(0)) ?? throw new InvalidDataException("Invalid record history.");
                foreach (var ch in changes)
                    foreach (var state in new[] { ch.Before, ch.After })
                    {
                        if (state.Payload == null)
                            continue;
                        var item = Parse(state.Payload);
                        foreach (var value in item.Custom.Values.Concat(Preferences.OptionalEditorFields.Select(x=>CustomList.Read(item,x.Key))))
                            if (ArtworkStore.IsManaged(value)) visit(value);
                        visit(item.Cover);
                        foreach (var preview in item.Previews)
                            visit(preview);
                    }
            }
        }

        using var settings = Cmd(c, null, "SELECT payload FROM catalogue_config UNION ALL SELECT before_payload FROM journal_config UNION ALL SELECT after_payload FROM journal_config");
        using var configs = settings.ExecuteReader();
        while (configs.Read())
            ScanSettings(configs.GetString(0), visit);
    }

    static void ScanSettings(string json, Action<string> visit)
    {
        var prefs = new Preferences();
        CatalogueSettings.Apply(prefs, json);
        foreach (var profile in prefs.Profiles.Values)
        {
            foreach (var value in profile.Custom.Values.Where(ArtworkStore.IsManaged)) visit(value);
            visit(profile.Portrait);
            visit(profile.SmallLogo);
            visit(profile.FullLogo);
        }

        foreach (var type in prefs.TypeEditorProfiles.Values)
            visit(type.Icon);
    }

    internal void VisitArtworkReferences(Action<string> visit) => ScanArtworkReferences(file, visit);
}
