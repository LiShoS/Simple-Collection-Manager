using Scm.Core;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

internal static class RecoveryIntegrityTests
{
    static void Sql(string path, string sql, params (string Name, object Value)[] parameters)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var p in parameters)
            command.Parameters.AddWithValue(p.Name, p.Value);
        command.ExecuteNonQuery();
    }

    public static void Run(string temp, Action<bool, string> check, Action<Action, string> throws)
    {
        var root = Path.Combine(temp, "SCM051");
        var path = Path.Combine(root, "Library.db");
        var db = new Library(path);
        var item = new CatalogueItem
        {
            PrimaryTitle = "Original",
            Status = "",
            Notes = "Stable"
        };
        db.Save(item);
        item.PrimaryTitle = "Edited";
        db.Save(item);
        db.Undo();
        var copy = Path.Combine(temp, "good051.db");
        db.Backup(copy);
        var goodBytes = File.ReadAllBytes(copy);
        var originalState = db.All().Single().PrimaryTitle;
        check(originalState == "Original", "verified backup with both undo and redo paths");
        // Fault injection simulates semantic corruption that SQLite itself accepts.
        Sql(path, "UPDATE items SET date='impossible'");
        throws(() => db.Backup(copy), "invalid catalogue cannot overwrite last good SQLite backup");
        check(File.ReadAllBytes(copy).SequenceEqual(goodBytes), "failed database backup preserves previous file byte-for-byte");
        var absent = Path.Combine(temp, "invalid-new051.db");
        throws(() => db.Backup(absent), "invalid catalogue cannot publish a new backup");
        check(!File.Exists(absent), "no unusable backup published");
        db.Restore(copy);
        check(db.Redo() && db.All().Single().PrimaryTitle == "Edited", "verified backup restores usable redo history");
        var backupFolder = Path.Combine(temp, "History051");
        var historyPath = Path.Combine(backupFolder, "Profiles", "Default", "Library.db");
        var history = new Library(historyPath);
        var row = new CatalogueItem
        {
            PrimaryTitle = "Before"
        };
        history.Save(row);
        row.PrimaryTitle = "After";
        history.Save(row);
        var journalZip = Path.Combine(temp, "history051.zip");
        BackupService.Create(backupFolder, journalZip);
        var zipBytes = File.ReadAllBytes(journalZip);
        Sql(historyPath, "UPDATE items SET primary_title='Unjournaled'");
        throws(() => Library.ValidateBackupFile(historyPath), "valid SQLite rows with mismatched applied history rejected");
        throws(() => BackupService.Create(backupFolder, journalZip), "full backup rejects history mismatch");
        check(File.ReadAllBytes(journalZip).SequenceEqual(zipBytes), "history mismatch preserves previous full backup");
        // Deliberately recalculate the manifest hash to prove Verify checks semantics,
        // not merely archive checksums.
        var forged = Path.Combine(temp, "inconsistent051.zip");
        File.Copy(journalZip, forged);
        using (var zip = ZipFile.Open(forged, ZipArchiveMode.Update))
        {
            var manifestEntry = zip.GetEntry("SCM-backup-manifest.json")!;
            JsonNode manifest;
            using (var input = manifestEntry.Open())
                manifest = JsonNode.Parse(input)!;
            manifestEntry.Delete();
            zip.GetEntry("Profiles/Default/Library.db")!.Delete();
            zip.CreateEntryFromFile(historyPath, "Profiles/Default/Library.db");
            manifest["files"]!["Profiles/Default/Library.db"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(historyPath))).ToLowerInvariant();
            using var output = zip.CreateEntry("SCM-backup-manifest.json").Open();
            JsonSerializer.Serialize(output, manifest);
        }

        throws(() => BackupService.Verify(forged), "archive with valid hashes but broken history is rejected by Verify");
        var badRestore = Path.Combine(temp, "badRestore051");
        throws(() => BackupService.Extract(forged, badRestore), "inconsistent full archive cannot be extracted as a restored copy");
        check(!Directory.Exists(badRestore), "failed archive verification publishes no restored directory");
        var redoPath = Path.Combine(temp, "redo051.db");
        var redo = new Library(redoPath);
        var undone = new CatalogueItem
        {
            PrimaryTitle = "Redone"
        };
        redo.Save(undone);
        redo.Undo();
        // Leave the live state absent; corrupt only the redo command's expected before-state.
        var payload = JsonSerializer.Serialize(new[] { new RecordChange(undone.Id, new(JsonSerializer.Serialize(undone)), new(JsonSerializer.Serialize(undone))) });
        Sql(redoPath, "UPDATE journal SET changes=$p WHERE state='Undone'", ("$p", payload));
        throws(() => Library.ValidateBackupFile(redoPath), "redo before-state mismatch rejected even with no applied entries");
        var cfgPath = Path.Combine(temp, "config051.db");
        var configDb = new Library(cfgPath);
        var next = new Preferences();
        next.StoredChoices("Creator").Add("Artist");
        configDb.SaveMany(Array.Empty<CatalogueItem>(), false, "Edit list", next);
        next.StoredChoices("Creator")[0] = "Unjournaled";
        Sql(cfgPath, "UPDATE catalogue_config SET payload=$p", ("$p", CatalogueSettings.Capture(next)));
        throws(() => Library.ValidateBackupFile(cfgPath), "catalogue configuration history mismatch rejected");
        // A genuine branched, partially trimmed journal remains valid.
        var branchPath = Path.Combine(temp, "branch051.db");
        var branch = new Library(branchPath);
        var branched = new CatalogueItem
        {
            PrimaryTitle = "A"
        };
        branch.Save(branched);
        branched.PrimaryTitle = "B";
        branch.Save(branched);
        branch.Undo();
        branched.PrimaryTitle = "C";
        branch.Save(branched);
        branched.PrimaryTitle = "D";
        branch.Save(branched);
        branch.Undo();
        branch.TrimHistory(1, false);
        var branchCopy = Path.Combine(temp, "branch-copy051.db");
        branch.Backup(branchCopy);
        Library.ValidateBackupFile(branchCopy);
        check(branch.Redo() && branch.All().Single().PrimaryTitle == "D", "trimmed history with an abandoned branch and usable redo validates");
        // Malformed imports fail before any catalogue changes.
        var csv = Path.Combine(temp, "malformed051.csv");
        File.WriteAllText(csv, "PrimaryTitle,Notes\nValid,row\nBroken,first,extra\n");
        throws(() => Exchange.Read(csv), "CSV extra values rejected instead of truncated");
        File.WriteAllText(csv, "PrimaryTitle,Notes\nBroken\n");
        throws(() => Exchange.Read(csv), "CSV missing columns rejected");
        File.WriteAllText(csv, "PrimaryTitle,\nRecord,unlabelled\n");
        throws(() => Exchange.Read(csv), "CSV metadata without a header rejected");
        File.WriteAllText(csv, "PrimaryTitle,Status\nRecord,\n");
        check(Exchange.Read(csv).Single().Status == "", "explicit empty imported status preserved");
        File.WriteAllText(csv, "PrimaryTitle\nRecord\n");
        check(Exchange.Read(csv).Single().Status == "Missing", "missing status column retains default");
        var emptyStatus = new CatalogueItem
        {
            PrimaryTitle = "Item",
            Status = ""
        };
        foreach (var ext in new[]
        {
            ".csv",
            ".xlsx"
        }

        )
        {
            var export = Path.Combine(temp, "status051" + ext);
            Exchange.Write(export, new[] { emptyStatus });
            check(Exchange.Read(export).Single().Status == "", "blank status round trip " + ext);
        }

        // A partial recovery of an unavailable profile must work without constructing
        // a Library around the damaged database.
        var brokenRoot = Path.Combine(temp, "Broken051");
        Directory.CreateDirectory(Path.Combine(brokenRoot, "Profiles", "Default"));
        var broken = Path.Combine(brokenRoot, "Profiles", "Default", "Library.db");
        var brokenBytes = new byte[]
        {
            1,
            7,
            5,
            0
        };
        File.WriteAllBytes(broken, brokenBytes);
        var badSource = Path.Combine(temp, "bad-source051.db");
        File.WriteAllBytes(badSource, brokenBytes);
        throws(() => ProfileRecovery.Restore(brokenRoot, "Default", badSource), "startup restore rejects unopenable backup");
        check(File.ReadAllBytes(broken).SequenceEqual(brokenBytes), "failed startup restore preserves damaged original");
        var recovered = ProfileRecovery.Restore(brokenRoot, "Default", copy);
        check(recovered.SafetyCopy != null && File.ReadAllBytes(recovered.SafetyCopy).SequenceEqual(brokenBytes), "startup recovery preserves exact damaged original in recovery copies");
        check(new Library(broken).All().Single().PrimaryTitle == "Original", "database backup restores unavailable default catalogue");
        check(File.ReadAllBytes(copy).SequenceEqual(goodBytes), "startup recovery leaves source backup unchanged");
        check(StorageReview.Scan(brokenRoot).Databases == 1, "damaged quarantined copy does not block storage review");
        var missing = ProfileRecovery.Restore(brokenRoot, "New profile", copy);
        check(missing.SafetyCopy == null && new Library(Path.Combine(brokenRoot, "Profiles", "New profile", "Library.db")).All().Count == 1, "startup recovery also restores a missing profile");
        var journalFile = broken + "-journal";
        File.WriteAllText(journalFile, "preserve");
        var current = File.ReadAllBytes(broken);
        throws(() => ProfileRecovery.Restore(brokenRoot, "Default", copy), "startup recovery refuses to attach a stale journal");
        check(File.ReadAllText(journalFile) == "preserve" && File.ReadAllBytes(broken).SequenceEqual(current), "recovery leaves existing journal and catalogue untouched");
        File.Delete(journalFile);
        // Full backup includes required images, including history, and retains valid
        // unreferenced images. Corrupted unused files are reported, never deleted.
        var artRoot = Path.Combine(temp, "Artwork051");
        var artDb = new Library(Path.Combine(artRoot, "Profiles", "Default", "Library.db"));
        var namedDir = Path.Combine(artRoot, "Profiles", "Named");
        var namedDb = new Library(Path.Combine(namedDir, "Library.db"));
        new Preferences
        {
            Root = @"C:\Original media",
            Dark = false
        }.Save(Path.Combine(namedDir, "Settings.json"));
        var image = Path.Combine(temp, "source051.png");
        File.WriteAllBytes(image, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        var reference = ArtworkStore.Copy(artRoot, "", image);
        namedDb.Save(new CatalogueItem { PrimaryTitle = "Named original", Cover = reference });
        artDb.Save(new CatalogueItem { PrimaryTitle = "Default remains" });
        var unreferencedOriginal = Path.Combine(temp, "unused051.webp");
        File.WriteAllBytes(unreferencedOriginal, Convert.FromBase64String("UklGRh4AAABXRUJQVlA4TBEAAAAvD8AFAAdQ1SKWuf+BiOh/AAA="));
        var unreferencedValid = ArtworkStore.Copy(artRoot, "", unreferencedOriginal);
        var unused = Path.Combine(artRoot, "Artwork", new string ('a', 64) + ".png");
        File.WriteAllText(unused, "damaged unreferenced image");
        var archivePath = Path.Combine(temp, "artwork051.zip");
        var report = BackupService.Create(artRoot, archivePath);
        check(report.SkippedDamagedArtwork.SequenceEqual(new[] { Path.GetFileName(unused) }), "full backup reports damaged unused artwork instead of failing");
        check(File.Exists(unused), "backup leaves damaged unused source untouched");
        BackupService.Verify(archivePath);
        using (var zip = ZipFile.OpenRead(archivePath))
        {
            check(zip.GetEntry("Artwork/" + Path.GetFileName(unused)) == null && zip.GetEntry("Artwork/" + Path.GetFileName(ArtworkStore.Resolve(artRoot, reference))) != null, "backup omits only damaged unused asset and contains required artwork");
            check(zip.GetEntry("Artwork/" + Path.GetFileName(ArtworkStore.Resolve(artRoot, unreferencedValid))) != null, "backup retains valid unused artwork");
        }

        var defaultRoot = Path.Combine(temp, "FullDefault051");
        Directory.CreateDirectory(Path.Combine(defaultRoot, "Profiles", "Default"));
        File.WriteAllBytes(Path.Combine(defaultRoot, "Profiles", "Default", "Library.db"), brokenBytes);
        var restoredDefault = ProfileRecovery.Restore(defaultRoot, "Default", archivePath);
        check(new Library(Path.Combine(defaultRoot, "Profiles", "Default", "Library.db")).All().Single().Title == "Default remains" && restoredDefault.SafetyCopy != null, "ZIP recovery restores broken default profile from archive");
        check(ProfileStore.Names(defaultRoot).SequenceEqual(["Default"]), "ZIP recovery does not import unselected profiles");
        var restoredNamedDir = Path.Combine(brokenRoot, "Profiles", "Named");
        var restoredNamed = ProfileRecovery.Restore(brokenRoot, "Named", archivePath);
        check(new Library(Path.Combine(restoredNamedDir, "Library.db")).All().Single().Title == "Named original", "startup restores chosen named profile from full ZIP");
        check(File.ReadAllBytes(ArtworkStore.Resolve(brokenRoot, reference)).SequenceEqual(File.ReadAllBytes(image)), "ZIP startup recovery restores exact managed artwork");
        check(Preferences.Load(Path.Combine(restoredNamedDir, "Settings.json")).Root == @"C:\Original media", "missing profile layout and media root restored from archive");
        check(new Library(broken).All().Single().PrimaryTitle == "Original", "ZIP startup recovery leaves other profile unchanged");
        throws(() => ProfileRecovery.Restore(brokenRoot, "Absent from ZIP", archivePath), "archive missing chosen profile cannot be substituted");
        check(!Directory.Exists(Path.Combine(brokenRoot, "Profiles", "Absent from ZIP")), "failed ZIP recovery does not create phantom profile");
        // Current settings take precedence and corrupt artwork is repaired.
        var local = new Preferences
        {
            Root = @"D:\Local media"
        };
        local.Save(Path.Combine(restoredNamedDir, "Settings.json"));
        File.WriteAllText(ArtworkStore.Resolve(brokenRoot, reference), "damaged");
        ProfileRecovery.Restore(brokenRoot, "Named", archivePath);
        check(Preferences.Load(Path.Combine(restoredNamedDir, "Settings.json")).Root == @"D:\Local media", "ZIP recovery preserves existing layout and media root");
        check(File.ReadAllBytes(ArtworkStore.Resolve(brokenRoot, reference)).SequenceEqual(File.ReadAllBytes(image)), "ZIP recovery repairs damaged required artwork");
    }
}
