using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Scm.Core;
public sealed partial class Library
{
    internal const int SchemaVersion = 10;
    static readonly string Schema = $"""
    CREATE TABLE items(
        id TEXT NOT NULL PRIMARY KEY,
        primary_title TEXT NOT NULL,
        creator TEXT NOT NULL,
        circle TEXT NOT NULL,
        developer TEXT NOT NULL,
        collection TEXT NOT NULL,
        franchise TEXT NOT NULL,
        date TEXT NOT NULL,
        type TEXT NOT NULL,
        engine TEXT NOT NULL,
        status TEXT NOT NULL,
        rj TEXT NOT NULL,
        re TEXT NOT NULL,
        notes TEXT NOT NULL,
        favorite INTEGER NOT NULL CHECK(favorite IN (0,1)),
        bookmark INTEGER NOT NULL CHECK(bookmark IN (0,1)),
        rating INTEGER NOT NULL CHECK(rating BETWEEN 0 AND 5),
        deleted INTEGER NOT NULL CHECK(deleted IN (0,1))
    ) STRICT;
    CREATE INDEX items_deleted ON items(deleted);
    CREATE TABLE item_titles(
        item_id TEXT NOT NULL REFERENCES items(id) ON DELETE CASCADE,
        position INTEGER NOT NULL CHECK(position>=0),
        value TEXT NOT NULL CHECK(length(trim(value))>0),
        tags TEXT NOT NULL CHECK(json_valid(tags) AND json_type(tags)='array'),
        PRIMARY KEY(item_id,position)
    ) WITHOUT ROWID, STRICT;
    CREATE TABLE item_tags(
        item_id TEXT NOT NULL REFERENCES items(id) ON DELETE CASCADE,
        position INTEGER NOT NULL CHECK(position>=0),
        value TEXT NOT NULL,
        PRIMARY KEY(item_id,position)
    ) WITHOUT ROWID, STRICT;
    CREATE TABLE item_genres(
        item_id TEXT NOT NULL REFERENCES items(id) ON DELETE CASCADE,
        position INTEGER NOT NULL CHECK(position>=0),
        value TEXT NOT NULL,
        PRIMARY KEY(item_id,position)
    ) WITHOUT ROWID, STRICT;
    CREATE TABLE item_fields(
        item_id TEXT NOT NULL REFERENCES items(id) ON DELETE CASCADE,
        position INTEGER NOT NULL CHECK(position>=0),
        name TEXT NOT NULL COLLATE NOCASE CHECK(trim(name)=name AND length(name)>0), value TEXT NOT NULL, UNIQUE(item_id,name),
        PRIMARY KEY(item_id,position)
    ) WITHOUT ROWID, STRICT;
    CREATE TABLE item_artwork(
        item_id TEXT NOT NULL REFERENCES items(id) ON DELETE CASCADE,
        position INTEGER NOT NULL CHECK(position>=0),
        reference TEXT NOT NULL,
        PRIMARY KEY(item_id,position)
    ) WITHOUT ROWID, STRICT;
    CREATE TABLE item_editions(
        item_id TEXT NOT NULL REFERENCES items(id) ON DELETE CASCADE,
        position INTEGER NOT NULL CHECK(position>=0),
        name TEXT NOT NULL, language TEXT NOT NULL, version TEXT NOT NULL, path TEXT NOT NULL, folder TEXT NOT NULL, arguments TEXT NOT NULL, notes TEXT NOT NULL,
        media TEXT NOT NULL CHECK(json_valid(media) AND json_type(media)='object'),
        PRIMARY KEY(item_id,position)
    ) WITHOUT ROWID, STRICT;
    CREATE TABLE journal(seq INTEGER PRIMARY KEY AUTOINCREMENT,stamp TEXT NOT NULL,label TEXT NOT NULL,
        state TEXT NOT NULL CHECK(state IN ('Applied','Undone','Abandoned')),changes TEXT NOT NULL);
    CREATE TABLE catalogue_config(id INTEGER PRIMARY KEY CHECK(id=1),payload TEXT NOT NULL);
    CREATE TABLE journal_config(seq INTEGER PRIMARY KEY REFERENCES journal(seq) ON DELETE CASCADE,
        before_payload TEXT NOT NULL,after_payload TEXT NOT NULL);
    CREATE TABLE settings_commit(id TEXT PRIMARY KEY NOT NULL) STRICT;
    CREATE INDEX journal_state_seq ON journal(state,seq);
    CREATE TABLE journal_items(
        work_id TEXT NOT NULL, seq INTEGER NOT NULL,
        PRIMARY KEY(work_id,seq)
    ) WITHOUT ROWID;
    CREATE INDEX journal_items_seq ON journal_items(seq);
    CREATE TRIGGER journal_items_insert AFTER INSERT ON journal BEGIN
        INSERT INTO journal_items(work_id,seq)
            SELECT DISTINCT json_extract(value,'$.Id'),NEW.seq FROM json_each(NEW.changes);
    END;
    CREATE TRIGGER journal_items_update AFTER UPDATE OF changes,seq ON journal BEGIN
        DELETE FROM journal_items WHERE seq=OLD.seq;
        INSERT INTO journal_items(work_id,seq)
            SELECT DISTINCT json_extract(value,'$.Id'),NEW.seq FROM json_each(NEW.changes);
    END;
    CREATE TRIGGER journal_items_delete AFTER DELETE ON journal BEGIN
        DELETE FROM journal_items WHERE seq=OLD.seq;
    END;
    PRAGMA user_version={SchemaVersion};
    """;
    const string ObjectQuery = "SELECT name,sql FROM sqlite_master WHERE name NOT GLOB 'sqlite_*' AND sql IS NOT NULL";
    static readonly Lazy<Dictionary<string, string>> ExpectedSchema = new(() =>
    {
        using var expected = new SqliteConnection("Data Source=:memory:");
        expected.Open();
        using var cmd = Cmd(expected, null, Schema);
        cmd.ExecuteNonQuery();
        cmd.CommandText = ObjectQuery;
        using var rows = cmd.ExecuteReader();
        var result = new Dictionary<string, string>();
        while (rows.Read())
            result.Add(rows.GetString(0), rows.GetString(1).ReplaceLineEndings());
        return result;
    });

    public Library(string file, Preferences? initialSettings = null)
    {
        this.file = Path.GetFullPath(file);
        Directory.CreateDirectory(Path.GetDirectoryName(this.file)!);
        using var c = OpenAt(this.file, SqliteOpenMode.ReadWriteCreate);
        using var tx = c.BeginTransaction();
        using var cmd = Cmd(c, tx, "PRAGMA user_version");
        int version = Convert.ToInt32(cmd.ExecuteScalar());
        cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE name NOT GLOB 'sqlite_*'";
        if (version == 0 && Convert.ToInt32(cmd.ExecuteScalar()) == 0)
        {
            cmd.CommandText = Schema;
            cmd.ExecuteNonQuery();
            WriteConfig(c, tx, CatalogueSettings.Capture(initialSettings ?? new Preferences()));
        }
        else
        {
            if (initialSettings != null)
                throw new InvalidOperationException("The selected database already exists.");
            ValidateSchema(c, tx, version);
        }
        tx.Commit();
    }

    static void ValidateSchema(SqliteConnection c, SqliteTransaction? tx, int version)
    {
        if (version != SchemaVersion)
            throw new InvalidDataException($"Unsupported database format {version}. SCM requires format {SchemaVersion}. Create a new library in a separate folder.");
        // Validate every application-defined object, including history triggers, before use.
        using var schema = Cmd(c, tx, ObjectQuery);
        using (var rows = schema.ExecuteReader())
        {
            var remaining = new Dictionary<string, string>(ExpectedSchema.Value);
            while (rows.Read())
            {
                var name = rows.GetString(0);
                if (!remaining.Remove(name, out var expected) || rows.GetString(1).ReplaceLineEndings() != expected)
                    throw new InvalidDataException("Unexpected or damaged database object " + name);
            }
            if (remaining.Count != 0)
                throw new InvalidDataException("Missing database object " + remaining.Keys.First());
        }

        schema.CommandText = "SELECT EXISTS(SELECT 1 FROM catalogue_config WHERE id=1)";
        if (Convert.ToInt32(schema.ExecuteScalar()) == 0)
            throw new InvalidDataException("This database is missing its catalogue settings.");
        using var check = Cmd(c, tx, "PRAGMA foreign_key_check");
        using var orphan = check.ExecuteReader();
        if (orphan.Read())
            throw new InvalidDataException("Invalid reference in " + orphan.GetString(0));
    }

    // One query per relation, including for large selections. JSON avoids SQLite's parameter limit.
    static List<(CatalogueItem Item, bool Deleted)> Load(SqliteConnection c, SqliteTransaction tx,
        bool? deleted = null, string[]? ids = null)
    {
        if (ids is { Length: 0 }) return [];
        var predicates = new List<string>();
        string? parameter = null;
        if (ids != null)
        {
            predicates.Add(ids.Length == 1 ? "i.id=$ids" : "i.id IN (SELECT value FROM json_each($ids))");
            parameter = ids.Length == 1 ? ids[0] : JsonSerializer.Serialize(ids);
        }
        if (deleted.HasValue) predicates.Add(deleted.Value ? "i.deleted=1" : "i.deleted=0");
        var where = predicates.Count == 0 ? "" : " WHERE " + string.Join(" AND ", predicates);
        SqliteCommand Query(string sql)
        {
            var cmd = Cmd(c, tx, sql);
            if (parameter != null) cmd.Parameters.AddWithValue("$ids", parameter);
            return cmd;
        }

        var rows = new List<(CatalogueItem Item, bool Deleted)>();
        var byId = new Dictionary<string, CatalogueItem>(StringComparer.Ordinal);
        using (var cmd = Query("SELECT id,primary_title,creator,circle,developer,collection,franchise,date,type,engine,status,rj,re,notes,favorite,bookmark,rating,deleted FROM items i" + where))
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                var w = new CatalogueItem
                {
                    Id = r.GetString(0),
                    PrimaryTitle = r.GetString(1),
                    Creator = r.GetString(2),
                    Circle = r.GetString(3),
                    Developer = r.GetString(4),
                    Collection = r.GetString(5),
                    Franchise = r.GetString(6),
                    Date = r.GetString(7),
                    Type = r.GetString(8),
                    Engine = r.GetString(9),
                    Status = r.GetString(10),
                    RJ = r.GetString(11),
                    RE = r.GetString(12),
                    Notes = r.GetString(13),
                    Favorite = r.GetBoolean(14),
                    Bookmark = r.GetBoolean(15),
                    Rating = r.GetInt32(16)
                };
                byId.Add(w.Id, w);
                rows.Add((w, r.GetBoolean(17)));
            }
        }

        if (rows.Count == 0)
            return rows;
        void Children(string table, string columns, Action<CatalogueItem, int, SqliteDataReader> add)
        {
            using var cmd = Query($"SELECT a.item_id,a.position,{columns} FROM {table} a JOIN items i ON i.id=a.item_id" + where + " ORDER BY a.item_id,a.position");
            using var r = cmd.ExecuteReader();
            while (r.Read())
                add(byId[r.GetString(0)], r.GetInt32(1), r);
        }

        Children("item_titles", "a.value,a.tags", (w, _, r) => w.AlternativeTitles.Add(new(
            r.GetString(2), JsonSerializer.Deserialize<List<string>>(r.GetString(3))
                ?? throw new InvalidDataException("Invalid title tags."))));
        Children("item_tags", "a.value", (w, _, r) => w.Tags.Add(r.GetString(2)));
        Children("item_genres", "a.value", (w, _, r) => w.Genres.Add(r.GetString(2)));
        Children("item_fields", "a.name,a.value", (w, _, r) => w.Custom.Add(r.GetString(2), r.GetString(3)));
        Children("item_artwork", "a.reference", (w, i, r) =>
        {
            if (i == 0)
                w.Cover = r.GetString(2);
            else
                w.Previews.Add(r.GetString(2));
        });
        Children("item_editions", "a.name,a.language,a.version,a.path,a.folder,a.arguments,a.notes,a.media", (w, _, r) =>
            w.Editions.Add(new Edition
            {
                Name = r.GetString(2), Language = r.GetString(3), Version = r.GetString(4),
                Path = r.GetString(5), Folder = r.GetString(6), Arguments = r.GetString(7), Notes = r.GetString(8),
                Media = JsonSerializer.Deserialize<EditionMedia>(r.GetString(9))
                    ?? throw new InvalidDataException("Invalid edition media.")
            }));
        foreach (var row in rows)
            row.Item.Validate();
        return rows;
    }

    List<CatalogueItem> Read(bool deleted)
    {
        using var c = Open();
        using var tx = c.BeginTransaction(deferred: true);
        return Load(c, tx, deleted).Select(row => row.Item).ToList();
    }

    public List<CatalogueItem> All() => Read(false);
    public List<CatalogueItem> Trash() => Read(true);
    public List<CatalogueItem> ReadActive(IEnumerable<string> ids)
    {
        using var c = Open();
        using var tx = c.BeginTransaction(deferred: true);
        var requested = ids.Distinct(StringComparer.Ordinal).ToArray();
        var found = Load(c, tx, false, requested).ToDictionary(row => row.Item.Id, row => row.Item);
        return requested.Where(found.ContainsKey).Select(id => found[id]).ToList();
    }

    static Dictionary<string, RecordState> States(SqliteConnection c, SqliteTransaction tx, IEnumerable<string> ids)
        => Load(c, tx, ids: ids.ToArray()).ToDictionary(row => row.Item.Id,
            row => new RecordState(JsonSerializer.Serialize(row.Item), row.Deleted), StringComparer.Ordinal);

    static void Write(SqliteConnection c, SqliteTransaction tx, string id, RecordState state)
    {
        using (var remove = Cmd(c, tx, "DELETE FROM items WHERE id=$id", ("$id", id)))
            remove.ExecuteNonQuery();
        if (state.Payload == null)
            return;
        var w = Parse(state.Payload);
        if (w.Id != id)
            throw new InvalidDataException("Record ID mismatch.");
        using (var cmd = Cmd(c, tx, "INSERT INTO items(id,primary_title,creator,circle,developer,collection,franchise,date,type,engine,status,rj,re,notes,favorite,bookmark,rating,deleted) VALUES($id,$primary_title,$creator,$circle,$developer,$collection,$franchise,$date,$type,$engine,$status,$rj,$re,$notes,$favorite,$bookmark,$rating,$deleted)", ("$id", w.Id), ("$primary_title", w.PrimaryTitle), ("$creator", w.Creator), ("$circle", w.Circle), ("$developer", w.Developer), ("$collection", w.Collection), ("$franchise", w.Franchise), ("$date", w.Date), ("$type", w.Type), ("$engine", w.Engine), ("$status", w.Status), ("$rj", w.RJ), ("$re", w.RE), ("$notes", w.Notes), ("$favorite", w.Favorite), ("$bookmark", w.Bookmark), ("$rating", w.Rating), ("$deleted", state.Deleted)))
            cmd.ExecuteNonQuery();
        void WriteRows(string table, IEnumerable<object[]> values)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            foreach (var row in values)
            {
                if (cmd.Parameters.Count == 0)
                {
                    var names = Enumerable.Range(0, row.Length).Select(i => "$v" + i).ToArray();
                    cmd.CommandText = $"INSERT INTO {table} VALUES($id,{string.Join(",", names)})";
                    cmd.Parameters.AddWithValue("$id", id);
                    foreach (var name in names)
                        cmd.Parameters.AddWithValue(name, "");
                }

                for (int i = 0; i < row.Length; i++)
                    cmd.Parameters[i + 1].Value = row[i];
                cmd.ExecuteNonQuery();
            }
        }

        static IEnumerable<object[]> Ordered(IEnumerable<string> values) => values.Select((v, i) => new object[] { i, v });
        WriteRows("item_titles", w.AlternativeTitles.Select((t, i) => new object[]
            { i, t.Text, JsonSerializer.Serialize(t.Tags) }));
        WriteRows("item_tags", Ordered(w.Tags));
        WriteRows("item_genres", Ordered(w.Genres));
        WriteRows("item_artwork", Ordered(w.Previews.Prepend(w.Cover)).Where(row => (string)row[1] != "" || (int)row[0] > 0));
        WriteRows("item_fields", w.Custom.Select((pair, i) => new object[] { i, pair.Key, pair.Value }));
        WriteRows("item_editions", w.Editions.Select((e, i) => new object[]
            { i, e.Name, e.Language, e.Version, e.Path, e.Folder, e.Arguments, e.Notes, JsonSerializer.Serialize(e.Media) }));
    }
}
