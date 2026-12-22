using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Scm.Core;

public sealed record LibraryMatch(string Library, string Id, string PrimaryTitle, string Type, AlternativeTitle? MatchedTitle);
public sealed record LibrarySearchResult(List<LibraryMatch> Matches, List<string> Unavailable, bool Limited);

public sealed partial class Library
{
    // Use one read snapshot per library. Discovery must never create or repair a database.
    public static LibrarySearchResult SearchLibraries(string root, string query)
    {
        if (query.Trim().Length < 2) throw new ArgumentException("Enter at least two characters.");
        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        const int limit = 100;
        var matches = new List<LibraryMatch>();
        var unavailable = new List<string>();
        bool limited = false;
        foreach (var name in ProfileStore.Names(root))
        {
            try
            {
                var batch = SearchLibrary(root, name, terms).Take(limit + 1).ToList();
                matches.AddRange(batch.Take(limit));
                limited |= batch.Count > limit;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException
                or InvalidDataException or ArgumentException or JsonException or InvalidOperationException)
            {
                unavailable.Add(name);
                DiagnosticLog.Write(root, "Search library", ex);
            }
        }
        return new(matches, unavailable, limited);
    }

    // Bound the live working set and let Take() stop before reading the rest of a large library.
    // The cursor and child reads share the same SQLite snapshot, even during concurrent writes.
    internal const int SearchBatchSize = 512;
    static IEnumerable<CatalogueItem> SearchRows(SqliteConnection c, SqliteTransaction tx)
    {
        using var page = Cmd(c, tx, """
            SELECT id, rowid FROM items WHERE deleted=0 AND rowid > $after ORDER BY rowid LIMIT $limit
            """, ("$after", 0L), ("$limit", SearchBatchSize));
        while (true)
        {
            var ids = new List<string>(SearchBatchSize);
            long last = 0;
            using (var reader = page.ExecuteReader())
            {
                while (reader.Read())
                {
                    ids.Add(reader.GetString(0));
                    last = reader.GetInt64(1);
                }
            }
            if (ids.Count == 0) yield break;
            foreach (var (item, _) in Load(c, tx, false, ids.ToArray())) yield return item;
            if (ids.Count < SearchBatchSize) yield break;
            page.Parameters["$after"].Value = last;
        }
    }

    static IEnumerable<LibraryMatch> SearchLibrary(string root, string name, string[] terms)
    {
        using var c = OpenAt(ProfileStore.ExistingDatabase(root, name), SqliteOpenMode.ReadOnly);
        using var tx = c.BeginTransaction(deferred: true);
        using var version = Cmd(c, tx, "PRAGMA user_version");
        ValidateSchema(c, tx, Convert.ToInt32(version.ExecuteScalar()));
        var prefs = new Preferences();
        var config = ReadConfig(c, tx);
        CatalogueSettings.Apply(prefs, config);
        var names = prefs.CustomLists.ToDictionary(l => l.Key,
            l => l.Value.EntryIds.ToDictionary(e => e.Value, e => e.Key));
        var bindings = new Dictionary<string, FieldDefinition[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in SearchRows(c, tx))
        {
            if (!bindings.TryGetValue(item.Type, out var fields))
                bindings[item.Type] = fields = prefs.EditorProfile(item.Type).Definitions()
                    .Where(f => f.Rule?.Kind == "MultiCustomList").ToArray();
            var text = item.SearchText();
            foreach (var field in fields)
                foreach (var id in FieldRule.Values(field.Read(item)))
                    text += " " + names[field.Rule!.Source].GetValueOrDefault(id);
            if (!terms.All(t => text.Contains(t, StringComparison.OrdinalIgnoreCase))) continue;
            var alternative = item.AlternativeTitles.FirstOrDefault(a => terms.Any(term =>
                !item.PrimaryTitle.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                (a.Text.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                 a.Tags.Any(tag => tag.Contains(term, StringComparison.OrdinalIgnoreCase)))));
            yield return new(name, item.Id, item.PrimaryTitle, item.Type, alternative);
        }
    }
}
