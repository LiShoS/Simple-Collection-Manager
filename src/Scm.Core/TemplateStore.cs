using System.Text.Json;

namespace Scm.Core;

// A template is copied at creation time. Later changes cannot rewrite a library.
public sealed record TemplateDefinition(string Name, string Singular, string Plural, string[] Types,
    Dictionary<string, TypeEditorProfile> Editors, Dictionary<string, string> Actions)
{
    public Dictionary<string,CustomList> CustomLists { get; init; } = CustomList.Defaults();
    public string? GalleryShape { get; init; }
    public bool? FitCoverHeight { get; init; }
    public int? CardWidth { get; init; }
    public List<string>? CardFields { get; init; }
    public Dictionary<string,List<string>>? Genres { get; init; }
    public bool BuiltIn => CollectionTemplate.All.Any(t => t.Name == Name);

    public static TemplateDefinition From(CollectionTemplate t)
    {
        var p = t.Create();
        return new(t.Name, t.Singular, t.Plural, t.Types, t.Types.ToDictionary(x => x, p.EditorProfile),
            t.Types.ToDictionary(x => x, p.MediaAction)){CustomLists=p.CustomLists, GalleryShape=p.GalleryShape,FitCoverHeight=p.FitCoverHeight,CardWidth=p.CardWidth,CardFields=p.CardFields,Genres=p.GenresByType};
    }

    public Preferences Create(string? singular = null, string? plural = null)
    {
        static bool Invalid(string s) => string.IsNullOrWhiteSpace(s) || s.Length > 80 || s.Trim() != s ||
            s.Any(char.IsControl) || s is "__proto__" or "constructor" or "prototype";
        if (Invalid(Name) ||
            Types.Any(Invalid) || Types.Distinct(StringComparer.OrdinalIgnoreCase).Count() != Types.Length)
            throw new ArgumentException("Use a template name and unique type names (1–80 characters).");
        var p = new Preferences { CollectionTemplateName = Name, PublicationTypes = [.. Types] };
        p.CustomLists = JsonSerializer.Deserialize<Dictionary<string,CustomList>>(JsonSerializer.Serialize(CustomLists))!;
        p.SetTerms(singular ?? Singular, plural ?? Plural);
        foreach (var type in Types)
        {
            if (!Editors.TryGetValue(type, out var profile) || !Actions.TryGetValue(type, out var mode) ||
                mode is not ("Windows default" or "Image gallery" or "Manga reader") || profile.ExtraFields.Any(Invalid))
                throw new ArgumentException("Check the fields and opening action for " + type + ".");
            p.SetEditorProfile(type, profile);
            p.TypeEditorProfiles[type].Icon = "";
            p.StarterFields[type] = p.EditorProfile(type);
            p.TypeActions[type] = mode;
        }
        foreach (var key in new[] { "Creator", "Developer", "Circle", "Engine", "Genre", "Collection", "Franchise" })
            if (!p.TypeEditorProfiles.Values.Any(e => e.VisibleFields.Contains(key))) p.SidebarCategories.Remove(key);
        if (!p.TypeEditorProfiles.Values.Any(e => e.VisibleFields.Contains("Date")))
        {
            p.SortIndex = 2;
            if (p.TypeEditorProfiles.Values.Any(e => e.ExtraFields.Contains("Date taken") && !e.HiddenFields.Contains("Date taken")))
                p.CustomSort = "-@field:date taken";
        }
        CollectionTemplate.ApplyDefaults(p,Name);
        if(GalleryShape != null) { if(GalleryShape is not ("Portrait" or "Square" or "Landscape")) throw new ArgumentException("Invalid gallery shape."); p.GalleryShape=GalleryShape; }
        if(FitCoverHeight.HasValue)p.FitCoverHeight=FitCoverHeight.Value;
        if(CardWidth.HasValue)p.CardWidth=Math.Clamp(CardWidth.Value,110,320);
        if(CardFields!=null)p.CardFields=[..CardFields.Distinct().Take(24)];
        if(Genres!=null)foreach(var type in Types)if(Genres.TryGetValue(type,out var genres))p.SetGenreChoices(type,genres);
        CustomList.Validate(p);
        return p;
    }
}

public static class TemplateStore
{
    sealed record TemplateFile(int Format, List<TemplateDefinition> Templates);
    const int Format = 1;
    const string FileName = "Templates.json";
    static List<TemplateDefinition> Overrides(string root)
    {
        var path = Path.Combine(root, FileName);
        return File.Exists(path) ? Parse(File.ReadAllText(path)) : [];
    }

    internal static List<TemplateDefinition> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("Format", out var version) || version.ValueKind != JsonValueKind.Number ||
            !version.TryGetInt32(out int number) || number != Format ||
            !root.TryGetProperty("Templates", out var data) || data.ValueKind != JsonValueKind.Array ||
            data.EnumerateArray().Any(t => t.ValueKind != JsonValueKind.Object || !t.TryGetProperty("CustomLists", out _)))
            throw new InvalidDataException("Unsupported template format.");
        var entries = data.Deserialize<List<TemplateDefinition>>() ?? throw new InvalidDataException("Empty templates.");
        if (entries.Select(t=>t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=entries.Count)
            throw new InvalidDataException("Duplicate template names.");
        foreach (var t in entries) t.Create();
        return entries;
    }

    public static TemplateDefinition[] Load(string root)
    {
        var all = CollectionTemplate.All.Select(TemplateDefinition.From).ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var t in Overrides(root)) all[t.Name] = t;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or JsonException or InvalidDataException or NullReferenceException or UnauthorizedAccessException)
        {
            // Keep existing libraries accessible. Apply() still refuses to overwrite an unreadable file.
            DiagnosticLog.Write(root, "Read templates", ex);
        }
        return all.Values.ToArray();
    }

    // Validate the final set first. A rename is a removal and an addition in the same batch.
    public static void Apply(string root, IReadOnlyList<(string Source, TemplateDefinition? Value)> changes)
    {
        if (changes.Count == 0) return;
        var entries = Overrides(root);
        var removed = changes.Where(c => c.Value == null).Select(c => c.Source).ToHashSet(StringComparer.Ordinal);
        entries.RemoveAll(t => removed.Contains(t.Name));
        foreach (var (source, value) in changes)
        {
            if (value == null) continue;
            value.Create();
            if (source == value.Name) entries.RemoveAll(t => t.Name == source);
            else if (CollectionTemplate.All.Any(t => t.Name.Equals(value.Name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Choose a unique template name.");
            if (entries.Any(t => t.Name.Equals(value.Name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Choose a unique template name.");
            entries.Add(value);
        }
        var path = Path.Combine(root, FileName);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new TemplateFile(Format, entries),
                    new JsonSerializerOptions { IgnoreReadOnlyProperties = true });
                stream.Flush(true);
            }
            Parse(File.ReadAllText(temp));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
