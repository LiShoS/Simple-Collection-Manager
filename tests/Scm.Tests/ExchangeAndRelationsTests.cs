using Scm.Core;
using ClosedXML.Excel;
using System.Text.Json;

internal static class ExchangeAndRelationsTests
{
    public static void Run(string temp, Action<bool, string> check, Action<Action, string> throws)
    {
        var root = Path.Combine(temp, "SCM050");
        string path = Path.Combine(root, "Profiles", "Default", "Library.db");
        var prefs = new Preferences();
        prefs.SetEditorProfile("Game", new() { VisibleFields = ["Genre"], ExtraFields = new() { "Pages" }, Rules = new() { new("Pages", "Number", new()) } });
        prefs.SetGenreChoices("Game", new[] { "Mystery", "RPG" });
        var db = new Library(path, prefs);
        var w = new CatalogueItem
        {
            PrimaryTitle = "'Title",
            Type = "Game",
            Genres = new()
            {
                "Mystery",
                "RPG"
            },
            Tags = new()
            {
                "Tag",
                "Other"
            },
            AlternativeTitles = new()
            {
                new("Title B", ["English"]),
                new("Title C", [])
            },
            Custom = new()
            {
                {
                    " Pages ",
                    "12"
                },
                {
                    "Text",
                    "Hi"
                }
            },
            Editions = new()
            {
                new()
                {
                    Name = "A",
                    Path = "one",
                    Arguments = "--test"
                },
                new()
                {
                    Name = "B",
                    Folder = "Folder",
                    Language = "JP"
                }
            },
            Notes = "  First \"quoted\", line\n\nLast line  \n"
        };
        db.Save(w);
        var json = JsonSerializer.Serialize(w);
        db = new Library(path);
        check(JsonSerializer.Serialize(db.All().Single()) == json, "all normalized child rows survive reopen in order");
        check(w.Custom.ContainsKey("Pages"), "custom names trimmed before storing");
        w.Custom["pages"] = "77";
        throws(() => db.Save(w), "case-equivalent field names rejected");
        check(db.All().Single().Custom["Pages"] == "12", "conflicting field update leaves original unchanged");
        w.Custom.Remove("pages");
        var edits = new CatalogueEdits(prefs, db.All(), db.Trash);
        var changed = edits.Genre("Game", "rename", "RPG", "Adventure")!;
        db.SaveMany(changed.Items, false, changed.Label, changed.Settings);
        check(db.All().Single().Genres.SequenceEqual(new[] { "Mystery", "Adventure" }), "genre edits update ordered relations");
        check(db.Undo() && JsonSerializer.Serialize(db.All().Single()) == json, "undo restores complete normalized item");
        var batch = edits.Bulk(db.All(), "GenreRemove", "Mystery");
        check(batch.Single().Genres.FirstOrDefault() == "RPG" && db.All().Single().Genres.FirstOrDefault() == "Mystery", "bulk preview isolated and genre promoted");
        db.Delete(w.Id);
        check(JsonSerializer.Serialize(db.Trash().Single()) == json && !db.ReadActive([w.Id]).Any(), "recycling preserves all child rows");
        db.Recover([w.Id]);
        check(JsonSerializer.Serialize(db.ReadActive([w.Id]).Single()) == json, "recovery restores all child rows");
        var moved = Path.Combine(temp, "MovedFile");
        Directory.CreateDirectory(moved);
        var install = Path.Combine(moved, "setup.exe");
        File.WriteAllText(install, "inert test file");
        var missing = new Edition
        {
            Path = Path.Combine(moved, "Game.exe"),
            Folder = moved
        };
        throws(() => MediaSelection.Preferred("", missing), "missing explicit file cannot fall through to installer");
        check(MediaSelection.Preferred("", new Edition { Folder = moved }).Path == install, "folder-only selection still works");
        var sheetFile = Path.Combine(temp, "Padded.xlsx");
        using (var book = new XLWorkbook())
        {
            var sheet = book.AddWorksheet("Catalog");
            sheet.Cell(1, 1).Value = "PrimaryTitle";
            sheet.Cell(1, 2).Value = "Type";
            sheet.Cell(1, 3).Value = " Pages ";
            sheet.Cell(2, 1).Value = "Book";
            sheet.Cell(2, 2).Value = "Game";
            sheet.Cell(2, 3).Value = "abc";
            book.SaveAs(sheetFile);
        }

        var invalid = Exchange.Read(sheetFile);
        throws(() => FieldRule.ValidateRows(invalid, prefs), "padded Excel heading cannot evade number validation in preview");
        throws(() => db.SaveMany(invalid), "invalid imported number cannot reach storage");
        var many = w.Clone();
        many.Previews = Enumerable.Range(1, 420).Select(i => ArtworkStore.Prefix + i.ToString("x64") + ".png").ToList();
        var longNotes = new string ('x', 33000) + " 🚀\r\nfinish";
        var another = w.Clone();
        another.Id = Guid.NewGuid().ToString("N");
        another.Notes = longNotes;
        foreach (var ext in new[]
        {
            ".csv",
            ".xlsx"
        }

        )
        {
            string output = Path.Combine(temp, "roundtrip" + ext);
            Exchange.Write(output, new[] { many, another });
            var rows = Exchange.Read(output);
            check(rows[0].PrimaryTitle == many.PrimaryTitle && rows[0].Notes == many.Notes, "apostrophe, quotes, whitespace and blank lines " + ext);
            check(rows[0].Previews.SequenceEqual(many.Previews) && rows[1].Notes == longNotes, "420 previews and long Unicode notes " + ext);
            if (ext == ".xlsx")
            {
                using (var book = new XLWorkbook(output))
                {
                    book.Worksheets.Delete("SCM_LongValues");
                    book.Save();
                }

                throws(() => Exchange.Read(output), "missing Excel overflow sheet fails loudly");
            }
        }

        var original = Path.Combine(temp, "original.png");
        File.WriteAllBytes(original, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        string reference = ArtworkStore.Copy(root, "", original);
        w.Cover = reference;
        w.Previews = [reference];
        db.Save(w);
        string managed = ArtworkStore.Resolve(root, reference), zip = Path.Combine(temp, "full050.zip");
        BackupService.Create(root, zip);
        byte[] healthy = File.ReadAllBytes(zip);
        File.Delete(managed);
        check(StorageReview.Scan(root).Missing.Contains(reference), "review lists missing original by content ID");
        throws(() => BackupService.Create(root, zip), "cannot back up missing managed cover");
        check(File.ReadAllBytes(zip).SequenceEqual(healthy), "failed backup leaves previous ZIP byte-identical");
        throws(() => ArtworkStore.Repair(root, reference, install), "repair rejects a different file");
        ArtworkStore.Repair(root, reference, original);
        File.WriteAllBytes(managed, [1, 2, 3]);
        check(StorageReview.Scan(root).Damaged.Contains(reference), "review lists corrupted image");
        throws(() => BackupService.Create(root, zip), "corruption cannot be masked by new manifest hashes");
        check(ArtworkStore.Copy(root, "", original) == reference && File.ReadAllBytes(managed).SequenceEqual(File.ReadAllBytes(original)), "re-adding original repairs damaged deduplicated image");
        w.Cover = "";
        w.Previews.Clear();
        db.Save(w);
        File.Delete(managed);
        throws(() => BackupService.Create(root, zip), "backup catches history-only missing preview");
        var restored = Path.Combine(temp, "restored050");
        BackupService.Extract(zip, restored);
        var recovered = new Library(Path.Combine(restored, "Profiles", "Default", "Library.db")).All().Single();
        check(recovered.Cover == reference && File.ReadAllBytes(ArtworkStore.Resolve(restored, reference)).SequenceEqual(File.ReadAllBytes(original)), "last good backup restores normalized data and original artwork");
    }
}
