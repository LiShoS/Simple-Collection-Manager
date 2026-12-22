using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Scm.Core;
public sealed record RecordState(string? Payload, bool Deleted = false);
public sealed record RecordChange(string Id, RecordState Before, RecordState After);
public sealed record HistoryEntry(long Id, string Time, string Label, string State, List<RecordChange> Changes, string? CatalogueBefore = null, string? CatalogueAfter = null);
public sealed partial class Library
{
    readonly string file;
    public long Revision { get; private set; }

    // Bounded revision journal for presentation caches. Not persisted; large changes force a full reload.
    readonly Queue<(long Revision, string[]? Ids)> recentChanges = new();
    List<CatalogueItem>? primed;
    void AdvanceRevision(IEnumerable<string>? ids = null)
    {
        primed = null;
        Revision++;
        var changed = ids?.Distinct(StringComparer.Ordinal).Take(501).ToArray();
        recentChanges.Enqueue((Revision, changed is { Length: > 500 } ? null : changed));
        while (recentChanges.Count > 32)
            recentChanges.Dequeue();
    }

    public bool TryChangedIds(long since, out string[] ids)
    {
        ids = Array.Empty<string>();
        if (since == Revision)
            return true;
        if (since < 0 || since > Revision || recentChanges.Count == 0 || recentChanges.Peek().Revision > since + 1)
            return false;
        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in recentChanges.Where(e => e.Revision > since))
        {
            if (entry.Ids == null)
                return false;
            changed.UnionWith(entry.Ids);
            if (changed.Count > 500)
                return false;
        }

        ids = changed.ToArray();
        return true;
    }

    public void PrimeActiveSnapshot(List<CatalogueItem> items) => primed = items;
    public List<CatalogueItem> TakeActiveSnapshot()
    {
        var result = primed;
        primed = null;
        return result ?? All();
    }

    // Only the explicit initializer and new backup destinations may create a file.
    SqliteConnection Open() => OpenAt(file, SqliteOpenMode.ReadWrite);
    static SqliteConnection OpenAt(string path, SqliteOpenMode mode)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false, ForeignKeys = true, DefaultTimeout = 10 }.ToString());
        try
        {
            c.Open();
            return c;
        }
        catch
        {
            c.Dispose();
            throw;
        }
    }

    static SqliteCommand Cmd(SqliteConnection c, SqliteTransaction? tx, string sql, params (string Name, object Value)[] ps)
    {
        var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var p in ps)
            cmd.Parameters.AddWithValue(p.Name, p.Value);
        return cmd;
    }

    static CatalogueItem Parse(string payload)
    {
        var w = JsonSerializer.Deserialize<CatalogueItem>(payload) ?? throw new InvalidDataException("Invalid record.");
        w.Validate();
        return w;
    }

    static string ReadConfig(SqliteConnection c, SqliteTransaction? tx)
    {
        using var cmd = Cmd(c, tx, "SELECT payload FROM catalogue_config WHERE id=1");
        return cmd.ExecuteScalar() as string ?? throw new InvalidDataException("Missing catalogue settings.");
    }

    static void WriteConfig(SqliteConnection c, SqliteTransaction tx, string payload)
    {
        CatalogueSettings.Apply(new Preferences(), payload);
        using var cmd = Cmd(c, tx, "INSERT INTO catalogue_config(id,payload) VALUES(1,$p) ON CONFLICT(id) DO UPDATE SET payload=excluded.payload", ("$p", payload));
        cmd.ExecuteNonQuery();
    }

    public string ReadCatalogueSettings()
    {
        using var c = Open();
        return ReadConfig(c, null);
    }

    bool Commit(SqliteConnection c, SqliteTransaction tx, string label, List<RecordChange> changes, string? config = null)
    {
        string? before = config == null ? null : ReadConfig(c, tx);
        bool configChanged = config != null && config != before;
        if (changes.Count == 0 && !configChanged)
        {
            tx.Commit();
            return false;
        }

        foreach (var change in changes)
            Write(c, tx, change.Id, change.After);
        using (var branch = Cmd(c, tx, "UPDATE journal SET state='Abandoned' WHERE state='Undone'"))
            branch.ExecuteNonQuery();
        using (var cmd = Cmd(c, tx, "INSERT INTO journal(stamp,label,state,changes) VALUES($t,$l,'Applied',$p)", ("$t", DateTimeOffset.UtcNow.ToString("o")), ("$l", label), ("$p", JsonSerializer.Serialize(changes))))
            cmd.ExecuteNonQuery();
        if (configChanged)
        {
            using var journal = Cmd(c, tx, "INSERT INTO journal_config(seq,before_payload,after_payload) VALUES(last_insert_rowid(),$b,$a)", ("$b", before!), ("$a", config!));
            journal.ExecuteNonQuery();
            WriteConfig(c, tx, config!);
        }

        tx.Commit();
        AdvanceRevision(changes.Select(x => x.Id));
        return true;
    }

    public void Save(CatalogueItem w) => SaveMany(new[] { w }, false);
    public void SaveMany(IEnumerable<CatalogueItem> works, bool insertOnly = true, string? label = null, Preferences? catalogueSettings = null, string? copyFrom = null, string? settingsTransaction = null, IReadOnlySet<string>? recycledIds = null)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        var changes = new List<RecordChange>();
        var seen = new HashSet<string>();
        var rows = works.ToList();
        if (!string.IsNullOrEmpty(copyFrom))
        {
            if (rows.Count != 1)
                throw new ArgumentException("Copy one record at a time.");
            var source = States(c, tx, [copyFrom]).GetValueOrDefault(copyFrom, new RecordState(null));
            if (source.Deleted || source.Payload == null)
                throw new InvalidOperationException("The original record is no longer available.");
            insertOnly = true;
        }

        var existingRules = new Preferences();
        CatalogueSettings.Apply(existingRules, ReadConfig(c, tx));
        var rules = catalogueSettings ?? existingRules;
        FieldRule.ValidateRows(rows, rules);
        var before = States(c, tx, rows.Select(row => row.Id));
        foreach (var w in rows)
        {
            if (!seen.Add(w.Id))
                throw new ArgumentException("Repeated record ID in operation.");
            var old = before.GetValueOrDefault(w.Id, new RecordState(null));
            if (old.Deleted != (recycledIds?.Contains(w.Id) ?? false) || insertOnly && old.Payload != null)
                throw new InvalidOperationException("Record ID already exists or is in the recycle bin.");
            var next = new RecordState(JsonSerializer.Serialize(w), old.Deleted);
            if (old != next)
                changes.Add(new(w.Id, old, next));
        }

        // Rule edits must leave the entire catalogue valid, including recoverable items.
        // Ordinary item writes and choice-list edits do not need a full record scan.
        if (catalogueSettings != null && RuleSignature(existingRules) != RuleSignature(rules))
        {
            FieldRule.ValidateRows(Load(c, tx).Select(r => r.Item).Where(w => !seen.Contains(w.Id)), rules);
        }

        if (settingsTransaction != null)
        {
            using var marker = Cmd(c, tx, "DELETE FROM settings_commit; INSERT INTO settings_commit VALUES($id)", ("$id", settingsTransaction));
            marker.ExecuteNonQuery();
        }
        Commit(c, tx, label ?? (insertOnly ? "Import items" : changes.Count == 1 && changes[0].Before.Payload == null ? "Add item" : "Edit metadata"), changes, catalogueSettings == null ? null : CatalogueSettings.Capture(catalogueSettings));
    }

    public bool HasSettingsCommit(string id)
    {
        using var c = Open();
        using var cmd = Cmd(c, null, "SELECT count(*) FROM settings_commit WHERE id=$id", ("$id", id));
        return Convert.ToInt64(cmd.ExecuteScalar()) != 0;
    }

    static string RuleSignature(Preferences p) => JsonSerializer.Serialize(new
    {
        p.CustomLists,
        Types = p.TypeEditorProfiles.Select(x=>new { x.Key, x.Value.Rules, x.Value.BuiltIns, x.Value.RemovedFields })
    });
    public void Delete(string id) => MoveToTrash(new[] { id }, true);
    public void Recover(IEnumerable<string> ids) => MoveToTrash(ids, false);
    void MoveToTrash(IEnumerable<string> ids, bool deleted)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        var changes = new List<RecordChange>();
        var distinct = ids.Distinct().ToArray();
        var before = States(c, tx, distinct);
        foreach (var id in distinct)
        {
            var old = before.GetValueOrDefault(id, new RecordState(null));
            if (old.Payload == null || old.Deleted == deleted)
                continue;
            changes.Add(new(id, old, old with { Deleted = deleted }));
        }

        Commit(c, tx, deleted ? "Move to recycle bin" : "Restore from recycle bin", changes);
    }
}
