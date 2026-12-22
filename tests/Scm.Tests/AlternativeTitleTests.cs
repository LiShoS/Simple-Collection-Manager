using Microsoft.Data.Sqlite;
using Scm.Core;
using System.Text.Json;

internal static class AlternativeTitleTests
{
    internal static void Run(string temp, Action<bool, string> check, Action<Action, string> throws)
    {
        var root = Path.Combine(temp, "Title labels");
        var db = ProfileStore.Open(root, "Books", new Preferences()).Database;
        var path = Path.Combine(ProfileStore.DirectoryFor(root, "Books"), "Library.db");
        var item = new CatalogueItem
        {
            PrimaryTitle = "Northbound",
            AlternativeTitles =
            [
                new(" 北へ ", [" Original ", "日本語", "original"]),
                new("Kita e", ["Romaji"]),
                new("KITA E", ["Hepburn", "romaji"]),
                new("Northbound", ["English"]),
                new("К северу", [])
            ],
            Tags = ["Travel"],
            Editions = [new Edition { Folder = @"C:\PrivateParent\WorkFiles" }]
        };
        db.Save(item);
        var original = db.All().Single();
        check(original.AlternativeTitles.Select(t => t.Text).SequenceEqual(["北へ", "Kita e", "Northbound", "К северу"]),
            "alternative spellings keep source order and allow a tag on the primary spelling");
        check(original.AlternativeTitles[0].Tags.SequenceEqual(["Original", "日本語"]) &&
            original.AlternativeTitles[1].Tags.SequenceEqual(["Romaji", "Hepburn"]),
            "repeated names combine distinct tags in first-use order");
        check(original.Tags.SequenceEqual(["Travel"]) && original.AlternativeTitles.Last().Tags.Count == 0,
            "personal tags and untagged names are independent");
        var clone = original.Clone();
        clone.AlternativeTitles[1].Tags.Clear();
        check(original.AlternativeTitles[1].Tags.Count == 2, "copying isolates tag lists");
        check(ReviewTools.Duplicates([original, new() { PrimaryTitle = "Hepburn" }]).Count == 0 &&
            ReviewTools.Duplicates([original, new() { PrimaryTitle = "kita e" }]).Count == 1,
            "only actual spellings participate in duplicate detection");
        var match = Library.SearchLibraries(root, "northbound hepburn").Matches.Single();
        check(match.MatchedTitle?.Text == "Kita e", "cross-library search explains a title tag match");
        check(Library.SearchLibraries(root, "PrivateParent").Matches.Count == 0 &&
            Library.SearchLibraries(root, "WorkFiles").Matches.Single().Id == original.Id,
            "search finds assigned folders without indexing private parent directories");
        string snapshot = JsonSerializer.Serialize(original.AlternativeTitles);
        bool Intact(CatalogueItem w) => JsonSerializer.Serialize(w.AlternativeTitles) == snapshot;
        foreach (var ext in new[] { ".csv", ".xlsx" })
        {
            var file = Path.Combine(temp, "title labels" + ext);
            Exchange.Write(file, [original]);
            check(Intact(Exchange.Read(file).Single()), "Unicode, multiple and empty title tags survive " + ext);
        }

        foreach (var invalid in new AlternativeTitle[]
        {
            new("", ["Stray"]), new("One", null!), new("Title", [" "]), new("Title", ["A,B"]), new("Title", [null!])
        })
        {
            var bad = original.Clone();
            bad.AlternativeTitles = [invalid];
            throws(() => db.Save(bad), "invalid alternative title fails before commit");
        }
        check(db.History().Count == 1 && Intact(db.All().Single()), "rejected title edits leave no data or history changes");
        db.Save(clone);
        check(db.Undo() && Intact(db.All().Single()), "undo restores only the edited tags");
        check(db.Redo() && db.All().Single().AlternativeTitles[1].Tags.Count == 0 && db.Undo(),
            "redo preserves cleared tags and title alignment");
        db.Delete(original.Id);
        check(Intact(db.Trash().Single()), "recycling retains alternative titles");
        db.Recover([original.Id]);
        var archive = Path.Combine(temp, "title-labels.zip");
        BackupService.Create(root, archive);
        var restored = Path.Combine(temp, "Title copy");
        BackupService.Extract(archive, restored);
        check(Intact(ProfileStore.Open(restored, "Books").Database.All().Single()), "full backup retains alternative titles and tags");

        var many = Enumerable.Range(1, Library.SearchBatchSize + 1)
            .Select(i => new CatalogueItem { PrimaryTitle = "Series " + i }).ToArray();
        many[^1].AlternativeTitles.Add(new("End", ["Final volume"]));
        db.SaveMany(many);
        check(Library.SearchLibraries(root, "Final volume").Matches.Single().Id == many[^1].Id,
            "rare title tag found beyond the first search page");
        var crowded = Library.SearchLibraries(root, "Series");
        check(crowded.Limited && crowded.Matches.Count == 100 && crowded.Matches.Select(m => m.Id).Distinct().Count() == 100,
            "broad searches keep the per-library result limit");

        var offline = path + ".disconnected";
        File.Move(path, offline);
        throws(() => db.All(), "disconnected database fails a live read");
        throws(() => db.Save(original), "disconnected database fails a live write");
        check(!File.Exists(path), "live operations never create replacement files");
        File.Move(offline, path);
        using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            c.Open();
            using var command = c.CreateCommand();
            command.CommandText = "DELETE FROM catalogue_config";
            command.ExecuteNonQuery();
        }
        var previous = File.ReadAllBytes(archive);
        throws(() => new Library(path), "opening a database with missing catalogue configuration fails");
        throws(() => BackupService.Create(root, archive), "incomplete catalogue cannot replace a full backup");
        check(File.ReadAllBytes(archive).SequenceEqual(previous), "failed backup preserves the last verified archive");
        var live = ProfileStore.Open(restored, "Books").Database;
        throws(() => ProfileRecovery.Restore(restored, "Books", path), "startup restore rejects missing catalogue configuration");
        check(Intact(live.All().Single()), "failed startup restore preserves the live collection");
    }
}
