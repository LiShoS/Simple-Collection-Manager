namespace Scm.Core;

// Stable keys link many item types to one editable vocabulary. Entries have a flat field set.
public sealed class CustomList
{
    public string Name { get; set; } = "";
    public List<string> Entries { get; set; } = [];
    // Entry identities are independent of their visible names.
    public Dictionary<string,string> EntryIds { get; set; } = new();
    public void SyncIdentities(IEnumerable<string> names)
    {
        var old = new Dictionary<string,string>(EntryIds,StringComparer.OrdinalIgnoreCase);
        EntryIds = names.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(n=>n,n=>old.GetValueOrDefault(n) ?? Guid.NewGuid().ToString("N"));
        if (EntryIds.Values.Any(v=>!Guid.TryParseExact(v,"N",out _)) || EntryIds.Values.Distinct().Count()!=EntryIds.Count)
            throw new ArgumentException("Invalid list entry identities.");
    }
    public void RenameIdentity(string old, string name)
    {
        var key=EntryIds.Keys.FirstOrDefault(k=>MetadataValidation.SameChoice(k,old));
        if (key == null) return;
        var id=EntryIds[key];
        EntryIds.Remove(key);
        if (name.Length>0) EntryIds[name]=id;
    }
    public TypeEditorProfile Fields { get; set; } = new();

    public static string[] StarterFields => ["Original Name", "Romaji", "English Name", "Aliases", "Website", "Country", "Notes"];
    static TypeEditorProfile ProfileFields() => new()
    {
        ExtraFields = [.. StarterFields],
        Rules = StarterFields.Select(name => new FieldRule(name, name switch
        {
            "Website" => "Link", "Notes" => "Text", _ => "Caption"
        }, [])).ToList()
    };

    public static Dictionary<string, CustomList> Defaults() => new()
    {
        ["Creator"] = new() { Name = "Artists", Fields = ProfileFields() },
        ["Developer"] = new() { Name = "Developers", Fields = ProfileFields() },
        ["Circle"] = new() { Name = "Publishers", Fields = ProfileFields() }
    };

    public static void Validate(Preferences p)
    {
        if (p.CustomLists == null || new[]{"Creator","Developer","Circle"}.Except(p.CustomLists.Keys).Any())
            throw new ArgumentException("Missing starter list.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, list) in p.CustomLists)
        {
            if (!Preferences.IsParty(id) && !Guid.TryParseExact(id, "N", out _))
                throw new ArgumentException("Invalid list ID.");
            if (string.IsNullOrWhiteSpace(list.Name) || !names.Add(list.Name.Trim()))
                throw new ArgumentException("Choose a unique list name.");
            if (list.Fields.ExtraFields.Any(n=>FieldRule.InvalidName(n) || MetadataValidation.SameChoice(n,"Name")) ||
                list.Fields.ExtraFields.Select(n=>n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=list.Fields.ExtraFields.Count)
                throw new ArgumentException("Choose unique entry field names.");
            if (list.Fields.BuiltIns.Count != 0 || list.Fields.Rules.Any(r => r.UsesList))
                throw new ArgumentException("List entries cannot contain custom lists.");
            list.Fields.ValidateLabels(true);
            list.Fields.Rules = FieldRule.Normalize(list.Fields);
            if (list.Entries.Any(string.IsNullOrWhiteSpace) ||
                list.Entries.Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Entries.Count)
                throw new ArgumentException("Enter unique names in " + list.Name + ".");
            var profileNames=p.Profiles.Keys.Where(k=>k.StartsWith(id+":",StringComparison.Ordinal)).Select(k=>k[(id.Length+1)..]);
            list.SyncIdentities(list.Entries.Concat(profileNames));
        }
        foreach (var editor in p.TypeEditorProfiles.Values)
            foreach (var rule in editor.Rules.Concat(editor.BuiltIns.Values))
                if (rule.UsesList && !p.CustomLists.ContainsKey(rule.Source))
                    throw new ArgumentException("Select a custom list for " + rule.Name + ".");
        if (p.Profiles.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != p.Profiles.Count)
            throw new ArgumentException("Duplicate entry profiles.");
        foreach (var (key, profile) in p.Profiles)
        {
            var id = key.Split(':')[0];
            if (!p.CustomLists.TryGetValue(id, out var list)) throw new ArgumentException("Unknown list.");
            foreach (var rule in list.Fields.Rules)
                rule.ValidateValues(profile.Custom, p);
        }
    }

    public static void Collect(Dictionary<string,string> values, TypeEditorProfile editor, Func<string,string> copy)
    {
        foreach (var name in values.Keys.ToArray())
            if (editor.Rules.Any(r => r.Kind == "Image" && MetadataValidation.SameChoice(name,r.Name)))
                values[name] = copy(values[name]);
    }

    public static void Collect(CatalogueItem item, TypeEditorProfile editor, Func<string,string> copy)
    {
        foreach (var field in editor.Definitions().Where(f=>f.Rule?.Kind=="Image"))
        {
            var value=field.Read(item);
            if (value.Length>0) field.Write(item,copy(value));
        }
    }

    public static string Read(CatalogueItem w, string key) =>
        key == "Genre" ? w.Genres.FirstOrDefault() ?? "" : (string)typeof(CatalogueItem).GetProperty(key)!.GetValue(w)!;

    public static void Write(CatalogueItem w, string key, string value)
    {
        if (key == "Genre") w.SetGenres([value]);
        else typeof(CatalogueItem).GetProperty(key)!.SetValue(w,value);
    }

    public static bool RenameLinks(CatalogueItem item, TypeEditorProfile editor, string source, string old, string name)
    {
        bool changed = false;
        foreach (var field in editor.Definitions().Where(f=>f.Rule is { Kind:"CustomList" } r && r.Source==source))
            if (MetadataValidation.SameChoice(field.Read(item),old))
            {
                field.Write(item,name);
                changed=true;
            }
        return changed;
    }
}
