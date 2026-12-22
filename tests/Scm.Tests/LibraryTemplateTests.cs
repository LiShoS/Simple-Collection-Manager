using Scm.Core;

internal static class LibraryTemplateTests
{
    internal static void Run(string temp, Action<bool, string> check, Action<Action, string> throws)
    {
        var root = Directory.CreateDirectory(Path.Combine(temp, "Templates")).FullName;
        check(ProfileStore.StartupName(root) == null && ProfileStore.Names(root).Length == 0,
            "first run waits for a library and creates no Default");
        var general = CollectionTemplate.Find("General");
        var games = CollectionTemplate.Find("Games");
        foreach (var template in CollectionTemplate.All)
        {
            var p = template.Create();
            if (template.Name == "Empty")
            {
                check(p.PublicationTypes.Count == 0 && p.TypeEditorProfiles.Count == 0,"empty library starts without types or optional fields");
                var first = new CatalogueEdits(p,[],()=>[]).Choice("Type","add","","Custom")!.Settings.EditorProfile("Custom");
                check(first.VisibleFields.Count == 0 && first.ExtraFields.Count == 0,"first type starts blank");
                continue;
            }
            check(p.ItemSingular == template.Singular && p.ItemTypeLabel == template.Plural &&
                p.PublicationTypes.Count > 1 && p.PublicationTypes.Distinct(StringComparer.OrdinalIgnoreCase).Count() == p.PublicationTypes.Count,
                template.Name + " has independent terms and distinct types");
            p.PublicationTypes.Clear();
            check(template.Create().PublicationTypes.Count > 1, template.Name + " starter types are independent");
        }
        check(general.Create().PublicationTypes.SequenceEqual(new Preferences().PublicationTypes), "General retains SCM types");
        check(games.Create().PublicationTypes.Contains("RPG") && games.Create().PublicationTypes.Contains("Action") &&
            !games.Create().PublicationTypes.Contains("Game") && games.Create().EditorProfile("RPG").ExtraFields.Contains("Platform"),
            "Games separates nouns, types and fields");
        check(CollectionTemplate.Find("Music").Create().EditorProfile("Studio").Rules.Any(x => x.Name == "Track count"),
            "album-specific fields");
        var manga = CollectionTemplate.Find("Manga").Create();
        check(manga.MediaAction("Volume") == "Manga reader" && manga.MediaAction("New type") == "Manga reader" &&
            manga.EditorProfile("New type").ExtraFields.Contains("Page count"), "added manga types inherit template defaults");
        var customType = new CatalogueEdits(manga, [], () => []).Choice("Type", "add", "", "Serial")!;
        var stored = new Preferences();
        CatalogueSettings.Apply(stored, CatalogueSettings.Capture(customType.Settings));
        check(stored.MediaAction("Serial") == "Manga reader" && stored.EditorProfile("Serial").ExtraFields.Contains("Page count"),
            "added type defaults are persisted in the catalogue");
        throws(() => CollectionTemplate.Find("Invalid"), "unknown templates rejected");
        throws(() => games.Create("", "Games"), "missing singular rejected");
        throws(() => games.Create("Game", "   "), "blank plural rejected");
        throws(() => games.Create("Game", new string('x', 41)), "overlong plural rejected");
        throws(() => games.Create("G\name", "Games"), "embedded control character rejected");

        var presets = TemplateStore.Load(root);
        check(!presets.Any(t => t.Name == "Albums") && presets.Single(t => t.Name == "Music").Editors["Live"].Rules.Any(r => r.Name == "Recorded on" && r.Kind == "Date"), "music replaces Albums with live recording date");
        var photos = presets.Single(t => t.Name == "Photos");
        var family = photos.Editors["Family"];
        check(photos.Types.Take(2).SequenceEqual(["Family","Friends"]) && !family.VisibleFields.Contains("Circle") &&
            family.ExtraFields.Contains("People") && photos.Editors["Travel"].ExtraFields.Contains("Country"), "home photo types and relevant fields");
        check(presets.Single(t => t.Name == "Books").Editors["Audiobook"].ExtraFields.Contains("Narrator"), "audiobook-specific defaults");
        var presetCopy = photos with { Name = "Memories" };
        family.HiddenFields.Add("Camera");
        family.RemovedFields.Add("@Display");
        TemplateStore.Apply(root, [("Photos", presetCopy)]);
        var created = TemplateStore.Load(root).Single(t => t.Name == "Memories").Create();
        check(created.EditorProfile("Family").HiddenFields.Contains("Camera") &&
            created.InitialEditorProfile("Family").RemovedFields.Contains("@Display") &&
            !TemplateStore.Load(root).Single(t => t.Name == "Photos").Editors["Family"].HiddenFields.Contains("Camera"),
            "copied preset independent with hidden and deleted fields");
        throws(() => TemplateStore.Apply(root, [("Photos", presetCopy)]), "duplicate copied template rejected");
        TemplateStore.Apply(root, [("Memories", null)]);
        check(!TemplateStore.Load(root).Any(t => t.Name == "Memories") && created.EditorProfile("Family").HiddenFields.Contains("Camera"),
            "template deletion leaves library unchanged");
        TemplateStore.Apply(root, [("Photos", presetCopy)]);
        var mediaDb = new Library(Path.Combine(temp, "editions.db"));
        var entry = new CatalogueItem { PrimaryTitle = "Media", Editions = [new Edition { Path = "hidden.exe" },new Edition { Name = "Next" }] };
        mediaDb.Save(entry);
        entry.Editions[0].Media = new() { Kinds = ["Audio", "Image"], Audio = "recording.wav", Image = "cover.png", Video = "retained.mp4" };
        entry.Editions[1].Media = new() { Kinds = ["Video"], Video = "trailer.mp4" };
        mediaDb.Save(entry);
        var loaded = new Library(Path.Combine(temp, "editions.db")).All().Single();
        check(loaded.Editions[0].Active().Path == "recording.wav" && loaded.Editions[0].Active("Image").Path == "cover.png" &&
            loaded.Editions[1].Active().Path == "trailer.mp4" && loaded.Editions[0].Media!.Video == "retained.mp4", "independent media assignments survive database reopen");
        throws(() => loaded.Editions[0].Active("Other"), "inactive executable cannot be selected");
        check(ReviewTools.BrokenPaths([loaded], root).Count == 3, "path review only checks active media");
        check(mediaDb.Undo() && mediaDb.All().Single().Editions[0].Media.Kinds.SequenceEqual(new[]{"Other","Folder"}) && mediaDb.Redo() &&
            mediaDb.All().Single().Editions[1].Media!.Video == "trailer.mp4", "media undo and redo preserve enabled kinds");
        mediaDb.Backup(Path.Combine(temp, "Media-backup.db"));
        check(new Library(Path.Combine(temp, "Media-backup.db")).All().Single().Editions[0].Active().Path == "recording.wav", "edition media in database backup");
        var active = ProfileStore.Open(root, "Favorites", games.Create(" Entry ", " Entries "));
        check(ProfileStore.Names(root).SequenceEqual(["Favorites"]) && ProfileStore.StartupName(root) == "Favorites" &&
            active.Settings.ItemSingular == "Entry" && active.Settings.ItemTypeLabel == "Entries", "first named library activated with trimmed terms");
        throws(() => ProfileStore.Manage(root, active.Name, active.Name, "delete", ""), "last library cannot be deleted");
        throws(() => ProfileStore.Open(root, "FAVORITES", new Preferences()), "duplicate library name rejected across case");
        throws(() => ProfileStore.Open(root, "Not here"), "opening a missing library does not create one");
        check(ProfileStore.StartupName(root) == "Favorites", "failed open leaves startup library unchanged");
        active.Database.Save(new() { PrimaryTitle = "First", Type = "RPG", Rating = 4 });
        var renamed = ProfileStore.Manage(root, "Favorites", "Favorites", "rename", "favorites")!;
        check(renamed.Name == "favorites" && ProfileStore.StartupName(root) == "favorites" &&
            renamed.Database.All().Single().Rating == 4, "case-only rename of sole library preserves data");
        var second = ProfileStore.Open(root, "Default", manga);
        check(second.Settings.ItemSingular == "Manga" && second.Database.All().Count == 0 &&
            second.Settings.ItemTypeLabel == "Manga", "Default is a normal name and identical noun forms work");
        throws(() => ProfileStore.Manage(root, "Default", "Default", "rename", "favorites"), "conflicting rename rejected");
        ProfileStore.Manage(root, "Default", "favorites", "rename", "Works");
        check(ProfileStore.StartupName(root) == "Default", "inactive rename leaves selection intact");
        var archive = Path.Combine(temp, "Named-libraries.zip");
        BackupService.Create(root, archive);
        var extracted = Path.Combine(temp, "Named-restore");
        BackupService.Extract(archive, extracted);
        check(TemplateStore.Load(extracted).Any(t => t.Name == "Memories"), "full backup restores custom presets");
        check(ProfileStore.Names(extracted).Length == 2 && !File.Exists(Path.Combine(extracted, "Library.db")) &&
            ProfileStore.Open(extracted, "Default").Settings.CollectionTemplateName == "Manga", "full restore without a root library");
        var restored = ProfileStore.Open(extracted, "Works");
        check(restored.Settings.ItemTypeLabel == "Entries" && restored.Settings.ItemSingular == "Entry" &&
            restored.Settings.CollectionTemplateName == "Games" && restored.Database.All().Single().Type == "RPG",
            "template, terms and type survive archive restore");
        var backupTarget = Directory.CreateDirectory(Path.Combine(temp, "Target")).FullName;
        ProfileRecovery.Restore(backupTarget, "Default", archive);
        check(ProfileStore.Open(backupTarget, "Default").Settings.ItemSingular == "Manga",
            "recover a named Default library from a current-format archive");
        var successor = ProfileStore.Manage(root, "Default", "Default", "delete", "")!;
        check(successor.Name == "Works" && ProfileStore.StartupName(root) == "Works" &&
            successor.Database.All().Single().Rating == 4, "active removal opens remaining library with four-star rating");
        check(ProfileStore.Names(root).SequenceEqual(["Works"]), "removed Default is not recreated");
        ProfileStore.Manage(root, "Works", "Works", "duplicate", "Copy");
        var copy = ProfileStore.Open(root, "Copy");
        check(copy.Settings.ItemSingular == "Entry" && copy.Database.All().Single().Rating == 4,
            "duplication copies terminology, template and rating");
        var bad = Path.Combine(root, "Profiles", "Works", "Library.db");
        File.Move(bad, bad + ".missing");
        throws(() => ProfileStore.Manage(root, "Copy", "Copy", "delete", ""), "broken library cannot replace the last usable library");
        check(ProfileStore.StartupName(root) == "Copy" && copy.Database.All().Count == 1, "failed deletion keeps old session usable");
        File.Move(bad + ".missing", bad);

        var unsupported = Directory.CreateDirectory(Path.Combine(temp, "Unsupported")).FullName;
        var oldDb = Path.Combine(unsupported, "Library.db");
        new Library(oldDb).Save(new() { PrimaryTitle = "Preserved" });
        var oldBytes = File.ReadAllBytes(oldDb);
        throws(() => ProfileStore.Names(unsupported), "root catalogue layout is rejected");
        throws(() => ProfileStore.Open(unsupported, "Default", games.Create()), "root catalogue cannot be opened or mixed with new profiles");
        check(oldBytes.SequenceEqual(File.ReadAllBytes(oldDb)), "unsupported root data is untouched");
        var csv = Path.Combine(temp, "Missing-type.csv");
        File.WriteAllText(csv, "PrimaryTitle,Type\nFirst,\nSecond,Live\n");
        check(Exchange.Read(csv, "Studio").Select(w => w.Type).SequenceEqual(["Studio", "Live"]),
            "missing import types use library defaults and explicit types survive");
        var broken = Directory.CreateDirectory(Path.Combine(temp, "BlockedMarker")).FullName;
        Directory.CreateDirectory(Path.Combine(broken, "ActiveProfile.txt"));
        throws(() => ProfileStore.Open(broken, "Failed", games.Create()), "blocked activation aborts creation");
        check(ProfileStore.Names(broken).Length == 0, "failed activation leaves no phantom library");
        var blockedDir = Directory.CreateDirectory(Path.Combine(broken, "Profiles", "Default")).FullName;
        var blockedDb = new Library(Path.Combine(blockedDir, "Library.db"));
        throws(() => ProfileStore.Manage(broken, "Default", "Default", "rename", "New"), "blocked marker aborts rename");
        check(File.Exists(Path.Combine(blockedDir, "Library.db")) && ProfileStore.Names(broken).SequenceEqual(["Default"]),
            "failed marker write rolls back rename");
    }
}
