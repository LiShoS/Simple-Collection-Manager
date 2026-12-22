using Scm.Core;
using System.Text.Json;

static class ArchiveAndLayoutTests
{
    // Tiny generated archives contain three known byte strings and no user content.
    const string Rar = "UmFyIRoHAM+QcwAADQAAAAAAAAA5G3QAgCkABgAAAAYAAAAC4taIDQAAQVUUMAkAIAAAAGZpcnN0LnR4dGlnbm9yZavpdACAJwAHAAAABwAAAAIVaixCAABBVRQwBwAgAAAAMDAxLnBuZ3BheWxvYWRACnQAgCcACAAAAAgAAAACjHZKdwAAQVUUMAcAIAAAADAwMi5wbmdwYXlsb2FkMsQ9ewBABwA=";
    const string Seven = "N3q8ryccAAS/BtWpmgAAAAAAAAAWAAAAAAAAAPuIbAIBABRpZ25vcmVwYXlsb2FkcGF5bG9hZDIA4ACgAHldAACBMweuD8+SbmAP1GpefeXX3jQ80nbLYhenguHlHc+XNw5TZNqXKbK5rQcadkZf+1/DRcCDT7LVD7v570PY9Nk8sDsS8LZuUOwuk4agv0HC3YSkfjKjj2gGvTZ8OjdWF9wcIYTnYl+CG1SA7LA2o6oMKv0JHCwAAAAAFwYZAQmAgQAHCwEAASEhARgMgKEAAA==";
    public static void Run(string temp, Action<bool, string> check, Action<Action, string> throws)
    {
        var root = Path.Combine(temp, "SCM040");
        var db = new Library(Path.Combine(root, "Profiles", "Default", "Library.db"));
        var work = new CatalogueItem
        {
            PrimaryTitle = "Fixture",
            Type = "Game",
            Genres = new()
            {
                "RPG",
                "Puzzle",
                " puzzle ",
                "rpg"
            }
        };
        work.Validate();
        check(work.Genres.SequenceEqual(new[] { "RPG", "Puzzle" }), "multiple genres normalized");
        db.Save(work);
        var read = db.All().Single();
        check(read.SearchText().Contains("Puzzle"), "additional genres in search");
        var p = new Preferences();
        check(p.GenreChoices("Game", new[] { read }).Contains("Puzzle") && !p.GenreChoices("Manga", new[] { read }).Contains("Puzzle"), "additional genres scoped by type");
        foreach (var ext in new[]
        {
            ".csv",
            ".xlsx"
        }

        )
        {
            var file = Path.Combine(root, "cycle" + ext);
            Exchange.Write(file, new[] { read });
            check(Exchange.Read(file).Single().Genres.SequenceEqual(work.Genres), "multiple genre round trip " + ext);
        }

        var csv = Path.Combine(root, "old.csv");
        Exchange.Write(csv, new[] { work });
        File.WriteAllText(csv, File.ReadAllText(csv).Replace("SCM_CSV_Escape_v4", "SCM_CSV_Escape_v1"));
        throws(() => Exchange.Read(csv), "old SCM CSV format rejected");
        File.WriteAllText(csv, "PrimaryTitle,Genres\nExample,\"[\"\"RPG\"\",\"\"Puzzle\"\",\"\"Adventure\"\"]\"");
        check(Exchange.Read(csv).Single().Genres.SequenceEqual(new[] { "RPG", "Puzzle", "Adventure" }), "external ordered genres imported");
        var editor = new TypeEditorProfile
        {
            Icon = "fixture.png"
        };
        foreach (var(kind, value, bad)in new[]
        {
            ("Number", "-22.71", "NaN"),
            ("Date", "29/02/2024", "29/02/2025"),
            ("Link", "https://example.org", "file:///test"),
            ("List", "One", "None"),
            ("Checkbox", "true", "no")
        }

        )
        {
            var rule = new FieldRule(kind, kind, new() { "One", "Two" });
            editor.ExtraFields.Add(kind);
            editor.Rules.Add(rule);
            work.Custom[kind] = value;
            rule.ValidateValues(work.Custom, p);
            work.Custom[kind] = bad;
            throws(() => rule.ValidateValues(work.Custom, p), "invalid " + kind + " rejected");
            throws(() => rule.ValidateValues(work.Custom, p), "unchanged invalid " + kind + " rejected");
            work.Custom[kind] = value;
        }

        p.SetEditorProfile("Game", editor);
        check(p.FitCoverHeight, "new profiles fit gallery cards to cover height");
        check(p.ItemTypeLabel == "Items", "default category is Items");
        var oldPath = Path.Combine(root, "previous-settings.json");
        var previous = JsonSerializer.SerializeToNode<LayoutSettings>(p)!.AsObject();
        previous["SettingsVersion"] = Preferences.CurrentSettingsVersion-1;
        File.WriteAllText(oldPath, previous.ToJsonString());
        throws(() => Preferences.Load(oldPath), "incompatible settings rejected without migration");
        previous["SettingsVersion"] = Preferences.CurrentSettingsVersion;
        var upgraded = new Preferences();
        previous["ItemTypeLabel"] = "Media";
        File.WriteAllText(oldPath, previous.ToJsonString());
        check(Preferences.Load(oldPath).ItemTypeLabel == "Media", "customized category label preserved");
        upgraded.FitCoverHeight = false;
        upgraded.Save(oldPath);
        check(!Preferences.Load(oldPath).FitCoverHeight, "explicit uniform layout survives restart");
        p.LayoutPresets["Desk"] = JsonSerializer.SerializeToElement(new { CardWidth = 241, Gallery = true, FitCoverHeight = true });
        p.CardFields = new()
        {
            "Creator",
            "Title"
        };
        db.SaveMany([], false, "Configure editor", p);
        p.Save(Path.Combine(root, "Profiles", "Default", "Settings.json"));
        ProfileStore.Manage(root, "Default", "Default", "duplicate", "Clone");
        var copyPath = Path.Combine(root, "Profiles", "Clone");
        var clone = new Library(Path.Combine(copyPath, "Library.db"));
        var prefs = Preferences.Load(Path.Combine(copyPath, "Settings.json"));
        CatalogueSettings.Apply(prefs, clone.ReadCatalogueSettings()!);
        check(prefs.EditorProfile("Game").Rules.Count == 5 && prefs.EditorProfile("Game").Icon == "fixture.png", "typed fields and type icon survive duplication");
        check(prefs.LayoutPresets["Desk"].GetProperty("CardWidth").GetInt32() == 241 && prefs.CardFields.SequenceEqual(p.CardFields), "preset and gallery fields persisted");
        check(prefs.FitCoverHeight && prefs.LayoutPresets["Desk"].GetProperty("FitCoverHeight").GetBoolean(), "masonry preference and preset survive duplication");
        var item = clone.All().Single();
        item.Genres = new()
        {
            "Other"
        };
        clone.Save(item);
        check(db.All().Single().Genres.FirstOrDefault() == "RPG", "duplicate database isolated");
        check(ProfileStore.Manage(root, "Clone", "Clone", "rename", "Test")?.Name == "Test", "active library can be renamed");
        check(ProfileStore.Manage(root, "Test", "Test", "rename", "Clone")?.Database.All().Count == 1, "active rename keeps contents");
        ProfileStore.Open(root, "Default");
        throws(() => ProfileStore.Manage(root, "Default", "Default", "duplicate", "clone"), "profile collision rejected");
        throws(() => ProfileStore.Manage(root, "Default", "Clone", "rename", "../Test"), "profile traversal rejected");
        ProfileStore.Manage(root, "Default", "Clone", "rename", "Revised");
        ProfileStore.Manage(root, "Default", "Revised", "delete", "");
        check(ProfileStore.Names(root).SequenceEqual(["Default"]) && Directory.EnumerateFiles(Path.Combine(root, "RemovedProfiles"), "Library.db", SearchOption.AllDirectories).Count() == 1, "renamed library deletion recoverable");
        foreach (var ext in new[]
        {
            ".rar",
            ".CBR",
            ".7z",
            ".cb7"
        }

        )
        {
            string path = Path.Combine(root, "pages" + ext);
            File.WriteAllBytes(path, Convert.FromBase64String(ext is ".rar" or ".CBR" ? Rar : Seven));
            var pages = ComicArchive.Pages(path, new HashSet<string> { ".png" }, 16);
            check(pages.Count == 2 && MediaSelection.Kind(path) == MediaKind.Viewer, "archive page filter " + ext);
            var(name, index) = pages.Single(x => x.Name == "002.png");
            check(ComicArchive.Read(path, name, index, 16, default).SequenceEqual("payload2"u8.ToArray()), "archive page read " + ext);
            throws(() => ComicArchive.Read(path, name, index, 3, default), "archive size limit " + ext);
            throws(() => ComicArchive.Read(path, name, index, 16, new CancellationToken(true)), "cancelled page " + ext);
        }
    }
}
