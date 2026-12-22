using System.IO;
using System.Text.Json;
using Scm.Core;

namespace Scm.Desktop;
public sealed partial class WebShell
{
    object? DispatchData(string action, JsonElement d)
    {
        switch (action)
        {
            case "batchCreate":
            {
                var rows=Read<List<CatalogueItem>>(d,"items");
                if(rows.Count is <1 or >500 || rows.Any(w=>records.ContainsKey(w.Id)))throw new ArgumentException("Choose 1–500 new records.");
                FieldRule.ValidateRows(rows,App.Pref);
                var next=CatalogueSettings.Clone(App.Pref);
                foreach(var w in rows) {App.CollectArtwork(w,null);CatalogueEdits.RegisterChoices(w,next);}
                App.CommitCatalogue(rows,next,"Add selected files or folders",insertOnly:true);
                return null;
            }
            case "saveWork":
            {
                var w = Read<CatalogueItem>(d, "work");
                var copyFrom = Text(d, "copyFrom");
                records.TryGetValue(w.Id, out var previous);
                if (copyFrom.Length > 0)
                {
                    if (previous != null)
                        throw new InvalidOperationException("A copy requires a new record ID.");
                    previous = Find(copyFrom);
                }

                FieldRule.ValidateRows(new[] { w }, App.Pref);
                App.CollectArtwork(w, previous);
                var next = CatalogueSettings.Clone(App.Pref);
                CatalogueEdits.RegisterChoices(w, next);
                App.CommitCatalogue(new[] { w }, next, records.ContainsKey(w.Id) ? "Edit metadata" : "Add item", copyFrom: copyFrom);
                return null;
            }

            case "delete":
            {
                var id = Find(Text(d, "id")).Id;
                App.Db.Delete(id);
                return null;
            }

            case "flag":
            {
                var w = Find(Text(d, "id")).Clone();
                var field = Text(d, "field");
                if (field == "Favorite")
                    w.Favorite = !w.Favorite;
                else if (field == "Bookmark")
                    w.Bookmark = !w.Bookmark;
                else
                    throw new ArgumentException("Invalid flag.");
                App.Db.SaveMany(new[] { w }, false, "Toggle " + field);
                return null;
            }

            case "preferences":
                SetPreferences(d);
                return null;
            case "choice":
                ChangeChoice(d);
                return null;
            case "customListEntry":
            {
                var id=Text(d,"list"); var name=Text(d,"name").Trim();
                if (name.Length==0 || name.Length>200 || name.Any(char.IsControl)) throw new ArgumentException("Enter a valid entry name.");
                if (Preferences.IsParty(id)) {ApplyEdit(Edits().Choice(id,"add","",name));return null;}
                var next=CatalogueSettings.Clone(App.Pref);
                if (!next.CustomLists.TryGetValue(id,out var list)) throw new ArgumentException("Custom list not found.");
                if (list.Entries.Any(v=>MetadataValidation.SameChoice(v,name))) throw new ArgumentException("Entry already exists.");
                list.Entries.Add(name);
                list.SyncIdentities(list.Entries);
                App.CommitCatalogue([],next,"Add list entry");
                return null;
            }
            case "genreChoice":
                ChangeGenreChoice(d);
                return null;
            case "party":
            {
                var role = Text(d, "role");
                var name = Text(d, "name");
                if (!App.Pref.CustomLists.TryGetValue(role, out var list))
                    throw new ArgumentException("Custom list not found.");
                var entries = Preferences.IsParty(role) ? App.Pref.Choices(role, records.Values) : list.Entries;
                name = entries.FirstOrDefault(v => string.Equals(v, name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException("List entry not found.");
                var profile = Read<PartyProfile>(d, "profile");
                var next = CatalogueSettings.Clone(App.Pref);
                var key = next.ExistingProfileKey(role, name);
                next.Profiles.TryGetValue(key, out var previous);
                next.Profiles[key] = profile;
                CustomList.Validate(next);
                CustomList.Collect(profile.Custom,next.CustomLists[role].Fields,
                    path=>ArtworkStore.Copy(App.DataDir,next.Root,path,ArtworkStore.IsManaged(path)));
                App.CollectArtwork(profile, previous);
                App.CommitCatalogue(Array.Empty<CatalogueItem>(), next, "Edit list profile");
                return null;
            }

            case "bulk":
                BulkEdit(d);
                return null;
            case "trash":
                return App.Db.Trash();
            case "recover":
                App.Db.Recover(Read<string[]>(d, "ids"));
                return null;
            case "undo":
                return App.ReplayCatalogue(false);
            case "redo":
                return App.ReplayCatalogue(true);
            default:
                throw new InvalidOperationException("Unsupported data operation.");
        }
    }

    void SetPreferences(JsonElement d) => App.ReplaceLayoutPreferences(LayoutPatch(d));

    Preferences LayoutPatch(JsonElement d)
    {
        var p = CatalogueSettings.Clone(App.Pref);
        if (d.TryGetProperty(nameof(Preferences.ItemSingular), out _) || d.TryGetProperty(nameof(Preferences.ItemTypeLabel), out _))
            p.SetTerms(Text(d, "ItemSingular"), Text(d, "ItemTypeLabel"));
        foreach (var prop in d.EnumerateObject())
        {
            switch (prop.Name)
            {
                case "Shortcuts":
                    var shortcuts = prop.Value.Deserialize<Dictionary<string,string>>() ?? new();
                    Preferences.ValidateShortcuts(shortcuts);
                    p.Shortcuts = shortcuts;
                    break;
                case "Dark":
                    p.Dark = prop.Value.GetBoolean();
                    break;
                case "ItemTypeLabel":
                case "ItemSingular":
                    break; // Validated together, before applying layout preferences.
                case "AccentColor":
                {
                    var accent = prop.Value.GetString() ?? "";
                    if (!Preferences.ValidAccent(accent))
                        throw new ArgumentException("Invalid accent color.");
                    p.AccentColor = accent;
                    break;
                }

                case "CornerRadius":
                    p.CornerRadius = Math.Clamp(prop.Value.GetInt32(), 0, 16);
                    break;
                case "Density":
                {
                    var density = prop.Value.GetString();
                    if (density is not ("Compact" or "Comfortable" or "Spacious"))
                        throw new ArgumentException("Invalid density.");
                    p.Density = density;
                    break;
                }

                case "ContinuousScroll":
                    p.ContinuousScroll = prop.Value.GetBoolean();
                    break;
                case "FitCoverHeight":
                    p.FitCoverHeight = prop.Value.GetBoolean();
                    break;
                case "GalleryShape":
                    var shape = prop.Value.GetString();
                    if (shape is not ("Portrait" or "Square" or "Landscape")) throw new ArgumentException("Invalid gallery shape.");
                    p.GalleryShape = shape;
                    break;
                case "CardWidth":
                    p.CardWidth = Math.Clamp(prop.Value.GetInt32(), 110, 320);
                    break;
                case "CardFields":
                    p.CardFields = (prop.Value.Deserialize<List<string>>() ?? new()).Distinct().Take(24).ToList();
                    break;
                case "SavedViews":
                {
                    var views = prop.Value.Deserialize<Dictionary<string, JsonElement>>() ?? new();
                    if (views.Count > 100 || views.Any(x => x.Key.Length is 0 or > 80 || x.Value.ValueKind != JsonValueKind.Object || x.Value.GetRawText().Length>16000))
                        throw new ArgumentException("Invalid saved views.");
                    p.SavedViews = views;
                    break;
                }
                case "LayoutPresets":
                {
                    var layouts = prop.Value.Deserialize<Dictionary<string, JsonElement>>() ?? new();
                    if (layouts.Count > 100 || layouts.Any(x => x.Key.Length is 0 or > 80 || x.Value.ValueKind != JsonValueKind.Object))
                        throw new ArgumentException("Invalid layout presets.");
                    p.LayoutPresets = layouts;
                    break;
                }

                case "Gallery":
                    p.Gallery = prop.Value.GetBoolean();
                    break;
                case "GroupBy":
                {
                    var v = prop.Value.GetString() ?? "None";
                    if (new[]
                    {
                        "None",
                        "Year",
                        "Artist",
                        "Developer",
                        "Publisher",
                        "Type", "Rating", "Status"
                    }.Contains(v) || v.StartsWith("@field:"))
                        p.GroupBy = v;
                    break;
                }

                case "CustomSort":
                    var custom = prop.Value.GetString() ?? "";
                    if (custom == "" || custom.StartsWith("+@field:") || custom.StartsWith("-@field:")) p.CustomSort = custom;
                    break;
                case "SortIndex":
                    p.SortIndex = Math.Clamp(prop.Value.GetInt32(), 0, 11);
                    break;
                case "AdvancedFilters":
                    p.AdvancedFilters = prop.Value.GetBoolean();
                    break;
                case "SidebarCategories":
                    p.SidebarCategories = (prop.Value.Deserialize<List<string>>() ?? new()).Where(x => Preferences.SidebarOptions.Any(o => o.Field == x) || x.StartsWith("@field:") || Guid.TryParseExact(x, "N", out _)).Distinct().ToList();
                    break;
                case "CollapsedCategories":
                    p.CollapsedCategories = (prop.Value.Deserialize<List<string>>() ?? new()).Where(x => Preferences.SidebarOptions.Any(o => o.Field == x) || x.StartsWith("@field:") || Guid.TryParseExact(x, "N", out _)).Distinct().ToList();
                    break;
                case "Root":
                {
                    var root = prop.Value.GetString()?.Trim() ?? "";
                    if (root.Length > 0 && (!Path.IsPathFullyQualified(root) || !Directory.Exists(root)))
                        throw new ArgumentException("Choose an existing absolute collection folder.");
                    p.Root = root;
                    break;
                }

                case "SidebarWidth":
                    p.SidebarWidth = Math.Clamp(prop.Value.GetDouble(), 160, 340);
                    break;
                case "DetailsWidth":
                    p.DetailsWidth = Math.Clamp(prop.Value.GetDouble(), 240, 520);
                    break;
                case "TableSortProperty":
                {
                    var field = prop.Value.GetString() ?? "";
                    if (field == "" || typeof(CatalogueItem).GetProperty(field)?.PropertyType == typeof(string) || field == "Rating" || field.StartsWith("@field:"))
                        p.TableSortProperty = field;
                    break;
                }

                case "TableSortDescending":
                    p.TableSortDescending = prop.Value.GetBoolean();
                    break;
                case "ColumnOrder":
                    p.ColumnOrder = prop.Value.Deserialize<Dictionary<string, int>>() ?? new();
                    break;
                case "ColumnWidths":
                    p.ColumnWidths = prop.Value.Deserialize<Dictionary<string, double>>() ?? new();
                    break;
                default:
                    throw new ArgumentException("Unknown layout preference.");
            }
        }

        return p;
    }

    CatalogueEdits Edits() => new(App.Pref, records.Values, App.Db.Trash);
    static void ApplyEdit(CatalogueEdit? edit)
    {
        if (edit != null)
            App.CommitCatalogue(edit.Items, edit.Settings, edit.Label);
    }

    void ChangeChoice(JsonElement d) => ApplyEdit(Edits().Choice(Text(d, "field"), Text(d, "op"), Text(d, "old"), Text(d, "name"), Number(d, "delta")));
    void ChangeGenreChoice(JsonElement d) => ApplyEdit(Edits().Genre(Text(d, "type"), Text(d, "op"), Text(d, "old"), Text(d, "name"), Number(d, "delta")));
    void BulkEdit(JsonElement d)
    {
        string field = Text(d, "field");
        var rows = Edits().Bulk(Read<string[]>(d, "ids").Select(Find), field, Text(d, "value"));
        if (field is "Favorite" or "Bookmark" or "Rating")
        {
            App.Db.SaveMany(rows, false, field == "Rating" && rows.Count == 1 ? "Change rating" : "Bulk edit: " + field);
            return;
        }
        var next = CatalogueSettings.Clone(App.Pref);
        foreach (var item in rows)
        {
            CustomList.Collect(item,next.EditorProfile(item.Type),
                path=>ArtworkStore.Copy(App.DataDir,next.Root,path,ArtworkStore.IsManaged(path)));
            CatalogueEdits.RegisterChoices(item,next);
        }
        App.CommitCatalogue(rows,next,"Bulk edit: " + field);
    }
}
