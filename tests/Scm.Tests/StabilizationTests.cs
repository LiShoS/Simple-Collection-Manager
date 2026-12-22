using Scm.Core;
using System.Text;

static class StabilizationTests
{
    public static void Run(string temp, Action<bool, string> check, Action<Action, string> throws)
    {
        var root = Directory.CreateDirectory(Path.Combine(temp, "SCM041")).FullName;
        var path = Path.Combine(root, "catalogue.db");
        var prefs = new Preferences();
        var profile = new TypeEditorProfile();
        var good = new CatalogueItem
        {
            PrimaryTitle = "Valid",
            Type = "Game"
        };
        var invalid = new Dictionary<string, string>();
        foreach (var(kind, value, bad)in new[]
        {
            ("Number", "12", "12e"),
            ("Date", "29/02/2024", "31/02/2024"),
            ("Link", "https://example.org", "file:///test"),
            ("List", "digital", "obsolete"),
            ("Checkbox", "true", "no")
        }

        )
        {
            profile.ExtraFields.Add(kind);
            profile.Rules.Add(new(kind, kind, new() { "Digital", "Paper" }));
            good.Custom[kind] = value;
            invalid[kind] = bad;
        }

        prefs.SetEditorProfile("Game", profile);
        var db = new Library(path, prefs);
        foreach (var pair in invalid)
        {
            var bad = good.Clone();
            bad.Id = Guid.NewGuid().ToString("N");
            bad.Custom[pair.Key] = pair.Value;
            throws(() => FieldRule.ValidateRows(new[] { good, bad }, prefs), "preview rejects invalid " + pair.Key);
            if (pair.Key != "Number")
                continue;
            foreach (var ext in new[]
            {
                ".csv",
                ".xlsx"
            }

            )
            {
                var file = Path.Combine(root, "import" + ext);
                Exchange.Write(file, new[] { good, bad });
                var rows = Exchange.Read(file);
                throws(() => db.SaveMany(rows), "database rejects invalid typed import " + ext);
                check(db.All().Count == 0, "typed import leaves no partial rows " + ext);
            }
        }

        db.SaveMany(new[] { good });
        check(db.All().Single().Custom["List"] == "digital", "case-insensitive list import preserves original");
        foreach (var pair in invalid)
        {
            var bad = good.Clone();
            bad.Custom[pair.Key] = pair.Value;
            throws(() => db.Save(bad), "update rejects invalid " + pair.Key);
        }

        check(db.All().Single().Custom["Number"] == "12", "failed updates leave existing data intact");
        var badNew = good.Clone();
        badNew.Id = Guid.NewGuid().ToString("N");
        badNew.Custom["Number"] = "12e";
        throws(() => db.Save(badNew), "upsert cannot bypass validation on new records");
        var badDate = good.Clone();
        badDate.Date = "Spring 2002";
        throws(() => db.Save(badDate), "save rejects nonstandard release date");
        var other = CatalogueSettings.Clone(prefs);
        other.SetEditorProfile("Manga", new() { ExtraFields = new() { "Number" }, Rules = new() { new("Number", "List", new() { "One", "Two" }) } });
        db.SaveMany(Array.Empty<CatalogueItem>(), false, "Add Manga fields", other);
        var changed = good.Clone();
        changed.Type = "Manga";
        throws(() => db.Save(changed), "type change validates destination rules");
        check(db.All().Single().Type == "Game", "invalid type change rolled back");
        var batch = good.Clone();
        batch.PrimaryTitle = "Unsaved";
        throws(() => db.SaveMany(new[] { batch, badNew }, false), "entire update batch rejected on invalid value");
        check(db.All().Single().PrimaryTitle == "Valid", "failed batch leaves title unchanged");
        var revised = CatalogueSettings.Clone(other);
        revised.SetEditorProfile("Game", new() { ExtraFields = new() { "Number" }, Rules = new() { new("Number", "List", new() { "One", "Two" }) } });
        throws(() => db.SaveMany(Array.Empty<CatalogueItem>(), false, "Change field rules", revised), "rule change rejects incompatible existing record");
        db.Delete(good.Id);
        throws(() => db.SaveMany(Array.Empty<CatalogueItem>(), false, "Change field rules", revised), "rule change also validates recycle bin");
        db.Recover(new[] { good.Id });
        var converted = good.Clone();
        converted.Custom["Number"] = "One";
        db.SaveMany(new[] { converted }, false, "Change value and rule together", revised);
        check(db.All().Single().Custom["Number"] == "One", "compatible record and rule change commits atomically");
        check(db.Undo() && db.All().Single().Custom["Number"] == "12", "undo restores matching original record and rule");
        check(db.Redo() && db.All().Single().Custom["Number"] == "One", "redo restores matching new record and rule");
        check(db.Undo(), "return to original valid rule and value");
        var missingType = good.Clone();
        missingType.Type = "";
        throws(() => db.Save(missingType), "database rejects blank item type");
        var old = good.Clone();
        old.Id = Guid.NewGuid().ToString("N");
        old.Cover = "scm-artwork:" + new string ('a', 64) + ".png";
        db.Save(old);
        var copy = old.Clone();
        copy.Id = Guid.NewGuid().ToString("N");
        copy.PrimaryTitle = "Copy";
        copy.Cover = ArtworkStore.Copy(root, "", copy.Cover, copy.Cover == old.Cover);
        db.SaveMany(new[] { copy }, copyFrom: old.Id);
        var saved = db.All().Single(x => x.Id == copy.Id);
        check(saved.Custom["Number"] == "12" && saved.Cover == old.Cover, "copy preserves valid metadata and missing artwork");
        throws(() => db.SaveMany(new[] { copy }, false, copyFrom: old.Id), "copy cannot overwrite an existing ID");
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Date = "Spring 2003";
        throws(() => db.SaveMany(new[] { copy }, copyFrom: old.Id), "copy rejects invalid date");
        copy.Date = old.Date;
        copy.Custom["Number"] = "12e";
        throws(() => db.SaveMany(new[] { copy }, copyFrom: old.Id), "copy rejects invalid custom value");
        throws(() => db.SaveMany(new[] { copy }, copyFrom: Guid.NewGuid().ToString("N")), "copy requires an existing source");
        foreach (var ext in new[]
        {
            ".csv",
            ".xlsx"
        }

        )
        {
            var file = Path.Combine(root, "valid" + ext);
            Exchange.Write(file, new[] { good });
            var rows = Exchange.Read(file);
            FieldRule.ValidateRows(rows, other);
            check(rows.Single().Custom["Number"] == "12", "valid typed export can be reimported " + ext);
        }

        good.SetGenres(new[] { "RPG", "Puzzle", "Horror" });
        good.ChangeType("Manga", new HashSet<string>(new[] { "puzzle", "Horror" }, StringComparer.OrdinalIgnoreCase));
        check(good.Type == "Manga" && good.Genres.SequenceEqual(new[] { "Puzzle", "Horror" }), "type change promotes first compatible genre");
        var folder = Directory.CreateDirectory(Path.Combine(root, "media")).FullName;
        var edition = new Edition
        {
            Folder = folder
        };
        var archive = Path.Combine(folder, "pages.7z");
        File.WriteAllBytes(archive, Convert.FromBase64String("N3q8ryccAAT5C/JDhAAAAAAAAAAVAAAAAAAAAKLOFT8BABBhbHBoYWJyYXZvY2hhcmxpZQDgAJQAZ10AAIEzB64Pz0tvjAeww9oq11hkrLN4zlTdpEpvgsqT/Kklev3HWoBIEV9G1+0ef2oekUVbNWgo4ZUZkolCKmTdOrldo5XSEUlgSm0kHHTT60H+4p8aSUyoWQO0eQNNWW/gEHUd8AAAAAAXBhUBCW8ABwsBAAEhIQEYDICVAAA="));
        var pages = ComicArchive.Pages(archive, new HashSet<string> { ".png" }, 100);
        var values = pages.Select(p => Encoding.UTF8.GetString(ComicArchive.Read(archive, p.Name, p.Index, 100, default))).ToArray();
        check(values.SequenceEqual(new[] { "alpha", "bravo", "charlie" }), "solid archive distinguishes identical page names and sizes");
        var ahead = ComicArchive.ReadAhead(archive, pages[0].Name, pages[0].Index, 100, 16, default);
        check(ahead.Count == 3 && pages.All(p => ahead[p.Index].Bytes.SequenceEqual(ComicArchive.Read(archive, p.Name, p.Index, 100, default))), "one solid decoding pass returns following duplicate-name pages");
        var limited = ComicArchive.ReadAhead(archive, pages[0].Name, pages[0].Index, 100, 4, default);
        check(limited.Count == 1, "solid archive read-ahead respects byte budget");
        var cache = new ComicArchiveCache(archive, 100);
        foreach (var page in pages.Concat(pages.AsEnumerable().Reverse()))
        {
            var data = cache.Read(page.Name, page.Index, default);
            check(data.SequenceEqual(ComicArchive.Read(archive, page.Name, page.Index, 100, default)), "cached archive page " + page.Index + " matches direct read");
        }

        var firstPage = pages[0];
        check(ReferenceEquals(cache.Read(firstPage.Name, firstPage.Index, default), cache.Read(firstPage.Name, firstPage.Index, default)), "archive repeated page uses cache");
        throws(() => cache.Read(firstPage.Name, firstPage.Index, new CancellationToken(true)), "cached read respects cancellation");
        File.SetLastWriteTimeUtc(archive, File.GetLastWriteTimeUtc(archive).AddMinutes(-1));
        throws(() => cache.Read(firstPage.Name, firstPage.Index, default), "cache rejects changed archive");
        check(MediaSelection.Preferred("", edition) == new MediaTarget(archive, MediaKind.Viewer), "folder opens the only archive");
        File.WriteAllText(Path.Combine(folder, "second.cbr"), "");
        throws(() => MediaSelection.Preferred("", edition), "multiple archives require explicit choice");
        File.WriteAllText(Path.Combine(folder, "loose.png"), "");
        check(MediaSelection.Preferred("", edition) == new MediaTarget(folder, MediaKind.Viewer), "loose images retain folder priority");
        File.WriteAllText(Path.Combine(folder, "movie.mp4"), "");
        check(MediaSelection.Preferred("", edition).Kind == MediaKind.Video, "video outranks archives and images");
    }
}
