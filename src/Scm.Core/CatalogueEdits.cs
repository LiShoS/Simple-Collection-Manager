namespace Scm.Core;
// Edits are prepared on detached records. The caller commits the entire result
// with its catalogue settings in a single transaction.
public sealed record CatalogueEdit(List<CatalogueItem> Items, Preferences Settings, string Label)
{
    public List<CatalogueItem> RecycledItems { get; init; } = [];
}
public sealed class CatalogueEdits(Preferences preferences, IEnumerable<CatalogueItem> items, Func<List<CatalogueItem>> trash)
{
    static bool Same(string a, string b) => MetadataValidation.SameChoice(a, b);
    static string[] Names(string s) => s.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    public static void RegisterChoices(CatalogueItem w, Preferences p)
    {
        foreach (var field in new[]
        {
            "Creator",
            "Developer",
            "Circle",
            "Type"
        }

        )
        {
            if (!p.UsesStarter(w,field)) continue;
            var value = Preferences.ChoiceValue(w, field);
            var list = p.StoredChoices(field);
            if (value.Length > 0 && !list.Contains(value, StringComparer.OrdinalIgnoreCase))
            {
                list.Add(value);
                if (field == "Type") p.InitializeType(value);
                else p.CustomLists[field].SyncIdentities(list);
            }
        }
    }

    public CatalogueEdit? Choice(string field, string op, string old, string name, int delta = 0)
    {
        name = name.Trim();
        var p = CatalogueSettings.Clone(preferences);
        var changedRows = new List<CatalogueItem>();
        var stored = p.StoredChoices(field);
        var choices = p.Choices(field, items).ToList();
        int index = choices.FindIndex(x => Same(x, old));
        if (op == "move")
        {
            if (!Preferences.MoveChoice(choices, index, delta))
                return null;
        }
        else if (op == "add")
        {
            if (name.Length == 0 || choices.Any(x => Same(x, name)))
                throw new ArgumentException("Enter a unique non-empty name.");
            choices.Add(name);
            if (field == "Type") p.InitializeType(name);
        }
        else if (op == "rename" || op == "remove")
        {
            if (index < 0)
                throw new ArgumentException("Select a list value.");
            old = choices[index];
            var affected = items.Where(w => preferences.UsesStarter(w,field) && Same(Preferences.ChoiceValue(w, field), old)).Select(w => w.Clone()).ToList();
            if (trash().Any(w => preferences.UsesStarter(w,field) && Same(Preferences.ChoiceValue(w, field), old)))
                throw new InvalidOperationException("Restore recycled records using this value before changing it.");
            if (op == "remove")
            {
                if (affected.Count > 0)
                    throw new InvalidOperationException("This value is used by existing records.");
                choices.RemoveAt(index);
                if (Preferences.IsParty(field))
                    p.Profiles.Remove(p.ExistingProfileKey(field, old));
                if (field == "Type")
                {
                    p.RemoveGenreChoices(old);
                    p.RemoveEditorProfile(old);
                    foreach (var key in p.StarterFields.Keys.Where(x => Same(x, old)).ToArray())
                        p.StarterFields.Remove(key);
                    p.SetExternalApp(old, "");
                    foreach (var key in p.TypeActions.Keys.Where(x => Same(x, old)).ToArray())
                        p.TypeActions.Remove(key);
                }
            }
            else
            {
                if (name.Length == 0 || choices.Where((_, i) => i != index).Any(x => Same(x, name)))
                    throw new ArgumentException("Enter a unique non-empty name.");
                if (name == old)
                    return null;
                foreach (var w in affected)
                    Preferences.SetChoiceValue(w, field, name);
                changedRows = affected;
                choices[index] = name;
                if (Preferences.IsParty(field) && p.Profiles.Remove(p.ExistingProfileKey(field, old), out var profile))
                    p.Profiles[Preferences.ProfileKey(field, name)] = profile;
                if (field == "Type")
                {
                    p.RenameGenreChoices(old, name);
                    var mode = p.MediaAction(old);
                    var external = p.ExternalApp(old);
                    p.RenameEditorProfile(old, name);
                    p.SetExternalApp(old, "");
                    p.SetExternalApp(name, external);
                    foreach (var key in p.TypeActions.Keys.Where(x => Same(x, old)).ToArray())
                        p.TypeActions.Remove(key);
                    p.TypeActions[name] = mode;
                }
            }
        }
        else
            throw new ArgumentException("Unknown list operation.");
        stored.Clear();
        stored.AddRange(choices);
        if (Preferences.IsParty(field))
        {
            var list = p.CustomLists[field];
            if (op is "rename" or "remove") list.RenameIdentity(old,op=="rename"?name:"");
            list.SyncIdentities(stored);
        }
        return new(changedRows, p, op + " " + field);
    }

    public CatalogueEdit? Genre(string type, string op, string old, string name, int delta = 0)
    {
        if (!preferences.Choices("Type", items).Any(x => Same(x, type)))
            throw new ArgumentException("List value not found.");
        name = name.Trim();
        var p = CatalogueSettings.Clone(preferences);
        var changedRows = new List<CatalogueItem>();
        var choices = p.GenreChoices(type, items);
        int index = choices.FindIndex(x => Same(x, old));
        if (op == "move")
        {
            if (!Preferences.MoveChoice(choices, index, delta))
                return null;
        }
        else if (op == "add")
        {
            if (name.Length == 0 || choices.Any(x => Same(x, name)))
                throw new ArgumentException("Enter a unique non-empty genre.");
            choices.Add(name);
        }
        else if (op is "rename" or "remove")
        {
            if (index < 0)
                throw new ArgumentException("Select a genre.");
            old = choices[index];
            var affected = items.Where(w => preferences.UsesStarter(w,"Genre") && Same(w.Type, type) && w.Genres.Any(g => Same(g, old))).Select(w => w.Clone()).ToList();
            if (trash().Any(w => preferences.UsesStarter(w,"Genre") && Same(w.Type, type) && w.Genres.Any(g => Same(g, old))))
                throw new InvalidOperationException("Restore recycled records using this genre before changing it.");
            if (op == "remove")
            {
                if (affected.Count > 0)
                    throw new InvalidOperationException("This genre is used by existing records of this type.");
                choices.RemoveAt(index);
            }
            else
            {
                if (name.Length == 0 || choices.Where((_, i) => i != index).Any(x => Same(x, name)))
                    throw new ArgumentException("Enter a unique non-empty genre.");
                foreach (var w in affected)
                    w.SetGenres(w.Genres.Select(g => Same(g, old) ? name : g));
                changedRows = affected;
                choices[index] = name;
            }
        }
        else
            throw new ArgumentException("Unknown genre operation.");
        p.SetGenreChoices(type, choices);
        return new(changedRows, p, op + " genre: " + type);
    }

    public List<CatalogueItem> Bulk(IEnumerable<CatalogueItem> selection, string field, string value)
    {
        var rows = selection.DistinctBy(w => w.Id).Select(w => w.Clone()).ToList();
        if (rows.Count == 0)
            throw new ArgumentException("Select at least one record.");
        value = value.Trim();
        bool retyped = field.StartsWith("@builtin:", StringComparison.Ordinal);
        if (retyped || field.StartsWith("@custom:", StringComparison.Ordinal))
        {
            var key = field[(retyped ? 9 : 8)..];
            FieldRule? first = null;
            var definitions = new Dictionary<string, FieldDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                if (!definitions.TryGetValue(row.Type, out var def))
                {
                    def = preferences.EditorProfile(row.Type).Definitions()
                        .FirstOrDefault(f => f.BuiltIn == retyped && f.Visible && Same(f.Key, key))
                        ?? throw new ArgumentException("That field is unavailable for one or more selected types.");
                    if (retyped && def.Rule == null || def.Rule?.Kind == "Image")
                        throw new ArgumentException("This field cannot be edited in bulk.");
                    var rule = def.Rule ?? new FieldRule(def.Key, "Caption", []);
                    if (first != null && (first.Kind != rule.Kind || first.Source != rule.Source ||
                        first.Unit != rule.Unit || !first.Options.SequenceEqual(rule.Options)))
                        throw new ArgumentException("Select records with compatible field definitions.");
                    first = rule;
                    rule.ValidateValue(value, preferences);
                    definitions.Add(row.Type, def);
                }
                def.Write(row, value);
            }
            return rows;
        }
        var starterKey = field is "GenreAdd" or "GenreRemove" ? "Genre" : field;
        if (Preferences.OptionalEditorFields.Any(f => f.Key == starterKey))
        {
            foreach (var type in rows.Select(w => w.Type).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var editor = preferences.EditorProfile(type);
                if (!editor.VisibleFields.Contains(starterKey) || editor.RemovedFields.Contains(starterKey) ||
                    editor.BuiltIns.ContainsKey(starterKey))
                    throw new ArgumentException("Choose a field available for every selected type.");
            }
        }
        var tags = Names(value);
        if (field is "GenreAdd" or "GenreRemove" && value.Length == 0)
            throw new ArgumentException("Choose a genre.");
        if (field is "Genre" or "GenreAdd" or "GenreRemove" && value.Length > 0 && rows.Select(w => w.Type.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Any(type => !preferences.GenreChoices(type, items).Any(g => Same(g, value))))
            throw new ArgumentException("Choose a genre available for every selected type.");
        if (field == "Type" && (value.Length == 0 || !preferences.Choices("Type", items).Any(t => Same(t, value))))
            throw new ArgumentException("Choose an existing type.");
        var allowed = field == "Type" ? preferences.GenreChoices(value, items).ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
        foreach (var w in rows)
        {
            switch (field)
            {
                case "Type":
                    w.ChangeType(value, allowed!);
                    break;
                case "Genre":
                    w.SetGenres(new[] { value });
                    break;
                case "GenreAdd":
                    w.SetGenres(w.Genres.Append(value));
                    break;
                case "GenreRemove":
                    w.SetGenres(w.Genres.Where(g => !Same(g, value)));
                    break;
                case "Rating":
                    w.Rating = int.Parse(value);
                    break;
                case "Favorite":
                    w.Favorite = bool.Parse(value);
                    break;
                case "Bookmark":
                    w.Bookmark = bool.Parse(value);
                    break;
                case "TagsAdd":
                    w.Tags = w.Tags.Concat(tags).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    break;
                case "TagsRemove":
                    w.Tags = w.Tags.Where(x => !tags.Contains(x, StringComparer.OrdinalIgnoreCase)).ToList();
                    break;
                case "TagsReplace":
                    w.Tags = tags.ToList();
                    break;
                default:
                    if (!new[]
                    {
                        "Creator",
                        "Developer",
                        "Circle",
                        "Engine",
                        "Collection",
                        "Franchise",
                        "Status",
                        "Date"
                    }.Contains(field))
                        throw new ArgumentException("Invalid bulk field.");
                    typeof(CatalogueItem).GetProperty(field)!.SetValue(w, field == "Date" ? MetadataValidation.Date(value) : value);
                    break;
            }

            w.Validate();
        }

        FieldRule.ValidateRows(rows, preferences);
        return rows;
    }
}
