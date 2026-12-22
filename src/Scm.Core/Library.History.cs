using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Scm.Core;
public sealed record HistorySummary(long Id, string Time, string Label, string State, long Count);
public sealed record HistoryDetails(List<RecordChange> Changes, string? CatalogueBefore, string? CatalogueAfter, bool HasMore);
public sealed partial class Library
{
    // Listing a hundred bulk operations should not deserialize all their before/after records.
    public List<HistorySummary> HistorySummaries(int limit = 101, long before = 0, string? workId = null)
    {
        if (limit is < 1 or > 101 || before < 0)
            throw new ArgumentOutOfRangeException();
        using var c = Open();
        bool filtered = !string.IsNullOrEmpty(workId);
        const string fields = @"SELECT j.seq,j.stamp,j.label,j.state,
            (SELECT COUNT(*) FROM journal_items x WHERE x.seq=j.seq) ";
        const string byItem = @"FROM journal_items i JOIN journal j ON j.seq=i.seq
            WHERE i.work_id=$work AND i.seq<=$upper ORDER BY i.seq DESC LIMIT $limit";
        const string all = "FROM journal j WHERE j.seq<=$upper ORDER BY j.seq DESC LIMIT $limit";
        using var cmd = Cmd(c, null, fields + (filtered ? byItem : all), ("$upper", before == 0 ? long.MaxValue : before - 1), ("$limit", limit));
        if (filtered)
            cmd.Parameters.AddWithValue("$work", workId!);
        using var r = cmd.ExecuteReader();
        var rows = new List<HistorySummary>();
        while (r.Read())
            rows.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt64(4)));
        return rows;
    }

    // Only the chosen transaction and requested page cross the WebView bridge.
    // The full journal remains available to validation and undo/redo.
    public HistoryDetails ReadHistoryDetails(long id, string? workId = null, int offset = 0, int limit = 50)
    {
        if (id <= 0 || offset < 0 || limit is < 1 or > 50)
            throw new ArgumentOutOfRangeException();
        using var c = Open();
        using var tx = c.BeginTransaction(deferred: true);
        string? before = null, after = null;
        using (var meta = Cmd(c, tx, @"SELECT k.before_payload,k.after_payload FROM journal j
            LEFT JOIN journal_config k ON k.seq=j.seq WHERE j.seq=$id", ("$id", id)))
        using (var r = meta.ExecuteReader())
        {
            if (!r.Read())
                throw new InvalidOperationException("The selected history entry is no longer available.");
            if (offset == 0)
            {
                before = r.IsDBNull(0) ? null : r.GetString(0);
                after = r.IsDBNull(1) ? null : r.GetString(1);
            }
        }

        var changes = new List<RecordChange>();
        bool more = false;
        using (var cmd = Cmd(c, tx, @"SELECT ch.value FROM journal j, json_each(j.changes) ch
            WHERE j.seq=$id AND ($work='' OR json_extract(ch.value,'$.Id')=$work)
            ORDER BY ch.key LIMIT $limit OFFSET $offset", ("$id", id), ("$work", workId ?? ""), ("$limit", limit + 1), ("$offset", offset)))
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                if (changes.Count == limit)
                {
                    more = true;
                    break;
                }

                changes.Add(JsonSerializer.Deserialize<RecordChange>(r.GetString(0)) ?? throw new InvalidDataException("Invalid history record."));
            }
        }

        tx.Commit();
        return new(changes, before, after, more);
    }

    static HistoryEntry ReadEntry(SqliteDataReader row) => new(
        row.GetInt64(0), row.GetString(1), row.GetString(2), row.GetString(3),
        JsonSerializer.Deserialize<List<RecordChange>>(row.GetString(4))
            ?? throw new InvalidDataException("Invalid history."),
        row.IsDBNull(5) ? null : row.GetString(5),
        row.IsDBNull(6) ? null : row.GetString(6));

    public List<HistoryEntry> History(int limit = -1, long before = 0, string? workId = null)
    {
        if (limit == 0 || limit < -1)
            throw new ArgumentOutOfRangeException(nameof(limit));
        using var c = Open();
        bool filtered = !string.IsNullOrEmpty(workId);
        using var cmd = Cmd(c, null, filtered ? HistoryIndex.ByItem : HistoryIndex.All, ("$upper", before == 0 ? long.MaxValue : before > 0 ? before - 1 : 0), ("$limit", limit));
        if (filtered)
            cmd.Parameters.AddWithValue("$work", workId!);
        using var r = cmd.ExecuteReader();
        var list = new List<HistoryEntry>();
        while (r.Read())
            list.Add(ReadEntry(r));
        return list;
    }

    // Stream on an isolated staging copy, independent of the derived history index.
    IEnumerable<HistoryEntry> HistoryForValidation(bool redo = false)
    {
        using var c = Open();
        using var cmd = Cmd(c, null, "SELECT j.seq,j.stamp,j.label,j.state,j.changes,k.before_payload,k.after_payload FROM journal j LEFT JOIN journal_config k ON k.seq=j.seq " + (redo ? "WHERE j.state='Undone' ORDER BY j.seq ASC" : "ORDER BY j.seq DESC"));
        using var r = cmd.ExecuteReader();
        while (r.Read())
            yield return ReadEntry(r);
    }

    public bool Undo() => Replay(false);
    public bool Redo() => Replay(true);
    bool Replay(bool redo)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        long seq;
        List<RecordChange> changes;
        using (var cmd = Cmd(c, tx, "SELECT seq,changes FROM journal WHERE state=$s ORDER BY seq " + (redo ? "ASC" : "DESC") + " LIMIT 1", ("$s", redo ? "Undone" : "Applied")))
        using (var r = cmd.ExecuteReader())
        {
            if (!r.Read())
                return false;
            seq = r.GetInt64(0);
            changes = JsonSerializer.Deserialize<List<RecordChange>>(r.GetString(1)) ?? throw new InvalidDataException("Invalid history.");
        }

        string? configBefore = null, configAfter = null;
        using (var cfg = Cmd(c, tx, "SELECT before_payload,after_payload FROM journal_config WHERE seq=$id", ("$id", seq)))
        using (var cr = cfg.ExecuteReader())
        {
            if (cr.Read())
            {
                configBefore = cr.GetString(0);
                configAfter = cr.GetString(1);
            }
        }

        if (configBefore != null)
        {
            if (ReadConfig(c, tx) != (redo ? configBefore : configAfter))
                throw new InvalidOperationException("Catalogue settings changed outside the history system; operation cancelled.");
            WriteConfig(c, tx, redo ? configAfter! : configBefore);
        }

        var before = States(c, tx, changes.Select(change => change.Id));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var change in changes)
        {
            if (!seen.Add(change.Id) ||
                before.GetValueOrDefault(change.Id, new RecordState(null)) != (redo ? change.Before : change.After))
                throw new InvalidOperationException("Catalogue changed outside the history system; operation cancelled.");
            Write(c, tx, change.Id, redo ? change.After : change.Before);
        }

        using (var cmd = Cmd(c, tx, "UPDATE journal SET state=$s WHERE seq=$id", ("$s", redo ? "Applied" : "Undone"), ("$id", seq)))
            cmd.ExecuteNonQuery();
        tx.Commit();
        AdvanceRevision(changes.Select(x => x.Id));
        return true;
    }
}
