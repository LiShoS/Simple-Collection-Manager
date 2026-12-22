using Scm.Core;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

static class BackupAndHistoryTests
{
    public static void Run(string temp, Action<bool, string> check, Action<Action, string> throws)
    {
        var root = Path.Combine(temp, "MultiProfile");
        var dbPath = Path.Combine(root, "Profiles", "Default", "Library.db");
        var db = new Library(dbPath);
        var settings = new Preferences();
        var stamp = new CatalogueStamp(db, settings);
        check(stamp.IsCurrent(db, settings), "published snapshot matches initial database");
        check(!stamp.IsCurrent(db, new Preferences()), "changed preferences invalidate an older form");
        check(!stamp.IsCurrent(new Library(dbPath), settings), "same-revision replacement database invalidates an older form");
        var w = new CatalogueItem
        {
            PrimaryTitle = "Example"
        };
        db.Save(w);
        check(!stamp.IsCurrent(db, settings), "commit invalidates old snapshot before next reply is built");
        File.WriteAllText(Path.Combine(root, "Profiles", "Default", "other.bak"), "Unrelated backup");
        db.Backup(Path.Combine(root, "Profiles", "Default", "user-backup.bak"));
        check(StorageReview.Scan(root).Databases == 2, "storage review distinguishes database backups from unrelated files");
        var badCopy = Path.Combine(root, "Profiles", "Default", "Library.db.pre-restore-broken.bak");
        File.WriteAllText(badCopy, "Broken SCM backup");
        throws(() => StorageReview.Scan(root), "storage review reports damaged SCM safety copies");
        File.Delete(badCopy);
        var archive = Path.Combine(temp, "LibraryBackup.zip");
        BackupService.Create(root, archive);
        var cancelledDir = Path.Combine(temp, "CancelledRestore");
        using (var cancellation = new CancellationTokenSource())
        {
            cancellation.Cancel();
            throws(()=>BackupService.Extract(archive,cancelledDir,cancellation.Token),"archive cancellation is observed");
            check(!Directory.Exists(cancelledDir) && !Directory.GetDirectories(temp,"CancelledRestore.stage-*").Any(),"cancelled restore publishes no files");
        }
        var original = File.ReadAllBytes(archive);
        var legacy = Path.Combine(temp, "BeforeProfileInventory.zip");
        File.Copy(archive, legacy);
        using (var oldZip = ZipFile.Open(legacy, ZipArchiveMode.Update))
        {
            var entry = oldZip.GetEntry("SCM-backup-manifest.json")!;
            JsonNode manifest;
            using (var input = entry.Open())
                manifest = JsonNode.Parse(input)!;
            manifest.AsObject().Remove("profiles");
            entry.Delete();
            using var output = new StreamWriter(oldZip.CreateEntry("SCM-backup-manifest.json").Open());
            output.Write(manifest.ToJsonString());
        }

        var legacyRoot = Path.Combine(temp, "LegacyRestored");
        throws(() => BackupService.Extract(legacy, legacyRoot), "backup without profile inventory rejected");
        check(!Directory.Exists(legacyRoot), "invalid backup does not publish restored directory");
        var other = Path.Combine(root, "Profiles", "Extra");
        Directory.CreateDirectory(other);
        throws(() => BackupService.Create(root, archive), "missing profile database stops full backup");
        check(original.SequenceEqual(File.ReadAllBytes(archive)), "interrupted full backup preserves last good ZIP");
        var extra = new Library(Path.Combine(other, "Library.db"));
        extra.Save(new CatalogueItem { PrimaryTitle = "Secondary" });
        var active = Path.Combine(root, "ActiveProfile.txt");
        File.WriteAllText(active, "Ghost");
        throws(() => BackupService.Create(root, archive), "stale active profile cannot pass backup verification");
        File.WriteAllText(active, "Extra");
        BackupService.Create(root, archive);
        var extracted = Path.Combine(temp, "MultiRestored");
        BackupService.Extract(archive, extracted);
        check(new Library(Path.Combine(extracted, "Profiles", "Extra", "Library.db")).All().Single().PrimaryTitle == "Secondary" && new Library(Path.Combine(extracted, "Profiles", "Default", "Library.db")).All().Single().Id == w.Id, "verified backup restores both default and active named library");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Update))
        {
            var entry = zip.GetEntry("SCM-backup-manifest.json")!;
            JsonNode manifest;
            using (var input = entry.Open())
                manifest = JsonNode.Parse(input)!;
            manifest["profiles"]!.AsArray().Add("Missing");
            entry.Delete();
            using var output = new StreamWriter(zip.CreateEntry("SCM-backup-manifest.json").Open());
            output.Write(manifest.ToJsonString());
        }

        throws(() => BackupService.Verify(archive), "inventory catches a completely omitted profile");
        // A missing history schema must be rejected, never silently rebuilt.
        var damaged = Path.Combine(temp, "MissingIndex.db");
        File.Copy(dbPath, damaged);
        using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = damaged, Pooling = false }.ToString()))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DROP TRIGGER journal_items_insert; DROP TRIGGER journal_items_update; DROP TRIGGER journal_items_delete; DROP TABLE journal_items;";
            cmd.ExecuteNonQuery();
        }

        throws(() => new Library(damaged), "missing history index is rejected");
        db = new Library(dbPath);
        check(db.History(10, 0, w.Id).Count == 1, "item history index persists across reopen");
        var second = new CatalogueItem
        {
            PrimaryTitle = "Other"
        };
        db.Save(second);
        w.Notes = new string ('x', 100000);
        db.Save(w);
        var page = db.History(1, 0, w.Id);
        check(page.Single().Changes.Single().Id == w.Id && db.History(10, page[0].Id, w.Id).Count == 1, "item history pages skip unrelated records");
        w.Notes = "Retained";
        db.Save(w);
        db.TrimHistory(1, false);
        check(db.History(10, 0, w.Id).Count == 1 && db.History(10, 0, second.Id).Count == 0, "history trim clears old index entries");
        var previous = db.DatabaseStats();
        var compacted = db.Compact();
        check(previous.ReusableBytes > 0 && compacted.Bytes < previous.Bytes && compacted.ReusableBytes == 0, "explicit compaction reclaims free pages");
        check(db.All().Count == 2 && db.Undo() && db.Redo() && db.All().Single(x => x.Id == w.Id).Notes == "Retained", "compaction preserves records and replay");
        var batch = Enumerable.Range(0, 110).Select(i => new CatalogueItem { PrimaryTitle = "Row " + i }).ToList();
        extra.SaveMany(batch);
        var summary = extra.HistorySummaries(1).Single();
        check(summary.Count == 110 && extra.HistorySummaries(1, summary.Id).Single().Count == 1, "history summary counts records and pages without payloads");
        var first = extra.ReadHistoryDetails(summary.Id);
        var last = extra.ReadHistoryDetails(summary.Id, offset: 100);
        check(first.Changes.Count == 50 && first.HasMore && last.Changes.Count == 10 && !last.HasMore && last.Changes.Last().Id == batch.Last().Id, "bulk transaction details page without losing the last change");
        var filtered = extra.HistorySummaries(workId: batch[88].Id).Single();
        check(extra.ReadHistoryDetails(filtered.Id, batch[88].Id).Changes.Single().Id == batch[88].Id, "single-item details exclude other records in a bulk import");
        var cfg = new Preferences();
        cfg.SetGenreChoices("Game", new[] { "Puzzle" });
        extra.SaveMany(Array.Empty<CatalogueItem>(), false, "Genres", cfg);
        var configOnly = extra.HistorySummaries(1).Single();
        var configDetail = extra.ReadHistoryDetails(configOnly.Id);
        check(configOnly.Count == 0 && configDetail.CatalogueBefore != null && configDetail.CatalogueAfter!.Contains("Puzzle"), "settings-only transactions remain visible in paged details");
        throws(() => extra.ReadHistoryDetails(9999999), "obsolete history selection rejected");
        foreach (var ext in new[]
        {
            ".ico",
            ".webp",
            ".png"
        }

        )
        {
            using var fixture = typeof(BackupAndHistoryTests).Assembly.GetManifestResourceStream("fixture" + ext)!;
            using var buffer = new MemoryStream();
            fixture.CopyTo(buffer);
            ImageBounds.Validate(buffer.ToArray(), ext);
            check(true, "real application artwork passes dimension preflight " + ext);
        }

        static byte[] Box(string type, params byte[][] parts)
        {
            var bytes = new byte[8 + parts.Sum(x => x.Length)];
            BinaryPrimitives.WriteInt32BigEndian(bytes, bytes.Length);
            System.Text.Encoding.ASCII.GetBytes(type).CopyTo(bytes, 4);
            int i = 8;
            foreach (var part in parts)
            {
                part.CopyTo(bytes, i);
                i += part.Length;
            }

            return bytes;
        }

        static byte[] Ispe(int dimension)
        {
            var bytes = new byte[12];
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(4), dimension);
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), dimension);
            return Box("ispe", bytes);
        }

        static byte[] Avif(params byte[][] properties) => Box("meta", new byte[4], Box("iprp", Box("ipco", properties)));
        ImageBounds.Validate(Avif(Ispe(800)), ".avif");
        check(true, "AVIF spatial property passes preflight");
        throws(() => ImageBounds.Validate(Avif(Ispe(128), Ispe(10000)), ".avif"), "oversized second AVIF property rejected");
        throws(() => ImageBounds.Validate(Box("mdat", Ispe(128)), ".avif"), "unrelated AVIF payload is not a dimension header");
        throws(() => ImageBounds.Validate(Avif(Ispe(128))[..^1], ".avif"), "truncated AVIF box rejected");
        var icon = new byte[62];
        icon[2] = 1;
        icon[4] = 1;
        icon[14] = 40;
        icon[18] = 22;
        icon[22] = 40;
        icon[26] = 32;
        icon[30] = 64;
        ImageBounds.Validate(icon, ".ico");
        check(true, "icon DIB frame passes dimension preflight");
        BinaryPrimitives.WriteInt32LittleEndian(icon.AsSpan(26), 10000);
        BinaryPrimitives.WriteInt32LittleEndian(icon.AsSpan(30), 20000);
        throws(() => ImageBounds.Validate(icon, ".ico"), "oversized embedded icon DIB rejected");
        icon[18] = 255;
        throws(() => ImageBounds.Validate(icon, ".ico"), "icon frame outside file rejected");
        foreach (var ext in new[]
        {
            ".jpg",
            ".webp",
            ".gif",
            ".bmp",
            ".png"
        }

        )
            throws(() => ImageBounds.Validate(new byte[] { 1, 2, 3 }, ext), "missing dimensions rejected for " + ext);
    }
}
