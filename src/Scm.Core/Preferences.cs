namespace Scm.Core;
public sealed partial class Preferences : LayoutSettings
{
    public string CollectionTemplateName { get; set; } = "General";
    public Dictionary<string, TypeEditorProfile> StarterFields { get; set; } = new();
    public Dictionary<string, string> ExternalApps { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string ExternalApp(string type) => ExternalApps.FirstOrDefault(x => string.Equals(x.Key, type, StringComparison.OrdinalIgnoreCase)).Value ?? "";
    public void SetExternalApp(string type, string path)
    {
        foreach (var key in ExternalApps.Keys.Where(x => string.Equals(x, type, StringComparison.OrdinalIgnoreCase)).ToArray())
            ExternalApps.Remove(key);
        if (!string.IsNullOrWhiteSpace(path))
            ExternalApps[type] = path;
    }

    public Dictionary<string, CustomList> CustomLists { get; set; } = CustomList.Defaults();
    public Dictionary<string, PartyProfile> Profiles { get; set; } = new();

    public static readonly (string Field, string Label)[] SidebarOptions =
    {
        ("Type", "Items"),
        ("Creator", "Artists"),
        ("Developer", "Developers"),
        ("Circle", "Publishers"),
        ("Tag", "Tags"),
        ("Year", "Years"),
        ("Genre", "Genres"),
        ("Engine", "Engines"),
        ("Collection", "Collections"),
        ("Franchise", "Franchises"),
        ("Status", "Statuses"),
        ("Rating", "Ratings")
    };
    public static bool IsParty(string field) => field is "Creator" or "Circle" or "Developer";
    public static string ProfileKey(string field, string name) => field + ":" + name.Trim();
    public string ExistingProfileKey(string field, string name)
    {
        var key = ProfileKey(field, name);
        if (Profiles.ContainsKey(key)) return key;
        return Profiles.Keys.FirstOrDefault(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) ?? key;
    }
    public List<string> StoredChoices(string field) => field switch
    {
        "Creator" or "Circle" or "Developer" => CustomLists[field].Entries,
        "Type" => PublicationTypes,
        _ => throw new ArgumentException("Not an editable list.", nameof(field))};
    public static string ChoiceValue(CatalogueItem w, string field) => (field switch
    {
        "Creator" => w.Creator,
        "Circle" => w.Circle,
        "Developer" => w.Developer,
        "Type" => w.Type,
        "Year" => w.Year,
        "Genre" => w.Genres.FirstOrDefault() ?? "",
        "Engine" => w.Engine,
        "Collection" => w.Collection,
        "Franchise" => w.Franchise,
        "Status" => w.Status,
        "Rating" => w.Rating==0?"Unrated":w.Rating.ToString(System.Globalization.CultureInfo.InvariantCulture)+" ★",
        _ => ""
    }).Trim();
    public static void SetChoiceValue(CatalogueItem w, string field, string value)
    {
        switch (field)
        {
            case "Creator":
                w.Creator = value;
                break;
            case "Circle":
                w.Circle = value;
                break;
            case "Developer":
                w.Developer = value;
                break;
            case "Type":
                w.Type = value;
                break;
            default:
                throw new ArgumentException("Not an editable list.", nameof(field));
        }
    }

    public static bool CanMove(int count, int index, int delta) => index >= 0 && index < count && (delta == -1 || delta == 1) && index + delta >= 0 && index + delta < count;
    public List<string> PublicationTypes { get; set; } = new()
    {
        "Game",
        "Manga",
        "CG collection",
        "Anime",
        "Video",
        "Artbook",
        "Digital art",
        "Other"
    };
    // Explicit genre order per item type. Existing record values are also visible.
    public Dictionary<string, List<string>> GenresByType { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> GenreChoices(string type, IEnumerable<CatalogueItem> works)
    {
        var saved = GenresByType.FirstOrDefault(x => string.Equals(x.Key, type, StringComparison.OrdinalIgnoreCase)).Value ?? new List<string>();
        return saved.Concat(works.Where(w => UsesStarter(w,"Genre") && MetadataValidation.SameChoice(w.Type, type)).SelectMany(w => w.Genres).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void SetGenreChoices(string type, IEnumerable<string> values)
    {
        foreach (var key in GenresByType.Keys.Where(x => string.Equals(x, type, StringComparison.OrdinalIgnoreCase)).ToArray())
            GenresByType.Remove(key);
        GenresByType[type] = values.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void RemoveGenreChoices(string type)
    {
        foreach (var key in GenresByType.Keys.Where(x => string.Equals(x, type, StringComparison.OrdinalIgnoreCase)).ToArray())
            GenresByType.Remove(key);
    }

    public void RenameGenreChoices(string oldName, string newName)
    {
        var values = GenreChoices(oldName, Array.Empty<CatalogueItem>());
        RemoveGenreChoices(oldName);
        SetGenreChoices(newName, values);
    }

    public Dictionary<string, string> TypeActions { get; set; } = new();

    // Titles, publication type and collection status always remain available.
    public static readonly (string Key, string Label)[] OptionalEditorFields =
    {
        ("Creator", "Artist"),
        ("Developer", "Developer"),
        ("Circle", "Publisher"),
        ("Date", "Release date"),
        ("Genre", "Genre"),
        ("Engine", "Engine"),
        ("Collection", "Collection"),
        ("Franchise", "Franchise / series"),
        ("RJ", "RJ identifiers"),
        ("RE", "RE identifiers"),
        ("Notes", "Notes")
    };
    public Dictionary<string, TypeEditorProfile> TypeEditorProfiles { get; set; } = new();

    public static TypeEditorProfile DefaultEditorProfile(string type)
    {
        var name = type.Trim();
        var visible = OptionalEditorFields.Select(x => x.Key).ToList();
        string[] extras = Array.Empty<string>();
        bool game = name.Contains("Game", StringComparison.OrdinalIgnoreCase);
        bool comic = new[]
        {
            "Manga",
            "Comic",
            "Artbook"
        }.Contains(name, StringComparer.OrdinalIgnoreCase);
        bool art = name.Contains("CG", StringComparison.OrdinalIgnoreCase) || name.Equals("Digital art", StringComparison.OrdinalIgnoreCase);
        bool video = new[]
        {
            "Anime",
            "Animation",
            "Video"
        }.Contains(name, StringComparer.OrdinalIgnoreCase);
        if (game)
        {
            extras = art ? new[]
            {
                "Platform",
                "Image count",
                "Resolution"
            }

            : new[]
            {
                "Platform"
            };
        }
        else if (comic)
        {
            visible.Remove("Engine");
            visible.Remove("Developer");
            extras = new[]
            {
                "Page count"
            };
        }
        else if (art)
        {
            visible.Remove("Engine");
            visible.Remove("Developer");
            extras = new[]
            {
                "Image count",
                "Resolution"
            };
        }
        else if (video)
        {
            visible.Remove("Engine");
            visible.Remove("Developer");
            extras = new[]
            {
                "Duration",
                "Resolution"
            };
        }

        return new()
        {
            VisibleFields = visible,
            Rules = extras.Select(name => new FieldRule(name,name.EndsWith(" count") ? "Number" : "Caption",[])).ToList(),
            ExtraFields = extras.ToList()
        };
    }

    CollectionTemplate? SpecializedTemplate => CollectionTemplateName == "General" ? null :
        CollectionTemplate.All.FirstOrDefault(t => t.Name == CollectionTemplateName);

    public void InitializeType(string type)
    {
        if (PublicationTypes.Count == 0 && StarterFields.Count == 0 && CollectionTemplateName != "General" && SpecializedTemplate == null)
            StarterFields[type] = new();
        if (SpecializedTemplate is not { } template)
        {
            if (CollectionTemplateName != "General" && StarterFields.FirstOrDefault() is { Value: not null } origin)
            {
                if (!TypeEditorProfiles.Keys.Contains(type, StringComparer.OrdinalIgnoreCase))
                    SetEditorProfile(type, StarterFields.GetValueOrDefault(type) ?? origin.Value);
                TypeActions.TryAdd(type, MediaAction(origin.Key));
            }
            return;
        }
        if (!TypeEditorProfiles.Keys.Contains(type, StringComparer.OrdinalIgnoreCase))
            SetEditorProfile(type, template.Editor(type));
        if (!TypeActions.Keys.Contains(type, StringComparer.OrdinalIgnoreCase))
            TypeActions[type] = template.Action;
    }

    public TypeEditorProfile InitialEditorProfile(string type) =>
        StarterFields.FirstOrDefault(x => MetadataValidation.SameChoice(x.Key, type)).Value?.Clone() ?? SpecializedTemplate?.Editor(type) ?? DefaultEditorProfile(type);

    public TypeEditorProfile EditorProfile(string type)
    {
        var saved = TypeEditorProfiles.FirstOrDefault(x => string.Equals(x.Key, type.Trim(), StringComparison.OrdinalIgnoreCase));
        return saved.Value?.Clone() ?? InitialEditorProfile(type);
    }

    public void SetEditorProfile(string type, TypeEditorProfile profile)
    {
        FieldRule.ValidateNames(profile.ExtraFields);
        profile.ValidateLabels();
        var known = OptionalEditorFields.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        var cleaned = new TypeEditorProfile()
        {
            Labels = new(profile.Labels),
            BuiltInLabels = new(profile.BuiltInLabels),
            VisibleFields = profile.VisibleFields.Where(known.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            HiddenFields = profile.HiddenFields.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            RemovedFields = profile.RemovedFields.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            BuiltIns = profile.BuiltIns.Where(x => known.Contains(x.Key)).ToDictionary(x => x.Key,x => x.Value.Clean(x.Key)),
            Icon = profile.Icon ?? "",
            Rules = FieldRule.Normalize(profile),
            ExtraFields = profile.ExtraFields.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        };
        RemoveEditorProfile(type);
        TypeEditorProfiles[type.Trim()] = cleaned;
    }

    public void RemoveEditorProfile(string type)
    {
        foreach (var key in TypeEditorProfiles.Keys.Where(x => string.Equals(x, type, StringComparison.OrdinalIgnoreCase)).ToArray())
            TypeEditorProfiles.Remove(key);
    }

    public void RenameEditorProfile(string oldName, string newName)
    {
        // Materialize the old defaults too, so renaming Game to an arbitrary name retains its fields.
        var profile = EditorProfile(oldName);
        var original = InitialEditorProfile(oldName);
        foreach (var key in StarterFields.Keys.Where(x => MetadataValidation.SameChoice(x, oldName)).ToArray())
            StarterFields.Remove(key);
        StarterFields[newName] = original;
        RemoveEditorProfile(oldName);
        SetEditorProfile(newName, profile);
    }

    public string MediaAction(string type)
    {
        var entry = TypeActions.FirstOrDefault(x => string.Equals(x.Key, type, StringComparison.OrdinalIgnoreCase));
        if (entry.Key != null)
            return entry.Value;
        if (SpecializedTemplate is { } template)
            return template.Action;
        if (type.Equals("Manga", StringComparison.OrdinalIgnoreCase))
            return "Manga reader";
        if (type.Contains("Game", StringComparison.OrdinalIgnoreCase) || new[]
        {
            "Anime",
            "Animation",
            "Video"
        }.Contains(type, StringComparer.OrdinalIgnoreCase))
            return "Windows default";
        if (type.Contains("CG", StringComparison.OrdinalIgnoreCase) || new[]
        {
            "Artbook",
            "Digital art"
        }.Contains(type, StringComparer.OrdinalIgnoreCase))
            return "Image gallery";
        return "Windows default";
    }

    public bool UsesStarter(CatalogueItem item,string field)
    {
        if (!IsParty(field) && field != "Genre") return true;
        var editor = TypeEditorProfiles.GetValueOrDefault(item.Type);
        if (editor == null && TypeEditorProfiles.Count != 0)
            editor = TypeEditorProfiles.FirstOrDefault(e=>MetadataValidation.SameChoice(e.Key,item.Type)).Value;
        return editor == null || (!editor.BuiltIns.ContainsKey(field) && !editor.RemovedFields.Contains(field));
    }

    public IEnumerable<string> Choices(string field, IEnumerable<CatalogueItem> works)
    {
        var items = field is "Creator" or "Circle" or "Developer" or "Type" ? StoredChoices(field) : new List<string>();
        works = works.Where(w=>UsesStarter(w,field));
        // Explicitly stored order takes priority; newly observed values follow in alphabetical order.
        return items.Concat((field == "Genre" ? works.SelectMany(w => w.Genres) : field == "Tag" ? works.SelectMany(w => w.Tags) : works.Select(w => ChoiceValue(w, field))).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    public static bool MoveChoice(List<string> values, int index, int delta)
    {
        if (!CanMove(values.Count, index, delta))
            return false;
        int target = index + delta;
        (values[index], values[target]) = (values[target], values[index]);
        return true;
    }
}
