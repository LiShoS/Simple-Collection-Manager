using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Scm.Core;
using System.Text.Json;
using System.Text.Json.Nodes;

internal static class CurrentFormatTests
{
    internal static void Run(string temp, Action<bool, string> check, Action<Action, string> throws)
    {
        var root = Directory.CreateDirectory(Path.Combine(temp, "Current")).FullName;
        var prefs = new Preferences();
        prefs.StoredChoices("Creator").Add("North");
        prefs.Profiles.Add("Creator:North", new() { Custom = new() { ["Notes"] = "Example" } });
        var session = ProfileStore.Open(root, "Archive", prefs);
        var dir = ProfileStore.DirectoryFor(root, session.Name);
        var path = Path.Combine(dir, "Library.db");
        var layout = File.ReadAllText(Path.Combine(dir, "Settings.json"));
        var config = session.Database.ReadCatalogueSettings()!;
        using (var doc = JsonDocument.Parse(layout))
            check(!doc.RootElement.TryGetProperty("Profiles", out _) &&
                !doc.RootElement.TryGetProperty("CustomLists", out _) &&
                !doc.RootElement.TryGetProperty("TypeEditorProfiles", out _), "layout contains no duplicate catalogue data");
        using (var doc = JsonDocument.Parse(config))
            check(!doc.RootElement.TryGetProperty("Artists", out _) &&
                doc.RootElement.GetProperty("CustomLists").GetProperty("Creator").GetProperty("Entries")[0].GetString() == "North",
                "starter list uses the same storage as other lists");
        var bad = JsonNode.Parse(config)!;
        bad["CustomLists"]!["Creator"]!["EntryIds"]!.AsObject().Clear();
        throws(() => CatalogueSettings.Apply(new(), bad.ToJsonString()), "load never invents missing list identities");
        throws(() => TemplateStore.Parse("[]"), "unversioned template files are rejected");
        throws(() => JsonSerializer.Deserialize<Edition>("""{"Name":"Incomplete","Path":"track.mp3"}"""),
            "edition media is mandatory");
        throws(() => new CatalogueItem { PrimaryTitle = "Invalid", Rating = 6 }.Validate(), "ratings stop at five");
        throws(() => new CatalogueItem { PrimaryTitle = "Invalid", Editions =
            [new() { Media = new() { Kinds = ["Audio", "Audio"] } }] }.Validate(), "duplicate edition media rejected");

        var db = session.Database;
        var entries = Enumerable.Range(1, 103).Select(n => new CatalogueItem
        {
            PrimaryTitle = "Card " + n, Creator = "North", Rating = n % 6,
            AlternativeTitles = [new("Label " + n, ["Custom tag"])], Tags = ["Summer"],
            Editions = [new Edition { Media = new() { Kinds = ["Audio"], Audio = n + ".mp3" } }]
        }).ToArray();
        db.SaveMany(entries);
        db.Delete(entries[1].Id);
        var ordered = db.ReadActive([entries[5].Id, entries[1].Id, entries[4].Id, entries[5].Id]);
        check(ordered.Select(w => w.Id).SequenceEqual([entries[5].Id, entries[4].Id]) &&
            ordered[0].Editions.Single().Media.Audio == "6.mp3", "batched reads retain order and exclude repeats and trash");
        check(db.ReadActive([]).Count == 0, "empty selection never returns the catalogue");
        var missing = Directory.CreateDirectory(ProfileStore.DirectoryFor(root, "Missing")).FullName;
        var damaged = Directory.CreateDirectory(ProfileStore.DirectoryFor(root, "Damaged")).FullName;
        var damagedPath = Path.Combine(damaged, "Library.db");
        File.WriteAllText(damagedPath, "unreadable");
        var clean = File.ReadAllBytes(path);
        var search = Library.SearchLibraries(root, "north\tSUMMER");
        check(search.Matches.Count == 100 && search.Limited && search.Matches.All(r => r.Id != entries[1].Id),
            "search reports truncation, matches all terms and excludes recycled entries");
        check(search.Unavailable.ToHashSet().SetEquals(["Damaged", "Missing"]) &&
            !File.Exists(Path.Combine(missing, "Library.db")) && File.ReadAllText(damagedPath) == "unreadable" &&
            File.ReadAllBytes(path).SequenceEqual(clean) && ProfileStore.StartupName(root) == "Archive",
            "search reports broken libraries without creating, changing or switching databases");
        check(Library.SearchLibraries(root, "label 103").Matches.Single().Id == entries[102].Id, "alternate title search");
        throws(() => Library.SearchLibraries(root, "  "), "blank all-library searches rejected");

        var types = new Preferences();
        foreach (var type in new[] { "Game", "Manga" })
        {
            var editor = types.EditorProfile(type);
            editor.ExtraFields = ["Size"];
            editor.Rules = [new("Size", "Number", []) { Unit = type == "Game" ? "GB" : "MB" }];
            editor.BuiltIns["Date"] = new("Date", "Caption", []);
            editor.VisibleFields.Remove("Creator");
            types.SetEditorProfile(type, editor);
        }
        var game = new CatalogueItem { PrimaryTitle = "First", Type = "Game" };
        var book = new CatalogueItem { PrimaryTitle = "Second", Type = "Manga" };
        var edits = new CatalogueEdits(types, [game, book], () => []);
        throws(() => edits.Bulk([game, book], "@custom:Size", "1"), "bulk editing rejects different measurement units");
        throws(() => edits.Bulk([game], "Creator", "North"), "hidden starter fields cannot be overwritten by bulk editing");
        throws(() => edits.Bulk([game], "Date", "2026"), "native bulk action cannot bypass a retyped field");
        check(edits.Bulk([game], "@builtin:Date", "Autumn").Single().Date == "Autumn" && game.Date == "",
            "bulk edit uses typed starter definition without mutating its source");
        var csv = Path.Combine(root, "in.csv");
        File.WriteAllText(csv, "PrimaryTitle,Price, price \nExample,1,2");
        throws(() => Exchange.Read(csv), "ambiguous additional headers rejected before import");
        File.WriteAllText(csv, "PrimaryTitle,Id\nExample,unused");
        throws(() => Exchange.Read(csv), "unversioned exports with reserved identity column rejected");
        File.WriteAllText(csv, "PrimaryTitle,Custom\nExample,\"{\"\"A\"\":\"\"1\"\",\"\"A\"\":\"\"2\"\"}\"");
        throws(() => Exchange.Read(csv), "duplicate JSON metadata cannot silently overwrite a value");
        var xlsx = Path.Combine(root, "in.xlsx");
        Exchange.Write(xlsx, [entries[0]]);
        using (var workbook = new XLWorkbook(xlsx))
        {
            workbook.Worksheet("SCM_Format").Delete();
            workbook.Save();
        }
        throws(() => Exchange.Read(xlsx), "unversioned SCM workbook rejected");
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        c.Open();
        using var cmd = c.CreateCommand();
        Library.ValidateBackupFile(path);
        cmd.CommandText = "INSERT INTO journal_items(work_id,seq) VALUES ('missing',1)";
        cmd.ExecuteNonQuery();
        throws(() => Library.ValidateBackupFile(path), "backup rejects an unrelated history link");
        cmd.CommandText = "DELETE FROM journal_items";
        cmd.ExecuteNonQuery();
        throws(() => Library.ValidateBackupFile(path), "backup rejects missing history links");
        cmd.CommandText = "UPDATE journal SET changes=changes";
        cmd.ExecuteNonQuery();
        Library.ValidateBackupFile(path);
        cmd.CommandText = "DROP TRIGGER journal_items_delete; CREATE TRIGGER journal_items_delete AFTER DELETE ON journal BEGIN SELECT 1; END";
        cmd.ExecuteNonQuery();
        c.Close();
        var original = File.ReadAllBytes(path);
        throws(() => new Library(path), "altered history trigger rejected even with the right name");
        check(File.ReadAllBytes(path).SequenceEqual(original), "rejected schema remains byte-for-byte unchanged");
    }
}
