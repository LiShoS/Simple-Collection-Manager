using System.IO;
using System.Text.Json;
using Scm.Core;

namespace Scm.Desktop;
public sealed partial class WebShell
{
    object Snapshot(bool incremental = true, bool? operationApplied = null)
    {
        var db = App.Db;
        var p = App.Pref;
        bool warm = popup is JsonElement descriptor && Text(descriptor, "kind") == "warm";
        var sameDb = snapshotStamp?.SameDatabase(db) == true;
        var snapshotRevision = snapshotStamp?.Revision ?? -1;
        var ids = Array.Empty<string>();
        bool delta = !warm && incremental && sameDb && acknowledgedSnapshot == snapshotSequence && db.TryChangedIds(snapshotRevision, out ids);
        var upserts = Array.Empty<CatalogueItem>();
        var removed = Array.Empty<string>();
        if (!warm)
        {
            if (delta && ids.Length > 0)
            {
                upserts = db.ReadActive(ids).ToArray();
                var active = upserts.Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
                removed = ids.Where(id => !active.Contains(id)).ToArray();
                foreach (var id in removed)
                    records.Remove(id);
                foreach (var w in upserts)
                    records[w.Id] = w;
            }
            else if (!delta)
            {
                var fresh = db.TakeActiveSnapshot();
                records.Clear();
                foreach (var w in fresh)
                    records[w.Id] = w;
            }
        }

        IEnumerable<CatalogueItem> works = warm ? Array.Empty<CatalogueItem>() : records.Values;
        // Catalogue edits (including type/genre configuration) advance the DB
        // revision. Layout-only messages can reuse the acknowledged choices.
        bool reuseChoices = delta && snapshotChoices != null && snapshotRevision == db.Revision;
        if (!reuseChoices)
        {
            var byType = works.ToLookup(w => w.Type.Trim(), StringComparer.OrdinalIgnoreCase);
            snapshotChoices = Preferences.SidebarOptions.ToDictionary(x => x.Field, x => p.Choices(x.Field, works).ToArray());
            snapshotTypes = snapshotChoices["Type"].ToDictionary(x => x, x => new { editor = p.EditorProfile(x), defaults = p.InitialEditorProfile(x), action = p.MediaAction(x), external = p.ExternalApp(x), genres = p.GenreChoices(x, byType[x]) });
        }

        var profiles = App.ProfileNames();
        snapshotStamp = warm ? null : new CatalogueStamp(db, p);
        var baseSyncId = snapshotSequence;
        var syncId = ++snapshotSequence;
        return new
        {
            syncId,
            baseSyncId = delta ? (long? )baseSyncId : null,
            operationApplied,
            works = delta ? null : works.ToArray(),
            delta = delta ? new
            {
                upserts,
                removed
            }

            : null,
            preferences = p,
            reuseChoices,
            choices = reuseChoices ? null : snapshotChoices,
            profile = App.ActiveProfile,
            profiles,
            originalTemplates = delta || warm ? null : CollectionTemplate.All.Select(TemplateDefinition.From),
            templates = delta || warm ? null : TemplateStore.Load(App.DataDir),
            dataDir = App.DataDir,
            sidebarOptions = Preferences.SidebarOptions.Select(x => new { key = x.Field, label = x.Label }),
            starterEntryFields = CustomList.StarterFields,
            optionalFields = Preferences.OptionalEditorFields.Select(x => new { key = x.Key, label = x.Label }),
            typeConfig = reuseChoices ? null : snapshotTypes,
            selfTest = test,
            nativePopups = !test && parentShell == null,
            popup
        };
    }

    void Reply(int id, object? value, string? error = null, bool resyncRequired = false)
    {
        if (!closed)
            view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { id, ok = error == null, value, error, resyncRequired }));
    }

    async void Receive(string message, string[]? files = null)
    {
        int id = -1;
        CatalogueStamp? before = null;
        bool refreshNeeded = false;
        try
        {
            using var doc = JsonDocument.Parse(message);
            var r = doc.RootElement;
            id = Number(r, "id", -1);
            var action = Text(r, "action");
            var data = r.TryGetProperty("data", out var d) ? d : default;
            if (busy || parentShell == null && activePopup != null)
            {
                Reply(id, null, "Another operation or popup is in progress.");
                return;
            }

            busy = true;
            try
            {
                long clientSync = r.TryGetProperty("syncId", out var token) && token.ValueKind == JsonValueKind.Number && token.TryGetInt64(out long seq) ? seq : -1;
                if (clientSync == snapshotSequence)
                    acknowledgedSnapshot = clientSync;
                // Control messages do not change catalogue records. All other actions must
                // acknowledge the exact presentation snapshot before touching current data.
                bool control = action is "state" or "ready" or "testResult" or "popupTitle" or "popupFit" or "popupClose" or "popupTestPassed" or "readerClose" or "readerFull";
                if (!control && (clientSync != snapshotSequence || Text(r, "profile") != App.ActiveProfile || snapshotStamp?.IsCurrent(App.Db, App.Pref) != true))
                {
                    refreshNeeded = true;
                    Reply(id, Snapshot(false), "Catalogue refreshed because an earlier update was missed. Review the current data and retry.", true);
                    return;
                }

                before = new CatalogueStamp(App.Db, App.Pref);
                if (action == "drop")
                {
                    var kind = Text(data, "kind");
                    if (files == null || files.Length is 0 or > 100)
                        throw new ArgumentException("Drop 1 to 100 local files or folders.");
                    if (files.Length > 1 && kind is not ("images" or "editions"))
                        throw new ArgumentException("Drop one file or folder here.");
                    var resultPaths = files.Select(path =>
                    {
                        bool folder = Directory.Exists(path);
                        if (!folder && !File.Exists(path))
                            throw new IOException("Dropped file unavailable.");
                        if (kind != "editions" && folder != (kind is "folder" or "root"))
                            throw new ArgumentException("Drop the correct file or folder type.");
                        if (kind is "images" or "image" && !MediaSelection.IsImage(path))
                            throw new ArgumentException("Drop an image here.");
                        return new
                        {
                            path = Flag(data, "absolute") ? path : Paths.Store(App.Pref.Root, path),
                            folder
                        };
                    }).ToArray();
                    Reply(id, resultPaths);
                    return;
                }

                var result = await DispatchAsync(action, data);
                Reply(id, result);
            }
            finally
            {
                busy = false;
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write(App.DataDir, "RPC", ex);
            bool changed = before != null && !before.IsCurrent(App.Db, App.Pref);
            if (changed || refreshNeeded)
            {
                // A failed refresh must never authorize writes using the old record cache.
                snapshotStamp = null;
                object? recovery = null;
                try
                {
                    recovery = Snapshot(false);
                }
                catch (Exception recoveryError)
                {
                    DiagnosticLog.Write(App.DataDir, "Catalogue refresh", recoveryError);
                }

                Reply(id, recovery, "The catalogue changed. Check the current data before retrying. " + ex.Message, true);
            }
            else
                Reply(id, null, ex.Message);
        }
    }
}
