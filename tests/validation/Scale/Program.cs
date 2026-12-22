using Scm.Core;
using System.Diagnostics;

var root = Directory.CreateTempSubdirectory("scm-scale");
try
{
    var path = Path.Combine(root.FullName, "Profiles", "Scale", "Library.db");
    var db = new Library(path);
    var items = Enumerable.Range(1, 10000).Select(i => new CatalogueItem { PrimaryTitle = "Fixture " + i, Creator = "Artist " + (i % 130), Genres = ["Primary", "Secondary"], Custom = new() { { "Volume", i.ToString() } }, AlternativeTitles = [new("Alternative " + i, ["Original", "Japanese"])], Tags = ["One", "Two"], Editions = [new() { Name = "A", Path = "missing/" + i + ".zip" }] }).ToArray();
    Console.WriteLine("SCM synthetic SQLite test, 10,000 items, .NET 10, single run. Includes history.");
    var t = Stopwatch.StartNew();
    void Time(string name)
    {
        Console.WriteLine(name + " " + t.ElapsedMilliseconds + " ms");
        t.Restart();
    }

    db.SaveMany(items);
    Time("Insert 10,000");
    db = new Library(path);
    var loaded = db.All();
    Time("Reopen + hydrate all");
    var broad = Library.SearchLibraries(root.FullName, "Japanese");
    if (!broad.Limited || broad.Matches.Count != 100 || broad.Unavailable.Count != 0)
        throw new Exception("broad search");
    Time("Find 100 common title tags");
    var narrow = Library.SearchLibraries(root.FullName, "Alternative 10000");
    if (narrow.Matches.Single().Id != items[^1].Id || narrow.Matches[0].MatchedTitle?.Text != "Alternative 10000")
        throw new Exception("rare alternative spelling");
    Time("Find the last alternative title across 10,000 records");
    Console.WriteLine("PASS: common and rare title searches match the expected records.");
    var item = loaded[5000];
    item.PrimaryTitle = "Edited";
    db.Save(item);
    Time("Save one edit");
    if (db.ReadActive([item.Id]).Single().PrimaryTitle != "Edited")
        throw new Exception("edit");
    if (!db.Undo() || !db.Redo() || !db.Undo() || !db.Undo() || db.All().Count != 0)
        throw new Exception("undo");
    Time("Undo single and bulk, including single redo and read-back");
    if (!db.Redo())
        throw new Exception("redo");
    var restored = db.All().ToDictionary(x => x.Id);
    foreach (var w in items)
        if (System.Text.Json.JsonSerializer.Serialize(w) != System.Text.Json.JsonSerializer.Serialize(restored[w.Id]))
            throw new Exception("mismatch");
    Time("Redo 10,000 and verify all serialized metadata");
    Console.WriteLine("PASS: 10,000 records restored exactly.");
    var backup = Path.Combine(root.FullName, "verified.db");
    db.Backup(backup);
    Time("Verified database backup (10,000 records, undo and redo history)");
    var backedUp = new Library(backup);
    if (backedUp.All().Count != items.Length || !backedUp.Redo() || backedUp.ReadActive([item.Id]).Single().Title != "Edited")
        throw new Exception("backup did not preserve the redo branch");
    Console.WriteLine("PASS: verified scale backup restores its records and redo branch.");
}
finally
{
    root.Delete(true);
}
