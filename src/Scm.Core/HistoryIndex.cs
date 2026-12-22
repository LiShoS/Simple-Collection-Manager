namespace Scm.Core;

internal static class HistoryIndex
{
    // Check both directions. An intact journal can still have missing or stale item links.
    internal const string HasMismatch = """
        WITH expected(work_id, seq) AS (
            SELECT json_extract(change.value, '$.Id'), j.seq FROM journal j, json_each(j.changes) change
        )
        SELECT EXISTS(SELECT work_id, seq FROM expected EXCEPT SELECT work_id, seq FROM journal_items)
            OR EXISTS(SELECT work_id, seq FROM journal_items EXCEPT SELECT work_id, seq FROM expected)
        """;
    internal const string ByItem = "SELECT j.seq,j.stamp,j.label,j.state,j.changes,k.before_payload,k.after_payload FROM journal_items i JOIN journal j ON j.seq=i.seq LEFT JOIN journal_config k ON k.seq=j.seq WHERE i.work_id=$work AND i.seq<=$upper ORDER BY i.seq DESC LIMIT $limit";
    internal const string All = "SELECT j.seq,j.stamp,j.label,j.state,j.changes,k.before_payload,k.after_payload FROM journal j LEFT JOIN journal_config k ON k.seq=j.seq WHERE j.seq<=$upper ORDER BY j.seq DESC LIMIT $limit";
}
