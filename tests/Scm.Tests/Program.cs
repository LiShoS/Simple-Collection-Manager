using Scm.Core;
using System.Text;
using Microsoft.Data.Sqlite;

if (args is ["--editor-bridge"])
{
    EditorBridge.Run();
    return;
}

static Preferences RoundTrip(Preferences prefs, string layoutFile)
{
    prefs.Save(layoutFile);
    var result = Preferences.Load(layoutFile);
    CatalogueSettings.Apply(result, CatalogueSettings.Capture(prefs));
    return result;
}

var temp = Path.Combine(Path.GetTempPath(), "SCMTests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
int tests = 0;
Exception? testFailure = null;
void Check(bool ok, string name)
{
    if (!ok)
        throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
    tests++;
}

void Throws(Action f, string name)
{
    try
    {
        f();
    }
    catch
    {
        Check(true, name);
        return;
    }

    throw new Exception("FAIL: " + name);
}

try
{
    var db = new Library(Path.Combine(temp, "Library.db"));
    static bool SameTitles(CatalogueItem a, CatalogueItem b) =>
        a.AlternativeTitles.Count == b.AlternativeTitles.Count &&
        a.AlternativeTitles.Zip(b.AlternativeTitles).All(pair => pair.First.Text == pair.Second.Text &&
            pair.First.Tags.SequenceEqual(pair.Second.Tags));
    var titleFixture = new CatalogueItem
    {
        PrimaryTitle = "New title",
        AlternativeTitles = new()
        {
            new("Alternate title", ["English", "Fan translation"]),
            new("旧題", ["Original"]),
            new("Old title", [])
        }
    };
    titleFixture.Validate();
    Check(titleFixture.Title == "New title" && titleFixture.AllTitles().Contains("旧題") && titleFixture.SearchText().Contains("Alternate title"), "primary and alternative titles stored in one model");
    Check(ReviewTools.Duplicates(new[] { titleFixture, new CatalogueItem { PrimaryTitle = "Alternate title" } }).Count == 1, "alternative titles included in duplicate detection");
    foreach (var ext in new[]
    {
        ".csv",
        ".xlsx"
    }

    )
    {
        var titleExport = Path.Combine(temp, "TitleExport" + ext);
        Exchange.Write(titleExport, new[] { titleFixture });
        var titleRoundtrip = Exchange.Read(titleExport).Single();
        Check(titleRoundtrip.PrimaryTitle == titleFixture.PrimaryTitle && SameTitles(titleRoundtrip, titleFixture), "title round trip " + ext);
    }

    var newPrefs = new Preferences
    {
        ItemTypeLabel = "Media",
        AccentColor = "#648eaa",
        CornerRadius = 3,
        Density = "Compact"
    };
    Check(!newPrefs.PublicationTypes.Contains("Game + CG"), "hybrid removed from new defaults");
    Check(newPrefs.Choices("Type", new[] { new CatalogueItem { PrimaryTitle = "Existing hybrid", Type = "Game + CG" } }).Contains("Game + CG"), "existing hybrid items remain available");
    var appearancePath = Path.Combine(temp, "Appearance.json");
    newPrefs.Save(appearancePath);
    var newPrefsLoaded = Preferences.Load(appearancePath);
    Check(newPrefsLoaded.ItemTypeLabel == "Media" && newPrefsLoaded.AccentColor == "#648eaa" && newPrefsLoaded.CornerRadius == 3 && newPrefsLoaded.Density == "Compact", "appearance and category settings persist");
    Check(Preferences.ValidAccent("#aabbcc") && !Preferences.ValidAccent("red;"), "accent validation");
    Throws(() => CatalogueSettings.Apply(new Preferences(), "{}"), "incomplete catalogue settings rejected");
    var customType = new Preferences();
    customType.PublicationTypes.Insert(7, "Game + CG");
    customType.SetGenreChoices("Game + CG", new[] { "Custom" });
    customType.SetEditorProfile("Game + CG", new() { ExtraFields = ["Pages"] });
    customType.TypeActions["Game + CG"] = "Image gallery";
    var savedType = new Preferences();
    CatalogueSettings.Apply(savedType, CatalogueSettings.Capture(customType));
    Check(savedType.PublicationTypes.SequenceEqual(customType.PublicationTypes), "explicit custom types survive settings reload");
    Check(savedType.GenreChoices("Game + CG", Array.Empty<CatalogueItem>()).Contains("Custom"), "custom genre survives reload");
    Check(savedType.EditorProfile("Game + CG").ExtraFields.SequenceEqual(new[] { "Pages" }), "custom fields survive reload");
    Check(savedType.MediaAction("Game + CG") == "Image gallery", "custom type action survives reload");
    var w = new CatalogueItem
    {
        AlternativeTitles = new()
        {
            new("日本語タイトル", ["Original", "日本語"]),
            new("Nihongo", ["Romaji"])
        },
        PrimaryTitle = "Example, \"title\"",
        Date = "2020-06-01",
        Creator = "Example creator",
        Type = "Manga",
        Status = "Owned",
        Notes = "Line one\nLine two",
        Custom = new()
        {
            {
                "Shelf",
                "A-1"
            }
        },
        Editions = new()
        {
            new()
            {
                Name = "Original",
                Path = "作品\\book.cbz",
                Language = "Japanese"
            },
            new()
            {
                Name = "Translation",
                Path = "作品\\translated.cbz",
                Language = "English"
            }
        }
    };
    Check(db.All().Count == 0, "empty library");
    db.Save(w);
    var loaded = db.All().Single();
    Check(SameTitles(loaded, w) && loaded.Editions.Count == 2 && loaded.Custom["Shelf"] == "A-1", "SQLite Unicode/edition/custom-field round trip");
    loaded.PrimaryTitle = "Changed";
    db.Save(loaded);
    Check(db.All().Single().PrimaryTitle == "Changed", "update by ID");
    var clone = loaded.Clone();
    clone.Editions[0].Name = "Different";
    Check(loaded.Editions[0].Name == "Original", "editor clone isolation");
    Throws(() => db.SaveMany(new[] { new CatalogueItem { PrimaryTitle = "Valid" }, new CatalogueItem() }), "transaction rejects invalid row");
    Check(db.All().Count == 1, "failed batch rolled back");
    var duplicate = w.Clone();
    Throws(() => db.SaveMany(new[] { duplicate }), "insert refuses same ID");
    Check(db.All().Count == 1, "duplicate transaction leaves existing data");
    Check(Paths.Resolve(temp, Paths.Store(temp, Path.Combine(temp, "作品", "file.txt"))) == Path.Combine(temp, "作品", "file.txt"), "relative path round trip");
    Throws(() => Paths.Resolve("", "file.txt"), "relative path requires a root");
    foreach (var ext in new[]
    {
        ".csv",
        ".xlsx"
    }

    )
    {
        var file = Path.Combine(temp, "Export" + ext);
        Exchange.Write(file, new[] { w });
        var imported = Exchange.Read(file).Single();
        Check(SameTitles(imported, w) && imported.PrimaryTitle == w.PrimaryTitle && imported.Notes == w.Notes && imported.Editions.Count == 2 && imported.Custom["Shelf"] == "A-1", "catalogue round trip " + ext);
    }

    var alias = Path.Combine(temp, "aliases.csv");
    File.WriteAllText(alias, "Release,Original title,Romanization,English title,Type,ID evidence\n2019-01-01,例,Rei,Example,Game,Source note", Encoding.UTF8);
    Throws(() => Exchange.Read(alias), "retired multilingual header aliases rejected");
    File.WriteAllText(alias, "Date,PrimaryTitle,Type,ID evidence\n2019-01-01,Example,Game,Source note", Encoding.UTF8);
    var a = Exchange.Read(alias).Single();
    Check(a.Date == "2019-01-01" && a.PrimaryTitle == "Example" && a.Custom["ID evidence"] == "Source note", "canonical columns and additional metadata");
    var bad = Path.Combine(temp, "invalid.csv");
    File.WriteAllText(bad, "Unrecognized\nvalue");
    Throws(() => Exchange.Read(bad), "invalid import header rejected");
    Throws(() => Exchange.Write(Path.Combine(temp, "Library.db"), new[] { w }), "invalid export extension cannot overwrite database");
    var backup = Path.Combine(temp, "backup.db");
    db.Backup(backup);
    db.Delete(w.Id);
    Check(db.All().Count == 0, "delete catalogue entry");
    db.Restore(backup);
    Check(db.All().Single().PrimaryTitle == "Changed", "restore backup");
    var invalid = Path.Combine(temp, "invalid.db");
    File.WriteAllText(invalid, "not a database");
    Throws(() => db.Restore(invalid), "invalid backup rejected");
    Check(db.All().Count == 1, "failed restore preserves database");
    var settings = Path.Combine(temp, "Settings.json");
    new Preferences
    {
        Root = temp,
        Dark = false,
        Gallery = false
    }.Save(settings);
    Check(Preferences.Load(settings).Root == temp && !Preferences.Load(settings).Dark && !Preferences.Load(settings).Gallery, "settings persistence");
    var pref = new Preferences
    {
        PublicationTypes = new()
        {
            "Custom comic"
        }
    };
    pref.StoredChoices("Creator").Add("Artist A");
    pref.TypeActions["Custom comic"] = "Manga reader";
    var restored = RoundTrip(pref, settings);
    Check(restored.Choices("Creator", new[] { w }).Contains("Artist A") && restored.Choices("Creator", new[] { w }).Contains(w.Creator), "stored and observed artists combined");
    Check(restored.Choices("Type", new[] { w }).Contains("Custom comic"), "editable publication types persist");
    Check(restored.MediaAction("CUSTOM COMIC") == "Manga reader", "custom media action persists and ignores case");
    Check(new Preferences().MediaAction("Game + CG") == "Windows default" && new Preferences().MediaAction("Video") == "Windows default" && new Preferences().MediaAction("Manga") == "Manga reader" && new Preferences().MediaAction("CG collection") == "Image gallery", "default media actions preserved");
    var ordered = new Preferences
    {
        PublicationTypes = new()
        {
            "Video",
            "Game",
            "Manga"
        }
    };
    ordered.StoredChoices("Creator").AddRange(["Zed", "Alpha"]);
    var observed = new[]
    {
        new CatalogueItem
        {
            PrimaryTitle = "One",
            Creator = "Beta",
            Type = "Custom"
        },
        new CatalogueItem
        {
            PrimaryTitle = "Two",
            Creator = "alpha",
            Type = "game"
        }
    };
    Check(ordered.Choices("Creator", observed).SequenceEqual(new[] { "Zed", "Alpha", "Beta" }), "explicit artist order and imported values");
    Check(ordered.Choices("Type", observed).SequenceEqual(new[] { "Video", "Game", "Manga", "Custom" }), "explicit publication order");
    var values = ordered.Choices("Creator", observed).ToList();
    Check(Preferences.MoveChoice(values, 2, -1) && values.SequenceEqual(new[] { "Zed", "Beta", "Alpha" }), "move observed artist up");
    Check(!Preferences.MoveChoice(values, 0, -1) && !Preferences.MoveChoice(values, 2, 1), "move boundary protection");
    Check(Preferences.MoveChoice(values, 0, 1) && values.SequenceEqual(new[] { "Beta", "Zed", "Alpha" }), "move artist down");
    ordered.CustomLists["Creator"].Entries = values;
    Check(RoundTrip(ordered, settings).Choices("Creator", observed).SequenceEqual(values), "custom artist order survives restart");
    var types = ordered.Choices("Type", observed).ToList();
    ordered.TypeActions["Video"] = "Windows default";
    Check(Preferences.MoveChoice(types, 0, 1) && types.SequenceEqual(new[] { "Game", "Video", "Manga", "Custom" }), "move publication type");
    ordered.PublicationTypes = types;
    var reordered = RoundTrip(ordered, settings);
    Check(reordered.Choices("Type", observed).SequenceEqual(types) && reordered.MediaAction("Video") == "Windows default", "publication order and opening action survive restart");
    Check(!Preferences.CanMove(0, -1, 1) && !Preferences.CanMove(1, 0, 1) && !Preferences.CanMove(1, 0, -1), "no move at empty or single item");
    Check(!Preferences.CanMove(3, 0, -1) && Preferences.CanMove(3, 0, 1) && Preferences.CanMove(3, 2, -1) && !Preferences.CanMove(3, 2, 1), "move enablement at boundaries");
    var credit = new CatalogueItem
    {
        PrimaryTitle = "Credit test",
        Creator = "Artist A",
        Circle = "Publisher B",
        Developer = "Developer C",
        Type = "Game"
    };
    db.Save(credit);
    Check(db.All().Single(x => x.Id == credit.Id).Developer == "Developer C", "developer persisted in existing SQLite schema");
    Check(credit.SearchText().Contains("Developer C"), "developer searchable");
    foreach (var ext in new[]
    {
        ".csv",
        ".xlsx"
    }

    )
    {
        var file = Path.Combine(temp, "Credits" + ext);
        Exchange.Write(file, new[] { credit });
        var imported = Exchange.Read(file).Single();
        Check(imported.Creator == credit.Creator && imported.Circle == credit.Circle && imported.Developer == credit.Developer, "independent credit round trip " + ext);
    }

    var creditCsv = Path.Combine(temp, "credits.csv");
    File.WriteAllText(creditCsv, "PrimaryTitle,Creator,Circle,Developer\nExample,A,P,D");
    var creditRow = Exchange.Read(creditCsv).Single();
    Check(creditRow.Creator == "A" && creditRow.Circle == "P" && creditRow.Developer == "D", "credit columns stay separate");
    var rolePref = new Preferences
    {
        SidebarCategories = new()
        {
            "Creator",
            "Developer"
        }
    };
    rolePref.StoredChoices("Circle").Add("Publisher B");
    rolePref.StoredChoices("Developer").Add("Developer C");
    rolePref.Profiles[Preferences.ProfileKey("Developer", "Developer C")] = new()
    {
        Custom = new()
        {
            {"Website","https://example.com"},
            {"Notes","Test"},
            {
                "Reference",
                "123"
            }
        }
    };
    var roleReload = RoundTrip(rolePref, settings);
    Check(roleReload.SidebarCategories.SequenceEqual(new[] { "Creator", "Developer" }), "sidebar visibility persists");
    Check(roleReload.Profiles[roleReload.ExistingProfileKey("Developer", "developer c")].Custom["Reference"] == "123", "role profile round trip");
    Check(!roleReload.Profiles.ContainsKey(Preferences.ProfileKey("Creator", "Developer C")), "profiles separate by role");
    Check(roleReload.Choices("Developer", new[] { credit }).SequenceEqual(new[] { "Developer C" }) && roleReload.Choices("Circle", new[] { credit }).SequenceEqual(new[] { "Publisher B" }), "role lists independent");
    Preferences.SetChoiceValue(credit, "Developer", "Renamed D");
    Check(credit.Developer == "Renamed D" && credit.Creator == "Artist A" && credit.Circle == "Publisher B", "rename developer leaves other roles untouched");
    var fieldPref = new Preferences();
    Check(fieldPref.EditorProfile("Game").VisibleFields.Contains("Engine") && fieldPref.EditorProfile("Game").ExtraFields.Contains("Platform"), "game defaults");
    Check(!fieldPref.EditorProfile("Manga").VisibleFields.Contains("Engine") && !fieldPref.EditorProfile("Manga").VisibleFields.Contains("Developer") && fieldPref.EditorProfile("Manga").ExtraFields.Contains("Page count"), "manga defaults");
    Check(fieldPref.EditorProfile("CG collection").ExtraFields.SequenceEqual(new[] { "Image count", "Resolution" }), "CG defaults");
    Check(fieldPref.EditorProfile("Video").ExtraFields.Contains("Duration") && !fieldPref.EditorProfile("Anime").VisibleFields.Contains("Engine"), "video defaults");
    Check(fieldPref.EditorProfile("Game + CG").ExtraFields.Contains("Platform") && fieldPref.EditorProfile("Game + CG").ExtraFields.Contains("Image count"), "hybrid defaults");
    Check(fieldPref.EditorProfile("Custom type").VisibleFields.Contains("Engine"), "unknown type preserves standard fields");
    Throws(() => fieldPref.SetEditorProfile("Game", new() { ExtraFields = ["Platform", " platform ", ""] }), "invalid custom field names rejected");
    fieldPref.SetEditorProfile("Game", new() { VisibleFields = new() { "Genre", "Engine", "Genre", "NotAField" }, ExtraFields = new() { "Platform", " Build " } });
    var chosen = fieldPref.EditorProfile("game");
    Check(chosen.VisibleFields.SequenceEqual(new[] { "Genre", "Engine" }) && chosen.ExtraFields.SequenceEqual(new[] { "Platform", "Build" }), "custom fields normalized and looked up without case sensitivity");
    chosen.VisibleFields.Clear();
    Check(fieldPref.EditorProfile("Game").VisibleFields.Count == 2, "profile lookup returns a copy");
    fieldPref = RoundTrip(fieldPref, settings);
    Check(fieldPref.EditorProfile("Game").ExtraFields.SequenceEqual(new[] { "Platform", "Build" }), "editor profiles persist");
    fieldPref.RenameEditorProfile("Game", "Interactive");
    Check(fieldPref.EditorProfile("Interactive").VisibleFields.SequenceEqual(new[] { "Genre", "Engine" }) && !fieldPref.TypeEditorProfiles.ContainsKey("Game"), "renaming retains field profile");
    fieldPref.RenameEditorProfile("Manga", "Comic book");
    Check(fieldPref.EditorProfile("Comic book").ExtraFields.Contains("Page count"), "renaming retains implicit defaults");
    fieldPref.RemoveEditorProfile("INTERACTIVE");
    Check(!fieldPref.TypeEditorProfiles.ContainsKey("Interactive"), "removing type profile is case insensitive");
    var oldSettingsPath = Path.Combine(temp, "OldSettings.json");
    File.WriteAllText(oldSettingsPath, "{}");
    Throws(() => Preferences.Load(oldSettingsPath), "unversioned settings rejected");
    Check(File.ReadAllText(oldSettingsPath) == "{}", "unsupported settings remain unchanged");
    var hiddenData = new CatalogueItem
    {
        PrimaryTitle = "Test",
        Type = "Manga",
        Engine = "Legacy",
        Developer = "Studio",
        Custom = new()
        {
            {
                "Platform",
                "Windows"
            }
        }
    };
    db.Save(hiddenData);
    Check(db.All().Single(x => x.Id == hiddenData.Id).Engine == "Legacy" && db.All().Single(x => x.Id == hiddenData.Id).Custom["Platform"] == "Windows", "fields hidden by defaults remain in database");
    var genrePrefs = new Preferences();
    var genreFixtures = new[]
    {
        new CatalogueItem
        {
            Type = "Game",
            Genres = new()
            {
                "RPG"
            }
        },
        new CatalogueItem
        {
            Type = "Manga",
            Genres = new()
            {
                "Comedy"
            }
        },
        new CatalogueItem
        {
            Type = "Game",
            Genres = new()
            {
                "Strategy"
            }
        }
    };
    genrePrefs.SetGenreChoices("Game", new[] { "Adventure", "RPG", "rpg", " " });
    Check(genrePrefs.GenreChoices("game", genreFixtures).SequenceEqual(new[] { "Adventure", "RPG", "Strategy" }), "per-type genres ordered and deduplicated");
    Check(genrePrefs.GenreChoices("Manga", genreFixtures).SequenceEqual(new[] { "Comedy" }), "genres isolated by item type");
    genrePrefs = RoundTrip(genrePrefs, settings);
    Check(genrePrefs.GenreChoices("Game", genreFixtures).First() == "Adventure", "genre preferences persist");
    genrePrefs.RenameGenreChoices("Game", "Interactive");
    Check(genrePrefs.GenreChoices("Interactive", Array.Empty<CatalogueItem>()).SequenceEqual(new[] { "Adventure", "RPG" }) && !genrePrefs.GenresByType.ContainsKey("Game"), "type rename preserves ordered genres");
    genrePrefs.RemoveGenreChoices("INTERACTIVE");
    Check(genrePrefs.GenresByType.Count == 0, "type removal clears genre list");
    // 0.1.7 data and history checks (fresh isolated databases).
    var journalPath = Path.Combine(temp, "journal.db");
    var journal = new Library(journalPath);
    var j1 = new CatalogueItem
    {
        PrimaryTitle = "First",
        RJ = "RJ123456",
        Favorite = true,
        Bookmark = true,
        Rating = 4,
        Tags = new()
        {
            "Tag A",
            "Tag B"
        },
        Previews = new()
        {
            "cover.png"
        }
    };
    var j2 = new CatalogueItem
    {
        PrimaryTitle = "Second",
        RE = "RE123456",
        RJ = "RJ123456",
        Rating = 5
    };
    journal.SaveMany(new[] { j1, j2 });
    Check(journal.All().Count == 2 && journal.All().Single(x => x.Id == j1.Id).Tags.Count == 2, "new work metadata persisted");
    Check(journal.History().Count == 1 && journal.History()[0].Changes.Count == 2, "import is a single history transaction");
    var edits = journal.All();
    foreach (var item in edits)
        item.Genres = new()
        {
            "Test"
        };
    journal.SaveMany(edits, false, "Bulk edit");
    Check(journal.All().All(x => x.Genres.FirstOrDefault() == "Test") && journal.Undo() && journal.All().All(x => x.Genres.Count == 0), "atomic bulk edit undo");
    Check(new Library(journalPath).Redo() && journal.All().All(x => x.Genres.FirstOrDefault() == "Test"), "redo after restart");
    journal.Delete(j1.Id);
    Check(journal.Trash().Single().Id == j1.Id && journal.All().Count == 1, "recycle bin stores work");
    Throws(() => journal.Save(j1), "cannot overwrite recycled record");
    Check(journal.Undo() && journal.All().Count == 2 && journal.Trash().Count == 0, "undo deletion");
    Check(journal.Redo() && journal.Trash().Count == 1, "redo deletion");
    journal.Recover(new[] { j1.Id });
    Check(journal.Trash().Count == 0 && journal.All().Count == 2, "restore recycle record");
    Check(journal.Undo() && journal.Trash().Count == 1, "undo restore");
    var edit2 = journal.All().Single();
    edit2.Notes = "Changed branch";
    journal.Save(edit2);
    Check(!journal.Redo() && journal.History().Any(x => x.State == "Abandoned"), "new edit invalidates redo without erasing history");
    var independent = new Library(Path.Combine(temp, "Independent.db"));
    Check(independent.All().Count == 0 && independent.History().Count == 0, "library isolation");
    Check(ReviewTools.Duplicates(new[] { j1, j2 }).Any(g => g.Reason == "ID: RJ123456" && g.Works.Count == 2), "duplicate ID detection");
    Check(ReviewTools.Duplicates(new[] { j1 }).Count == 0, "one work is not its own duplicate");
    Check(ReviewTools.BrokenPaths(new[] { j1 }, temp).Single().Field == "Preview", "assigned missing preview detected");
    File.WriteAllText(Path.Combine(temp, "cover.png"), "placeholder");
    Check(ReviewTools.BrokenPaths(new[] { j1 }, temp).Count == 0, "existing assigned path accepted");
    Check(new Preferences().Choices("Tag", new[] { j1, j2 }).SequenceEqual(new[] { "Tag A", "Tag B" }), "sidebar tag choices");
    var journalBackup = Path.Combine(temp, "journal-backup.db");
    journal.Backup(journalBackup);
    independent.Restore(journalBackup);
    Check(independent.All().Count == 1 && independent.Trash().Count == 1 && independent.History().Count == journal.History().Count, "backup includes trash and history");
    foreach (var ext in new[]
    {
        ".csv",
        ".xlsx"
    }

    )
    {
        var f = Path.Combine(temp, "New-fields" + ext);
        Exchange.Write(f, new[] { j1 });
        var round = Exchange.Read(f).Single();
        Check(round.Rating == 4 && round.Favorite && round.Bookmark && round.Tags.SequenceEqual(j1.Tags) && round.Previews.SequenceEqual(j1.Previews), "new metadata export/import " + ext);
    }

    var layout = new Preferences
    {
        GroupBy = "Year",
        WindowWidth = 1100,
        WindowHeight = 700,
        CollapsedCategories = new()
        {
            "Creator"
        }
    };
    layout.SetExternalApp("Manga", "example.exe");
    var layoutLoaded = RoundTrip(layout, settings);
    Check(layoutLoaded.GroupBy == "Year" && layoutLoaded.WindowWidth == 1100 && layoutLoaded.CollapsedCategories.Contains("Creator") && layoutLoaded.ExternalApp("manga") == "example.exe", "layout and external application persistence");
    // Unsupported schemas must be rejected without changing the source database.
    var oldDbPath = Path.Combine(temp, "Old.db");
    using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = oldDbPath, Pooling = false }.ToString()))
    {
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "CREATE TABLE works(id TEXT PRIMARY KEY NOT NULL,payload TEXT NOT NULL); PRAGMA user_version=1; INSERT INTO works VALUES($id,$p)";
        var oldId = Guid.NewGuid().ToString("N");
        cmd.Parameters.AddWithValue("$id", oldId);
        cmd.Parameters.AddWithValue("$p", System.Text.Json.JsonSerializer.Serialize(new { Id = oldId, PrimaryTitle = "Legacy work" }));
        cmd.ExecuteNonQuery();
    }

    var oldBytes = File.ReadAllBytes(oldDbPath);
    Throws(() => new Library(oldDbPath), "pre-0.5 catalogue rejected");
    Check(oldBytes.SequenceEqual(File.ReadAllBytes(oldDbPath)), "rejected catalogue preserved byte for byte");
    // 0.1.9: Windows refuses exclusive access/deletion if SQLite retains a file handle.
    using (var exclusive = File.Open(oldDbPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        Check(exclusive.Length > 0, "rejection releases database file handle");
    }

    var renamedOldDb = Path.Combine(temp, "Old-moved.db");
    File.Move(oldDbPath, renamedOldDb);
    Check(oldBytes.SequenceEqual(File.ReadAllBytes(renamedOldDb)), "legacy database can be moved after rejection");
    File.Delete(renamedOldDb);
    Check(!File.Exists(renamedOldDb), "legacy database can be deleted after rejection");
    var schema3Path = Path.Combine(temp, "Schema3.db");
    using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = schema3Path, Pooling = false }.ToString()))
    {
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "CREATE TABLE items(id TEXT PRIMARY KEY NOT NULL,primary_title TEXT,original TEXT,romaji TEXT,english TEXT); PRAGMA user_version=3";
        cmd.ExecuteNonQuery();
    }

    var schema3Bytes = File.ReadAllBytes(schema3Path);
    Throws(() => new Library(schema3Path), "0.5.0 and 0.5.1 database schema rejected");
    Check(schema3Bytes.SequenceEqual(File.ReadAllBytes(schema3Path)), "schema 3 database unchanged after rejection");
    // Successive restores retain every pre-restore snapshot.
    var safety = new Library(Path.Combine(temp, "Safety.db"));
    var safetyWork = new CatalogueItem
    {
        PrimaryTitle = "First snapshot"
    };
    safety.Save(safetyWork);
    var safetyBackup = Path.Combine(temp, "Safety-copy.db");
    safety.Backup(safetyBackup);
    safetyWork.PrimaryTitle = "Second snapshot";
    safety.Save(safetyWork);
    safety.Restore(safetyBackup);
    safetyWork.PrimaryTitle = "Third snapshot";
    safety.Save(safetyWork);
    safety.Restore(safetyBackup);
    var snapshots = Directory.GetFiles(temp, "Safety.db.pre-restore-*.bak");
    Check(snapshots.Length == 2, "successive restores retain distinct safety copies");
    Check(snapshots.Select(x => new Library(x).All().Single().PrimaryTitle).ToHashSet().SetEquals(new[] { "Second snapshot", "Third snapshot" }), "safety snapshots contain correct prior versions");
    var countBefore = safety.History().Count;
    safety.Save(safety.All().Single());
    Check(safety.History().Count == countBefore, "unchanged save does not add history");
    var refinedLayout = new Preferences
    {
        SidebarWidth = 245,
        DetailsWidth = 330,
        TableSortProperty = "Title",
        TableSortDescending = true
    };
    refinedLayout.Save(settings);
    var refinedReload = Preferences.Load(settings);
    Check(refinedReload.SidebarWidth == 245 && refinedReload.DetailsWidth == 330 && refinedReload.TableSortProperty == "Title" && refinedReload.TableSortDescending, "panel sizes and header sort persist");
    refinedLayout.PopupWindows["reader"] = new PopupPlacement
    {
        Left = -220,
        Top = 80,
        Width = 1100,
        Height = 820,
        Maximized = true
    };
    refinedLayout.PopupWindows["preview"] = new PopupPlacement
    {
        Left = 100,
        Top = 140,
        Width = 480,
        Height = 360
    };
    refinedLayout.Save(settings);
    var popupLayoutReload = Preferences.Load(settings);
    Check(popupLayoutReload.PopupWindows["reader"].Left == -220 && popupLayoutReload.PopupWindows["reader"].Top == 80 && popupLayoutReload.PopupWindows["reader"].Width == 1100 && popupLayoutReload.PopupWindows["reader"].Height == 820 && popupLayoutReload.PopupWindows["reader"].Maximized, "reader popup bounds and maximized state persist");
    Check(popupLayoutReload.PopupWindows["preview"].Width == 480 && !popupLayoutReload.PopupWindows["preview"].Maximized, "popup geometry is independent by kind");
    // List entry details and artwork persist together.
    var creditImageSettingsPath = Path.Combine(temp, "Credit-images.json");
    var creditInitial = new Preferences();
    creditInitial.Profiles[Preferences.ProfileKey("Creator", "Artist")] = new PartyProfile
    {
        Custom = new(){["Notes"]="Profile notes"}
    };
    var creditImagePrefs = RoundTrip(creditInitial, creditImageSettingsPath);
    var artistImageKey = Preferences.ProfileKey("Creator", "Artist");
    Check(creditImagePrefs.Profiles[artistImageKey].Custom["Notes"] == "Profile notes" && creditImagePrefs.Profiles[artistImageKey].Portrait == "", "new credit profile loads with empty artwork");
    creditImagePrefs.Profiles[artistImageKey].Portrait = "artist.webp";
    var developerImageKey = Preferences.ProfileKey("Developer", "Studio");
    var publisherImageKey = Preferences.ProfileKey("Circle", "Publisher");
    creditImagePrefs.Profiles[developerImageKey] = new PartyProfile
    {
        SmallLogo = "small.webp",
        FullLogo = "full.png"
    };
    creditImagePrefs.Profiles[publisherImageKey] = new PartyProfile
    {
        SmallLogo = "publisher.ico",
        FullLogo = "publisher.avif"
    };
    var loadedCreditImages = RoundTrip(creditImagePrefs, creditImageSettingsPath);
    Check(loadedCreditImages.Profiles[artistImageKey].Portrait == "artist.webp" && loadedCreditImages.Profiles[artistImageKey].Custom["Notes"] == "Profile notes", "portrait and profile data persisted");
    Check(loadedCreditImages.Profiles[developerImageKey].SmallLogo == "small.webp" && loadedCreditImages.Profiles[developerImageKey].FullLogo == "full.png", "developer logos persisted");
    Check(loadedCreditImages.Profiles[publisherImageKey].SmallLogo == "publisher.ico" && loadedCreditImages.Profiles[publisherImageKey].FullLogo == "publisher.avif", "publisher logos persisted");
    // Managed artwork regression, with disposable synthetic data only.
    {
        var artRoot = Path.Combine(temp, "Managed");
        var artOriginal = Path.Combine(temp, "sample.webp");
        File.WriteAllBytes(artOriginal, Convert.FromBase64String("UklGRh4AAABXRUJQVlA4TBEAAAAvD8AFAAdQ1SKWuf+BiOh/AAA="));
        Paths.ManagedDataRoot = artRoot;
        var artReference = ArtworkStore.Copy(artRoot, "", artOriginal);
        Check(ArtworkStore.IsManaged(artReference) && File.Exists(Paths.Resolve("", artReference)), "managed artwork stored independently of collection root");
        Check(ArtworkStore.Copy(artRoot, "", artOriginal) == artReference && Directory.GetFiles(Path.Combine(artRoot, "Artwork")).Length == 1, "identical artwork deduplicates");
        var artDb = new Library(Path.Combine(temp, "ArtworkHistory.db"));
        var artWork = new CatalogueItem
        {
            PrimaryTitle = "Artwork fixture",
            Cover = artReference,
            Previews = new()
            {
                artReference
            }
        };
        artDb.Save(artWork);
        artWork.Rating = 3;
        artDb.Save(artWork);
        artDb.Undo();
        Check(artDb.All().Single().Cover == artReference && artDb.All().Single().Previews.Single() == artReference, "managed cover and preview stored");
        Check(artDb.Redo() && artDb.All().Single().Rating == 3, "redo preserves managed artwork");
        artDb.Delete(artWork.Id);
        Check(artDb.Trash().Single().Cover == artReference && artDb.Undo(), "trash and undo retain managed artwork");
        File.Delete(artOriginal);
        Check(File.Exists(Paths.Resolve("", artReference)), "managed image survives original removal");
        Throws(() => Paths.Resolve("", ArtworkStore.Prefix + "../sample.webp"), "invalid artwork reference rejected");
        Paths.ManagedDataRoot = "";
    }

    // 0.3.0: combined catalogue settings and record transactions; isolated fixtures.
    {
        var initialConfig = new Preferences
        {
                Dark = true
        };
        initialConfig.StoredChoices("Creator").Add("Old");
        initialConfig.Profiles[Preferences.ProfileKey("Creator", "Old")] = new PartyProfile
        {
            Custom = new(){["Notes"]="Keep profile"}
        };
        var configDb = new Library(Path.Combine(temp, "ConfigTransaction.db"), initialConfig);
        var configWork = new CatalogueItem
        {
            PrimaryTitle = "Config fixture",
            Creator = "Old"
        };
        configDb.Save(configWork);
        var changedConfig = CatalogueSettings.Clone(initialConfig);
        changedConfig.StoredChoices("Creator")[0] = "New";
        changedConfig.Profiles[Preferences.ProfileKey("Creator", "New")] = changedConfig.Profiles[Preferences.ProfileKey("Creator", "Old")];
        changedConfig.Profiles.Remove(Preferences.ProfileKey("Creator", "Old"));
        configWork.Creator = "New";
        configDb.SaveMany(new[] { configWork }, false, "Rename artist", changedConfig);
        Check(configDb.All().Single().Creator == "New" && configDb.ReadCatalogueSettings() == CatalogueSettings.Capture(changedConfig), "record and catalogue config committed together");
        Check(configDb.Undo() && configDb.All().Single().Creator == "Old" && configDb.ReadCatalogueSettings() == CatalogueSettings.Capture(initialConfig), "undo restores catalogue configuration and item");
        Check(configDb.Redo() && configDb.All().Single().Creator == "New" && configDb.ReadCatalogueSettings() == CatalogueSettings.Capture(changedConfig), "redo restores catalogue configuration and item");
        var replayLayout = new Preferences
        {
            Dark = false
        };
        CatalogueSettings.Apply(replayLayout, configDb.ReadCatalogueSettings()!);
        Check(!replayLayout.Dark && replayLayout.StoredChoices("Creator").Single() == "New", "catalogue replay does not alter appearance");
        var invalidConfig = CatalogueSettings.Clone(changedConfig);
        invalidConfig.Profiles = null !;
        configWork.Creator = "Broken";
        Throws(() => configDb.SaveMany(new[] { configWork }, false, "Invalid config", invalidConfig), "invalid config rolls back record change");
        Check(configDb.All().Single().Creator == "New", "record transaction rolled back");
        var configBackup = Path.Combine(temp, "ConfigBackup.db");
        configDb.Backup(configBackup);
        var reopenedConfigDb = new Library(configBackup);
        Check(reopenedConfigDb.Undo() && reopenedConfigDb.ReadCatalogueSettings() == CatalogueSettings.Capture(initialConfig), "backup retains transactional catalogue history");
        var historyPage = configDb.History(1);
        Check(historyPage.Count == 1 && historyPage[0].CatalogueBefore != null && configDb.History(1, historyPage[0].Id).Single().Id < historyPage[0].Id, "history paging and catalogue details");
        Check(configDb.History(10, 0, configWork.Id).Count == 2, "item history filter");
        var backupRoot = Path.Combine(temp, "FullBackupRoot");
        Directory.CreateDirectory(Path.Combine(backupRoot, "Profiles", "Default"));
        configDb.Backup(Path.Combine(backupRoot, "Profiles", "Default", "Library.db"));
        initialConfig.Save(Path.Combine(backupRoot, "Profiles", "Default", "Settings.json"));
        File.WriteAllText(Path.Combine(backupRoot, "custom.css"), "/* fixture */");
        var fullBackup = Path.Combine(temp, "CompleteBackup.zip");
        BackupService.Create(backupRoot, fullBackup);
        BackupService.Verify(fullBackup);
        using (var archive = System.IO.Compression.ZipFile.OpenRead(fullBackup))
            Check(archive.GetEntry("Profiles/Default/Library.db") != null && archive.GetEntry("Profiles/Default/Settings.json") != null && archive.GetEntry("custom.css") != null, "full backup archive contains database and preferences");
        Throws(() => BackupService.Create(backupRoot, Path.Combine(backupRoot, "recursive.zip")), "backup destination cannot be inside SCM");
        var extractedBackup = Path.Combine(temp, "RestoredCopy");
        BackupService.Extract(fullBackup, extractedBackup);
        Check(new Library(Path.Combine(extractedBackup, "Profiles", "Default", "Library.db")).All().Single().Creator == "New" && File.Exists(Path.Combine(extractedBackup, "custom.css")), "verified full restore into a separate directory");
        Throws(() => BackupService.Extract(fullBackup, extractedBackup), "full restore refuses existing destination");
        var settingsRecoveryPath = Path.Combine(temp, "RecoverySettings.json");
        changedConfig.Dark = false;
        initialConfig.Save(settingsRecoveryPath);
        changedConfig.Save(settingsRecoveryPath);
        File.WriteAllText(settingsRecoveryPath, "{ broken");
        Check(Preferences.Load(settingsRecoveryPath).Dark && Directory.GetFiles(temp, "RecoverySettings.json.corrupt-*").Length == 1, "corrupt settings recovered without losing original");
        Check(MetadataValidation.Date("29/02/2024") == "2024-02-29" && MetadataValidation.Date("2024-02") == "2024-02", "date validation normalizes supported values");
        Throws(() => MetadataValidation.Date("Legacy value"), "unknown dates rejected");
        Throws(() => MetadataValidation.Date("29/02/2023"), "invalid leap date rejected");
        Check(MetadataValidation.Date("02/2024") == "2024-02" && MetadataValidation.Year("31/12/2025") == "2025" && MetadataValidation.DateSortKey("Legacy") == "", "partial dates and legacy chronological keys");
        Check(MetadataValidation.SameChoice(" Artist ", "artist"), "trimmed case-insensitive choice matching");
        var csvProtected = Path.Combine(temp, "ProtectedCsv.csv");
        var formulaWork = new CatalogueItem
        {
            PrimaryTitle = "=1+1",
            Notes = "'literal",
            Creator = "@example"
        };
        Exchange.Write(csvProtected, new[] { formulaWork });
        var protectedText = File.ReadAllText(csvProtected);
        Check(protectedText.Contains("\"'=1+1\"") && protectedText.Contains("\"'@example\""), "CSV formula-leading strings escaped");
        var protectedRound = Exchange.Read(csvProtected).Single();
        Check(protectedRound.PrimaryTitle == formulaWork.PrimaryTitle && protectedRound.Creator == formulaWork.Creator && protectedRound.Notes == formulaWork.Notes, "CSV escape reverses on SCM import");
        var revisionDb = new Library(Path.Combine(temp, "Revision.db"));
        var revisionWork = new CatalogueItem
        {
            PrimaryTitle = "Revision fixture"
        };
        long initialRev = revisionDb.Revision;
        revisionDb.Save(revisionWork);
        Check(revisionDb.TryChangedIds(initialRev, out var revisionIds) && revisionIds.SequenceEqual(new[] { revisionWork.Id }) && revisionDb.ReadActive(revisionIds).Single().Id == revisionWork.Id, "revision delta gives committed new row");
        long savedRev = revisionDb.Revision;
        revisionDb.Delete(revisionWork.Id);
        Check(revisionDb.TryChangedIds(savedRev, out revisionIds) && revisionDb.ReadActive(revisionIds).Count == 0, "revision delta reflects deletion");
        revisionDb.Undo();
        Check(revisionDb.TryChangedIds(savedRev, out revisionIds) && revisionDb.ReadActive(revisionIds).Single().Id == revisionWork.Id, "revision delta includes undo across multiple revisions");
        var revisionBackup = Path.Combine(temp, "RevisionBackup.db");
        revisionDb.Backup(revisionBackup);
        Library.ValidateBackupFile(revisionBackup);
        revisionWork.PrimaryTitle = "Live version";
        revisionDb.Save(revisionWork);
        long beforeFailedRestore = revisionDb.Revision;
        Throws(() => revisionDb.Restore(revisionBackup, stage => throw new IOException("Staged operation failed")), "restore preparation failure leaves live database untouched");
        Check(revisionDb.All().Single().PrimaryTitle == "Live version" && revisionDb.Revision == beforeFailedRestore, "staged restore rollback leaves version and contents");
        revisionDb.Restore(revisionBackup, stage =>
        {
            var stagedWork = stage.All().Single();
            stagedWork.PrimaryTitle = "Prepared version";
            stage.Save(stagedWork);
        });
        Check(revisionDb.All().Single().PrimaryTitle == "Prepared version" && !revisionDb.TryChangedIds(beforeFailedRestore, out _), "successful staged restore invalidates cache");
        var mediaDir = Path.Combine(temp, "MediaSelection");
        Directory.CreateDirectory(mediaDir);
        var firstExe = Path.Combine(mediaDir, "first.exe");
        var secondExe = Path.Combine(mediaDir, "second.exe");
        File.WriteAllBytes(firstExe, new byte[] { 0 });
        File.WriteAllBytes(secondExe, new byte[] { 0 });
        Check(MediaSelection.FolderToOpen("", new Edition { Path = secondExe }) == mediaDir, "folder button resolves containing directory");
        Check(MediaSelection.FolderToOpen("", new Edition { Path = secondExe, Folder = temp }) == temp, "explicit folder takes priority");
        Throws(() => MediaSelection.FolderToOpen("", new Edition { Folder = Path.Combine(mediaDir, "missing") }), "missing folder cannot open its parent");
        Throws(() => MediaSelection.Preferred("", new Edition { Folder = mediaDir }), "ambiguous executable selection blocked");
        Check(MediaSelection.Preferred("", new Edition { Path = secondExe, Folder = mediaDir }).Path == secondExe, "explicit executable selection wins");
        File.Delete(firstExe);
        File.Delete(secondExe);
        var videoPath = Path.Combine(mediaDir, "video.mp4");
        File.WriteAllBytes(videoPath, new byte[] { 0 });
        Check(MediaSelection.Preferred("", new Edition { Folder = mediaDir }).Kind == MediaKind.Video, "single assigned-folder video selected");
        // Current-version missing tables must not be silently recreated on startup or restore.
        var brokenV2 = Path.Combine(temp, "IncompleteV2.db");
        using (var con = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = brokenV2, Pooling = false }.ToString()))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "CREATE TABLE works(id TEXT PRIMARY KEY NOT NULL,payload TEXT NOT NULL); PRAGMA user_version=4";
            cmd.ExecuteNonQuery();
        }

        Throws(() => new Library(brokenV2), "incomplete current schema rejected at startup");
        Throws(() => Library.ValidateBackupFile(brokenV2), "incomplete current backup rejected before restore");
        var oldTitleBefore = revisionDb.All().Single().PrimaryTitle;
        Throws(() => revisionDb.Restore(brokenV2), "incomplete restore cannot replace live database");
        Check(revisionDb.All().Single().PrimaryTitle == oldTitleBefore, "schema failure leaves live catalogue unchanged");
        var duplicateManifestPath = Path.Combine(temp, "DuplicateManifest.zip");
        using (var archive = System.IO.Compression.ZipFile.Open(duplicateManifestPath, System.IO.Compression.ZipArchiveMode.Create))
        {
            byte[] content =
            {
                1,
                2,
                3
            };
            string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content)).ToLowerInvariant();
            foreach (var name in new[]
            {
                "Library.db",
                "custom.css"
            }

            )
            {
                using var output = archive.CreateEntry(name).Open();
                output.Write(content);
            }

            using var manifestWriter = new StreamWriter(archive.CreateEntry("SCM-backup-manifest.json").Open());
            manifestWriter.Write("{\"version\":1,\"files\":{\"Library.db\":\"" + hash + "\",\"Library.db\":\"" + hash + "\"}}");
        }

        Throws(() => BackupService.Verify(duplicateManifestPath), "duplicate manifest names cannot hide an extra archive entry");
        // Header preflight catches highly compressed oversized browser images.
        var pngHeader = new byte[24];
        new byte[]
        {
            137,
            80,
            78,
            71,
            13,
            10,
            26,
            10
        }.CopyTo(pngHeader, 0);
        pngHeader[11] = 13;
        "IHDR"u8.CopyTo(pngHeader.AsSpan(12));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(pngHeader.AsSpan(16, 4), 9000);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(pngHeader.AsSpan(20, 4), 9000);
        Throws(() => ImageBounds.Validate(pngHeader, ".png"), "oversized PNG header rejected before decode");
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(pngHeader.AsSpan(16, 4), 200);
        ImageBounds.Validate(pngHeader, ".png");
        Check(true, "reasonable PNG dimensions pass preflight");
        var reviewRoot = Path.Combine(temp, "StorageReview");
        var reviewDb = new Library(Path.Combine(reviewRoot, "Profiles", "Default", "Library.db"));
        var artDir = Path.Combine(reviewRoot, "Artwork");
        Directory.CreateDirectory(artDir);
        var usedName = new string ('a', 64) + ".png";
        var unusedName = new string ('b', 64) + ".png";
        File.WriteAllBytes(Path.Combine(artDir, usedName), pngHeader);
        File.WriteAllBytes(Path.Combine(artDir, unusedName), pngHeader);
        var reviewItem = new CatalogueItem
        {
            PrimaryTitle = "First",
            Cover = ArtworkStore.Prefix + usedName
        };
        reviewDb.Save(reviewItem);
        reviewItem.PrimaryTitle = "Second";
        reviewItem.Cover = "";
        reviewDb.Save(reviewItem);
        reviewItem.PrimaryTitle = "Third";
        reviewDb.Save(reviewItem);
        Check(reviewDb.Undo() && reviewDb.HistoryStats().Undone == 1, "history trim fixture has redo");
        var trimResult = reviewDb.TrimHistory(1, false);
        Check(trimResult.Removed == 1 && File.Exists(trimResult.BackupPath) && reviewDb.HistoryStats().Applied == 1 && reviewDb.HistoryStats().Undone == 1, "trim retains suffix and redo, creates valid safety copy");
        Check(reviewDb.Redo() && reviewDb.All().Single().PrimaryTitle == "Third" && reviewDb.Undo() && reviewDb.Undo() && !reviewDb.Undo(), "undo and redo remain consistent after trimming");
        var artStats = StorageReview.Scan(reviewRoot);
        Check(artStats.Files == 2 && artStats.UnreferencedFiles == 1 && artStats.Databases == 2 && File.Exists(Path.Combine(artDir, unusedName)), "artwork inventory protects history and safety backup references without deleting files");
        var badImagePath = Path.Combine(temp, "NotAnImage.webp");
        File.WriteAllText(badImagePath, "not an image");
        Throws(() => ArtworkStore.Copy(Path.Combine(temp, "RejectedArtwork"), "", badImagePath), "invalid artwork signature rejected");
    }

    StabilizationTests.Run(temp, Check, Throws);
    ArchiveAndLayoutTests.Run(temp, Check, Throws);
    SettingsTests.Run(temp, Check, Throws);
    TypedWorkflowTests.Run(temp, Check, Throws);
    LibraryTemplateTests.Run(temp, Check, Throws);
    WindowSizingTests.Run(temp, Check);
    BackupAndHistoryTests.Run(temp, Check, Throws);
    ExchangeAndRelationsTests.Run(temp, Check, Throws);
    RecoveryIntegrityTests.Run(temp, Check, Throws);
    DataLocationTests.Run(temp, Check, Throws);
    ProfileNameTests.Run(temp, Check, Throws);
    CurrentFormatTests.Run(temp, Check, Throws);
    AlternativeTitleTests.Run(temp, Check, Throws);
}
catch (Exception ex)
{
    testFailure = ex;
    throw;
}
finally
{
    // Defensive cleanup for test-only connections. Do not mask an earlier assertion failure.
    try
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(temp, true);
    }
    catch (Exception cleanup)when (testFailure != null)
    {
        Console.Error.WriteLine($"Temporary test directory cleanup also failed: {temp}\n{cleanup}");
    }
}

Console.WriteLine($"{tests} core checks passed; temporary database cleanup succeeded.");
