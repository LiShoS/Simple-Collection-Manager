namespace Scm.Core;
public sealed record FieldDefinition(string Key, string Caption, bool BuiltIn, bool Visible, FieldRule? Rule)
{
    public string Read(CatalogueItem item) => BuiltIn ? CustomList.Read(item,Key) :
        item.Custom.FirstOrDefault(x=>MetadataValidation.SameChoice(x.Key,Key)).Value ?? "";
    public void Write(CatalogueItem item,string value)
    {
        if (BuiltIn) CustomList.Write(item,Key,value);
        else item.Custom[item.Custom.Keys.FirstOrDefault(k=>MetadataValidation.SameChoice(k,Key)) ?? Key]=value;
    }
}
public sealed class TypeEditorProfile
{
    // Keys are immutable storage identifiers; labels are editable presentation.
    public Dictionary<string,string> Labels { get; set; } = new();
    public Dictionary<string,string> BuiltInLabels { get; set; } = new();
    public string Label(string key, string fallback, bool builtIn=false) =>
        (builtIn ? BuiltInLabels : Labels).FirstOrDefault(x => MetadataValidation.SameChoice(x.Key,key)).Value ?? fallback;

    public void ValidateLabels(bool nested = false)
    {
        var keys = ExtraFields.ToArray();
        FieldRule.ValidateNames(Labels.Keys);
        FieldRule.ValidateNames(BuiltInLabels.Keys);
        if (BuiltInLabels.Any(x=>nested || !Preferences.OptionalEditorFields.Any(f=>MetadataValidation.SameChoice(f.Key,x.Key)) || FieldRule.InvalidName(x.Value)))
            throw new ArgumentException("Invalid built-in field caption.");
        if (Labels.Any(x => !keys.Contains(x.Key,StringComparer.OrdinalIgnoreCase) || FieldRule.InvalidName(x.Value)))
            throw new ArgumentException("Invalid field caption.");
        FieldRule.ValidateNames(ExtraFields.Select(k => Label(k,k)).Concat(nested ? ["Name"] : Preferences.OptionalEditorFields.Where(f => !RemovedFields.Contains(f.Key)).Select(f => Label(f.Key,f.Label,true))));
    }

    // One definition enumerator for typed built-ins and custom metadata; hidden values still validate.
    public IEnumerable<FieldDefinition> Definitions()
    {
        foreach (var field in Preferences.OptionalEditorFields)
            if (!RemovedFields.Contains(field.Key))
                yield return new(field.Key,Label(field.Key,field.Label,true),true,VisibleFields.Contains(field.Key),BuiltIns.GetValueOrDefault(field.Key));
        foreach (var key in ExtraFields)
            yield return new(key,Label(key,key),false,!HiddenFields.Any(x=>MetadataValidation.SameChoice(x,key)),Rules.FirstOrDefault(r=>MetadataValidation.SameChoice(r.Name,key)));
    }

    public List<string> VisibleFields { get; set; } = new();
    public List<string> ExtraFields { get; set; } = new();
    public List<string> HiddenFields { get; set; } = [];
    public List<string> RemovedFields { get; set; } = [];
    public Dictionary<string,FieldRule> BuiltIns { get; set; } = new();
    public string Icon { get; set; } = "";
    public List<FieldRule> Rules { get; set; } = new();

    public TypeEditorProfile Clone() => new()
    {
        Icon = Icon,
        Labels = new(Labels),
        BuiltInLabels = new(BuiltInLabels),
        BuiltIns = BuiltIns.ToDictionary(x=>x.Key,x=>x.Value with { Options = [.. x.Value.Options] }),
        HiddenFields = [.. HiddenFields],
        RemovedFields = [.. RemovedFields],
        Rules = Rules.Select(r => r with { Options = r.Options.ToList() }).ToList(),
        VisibleFields = VisibleFields.ToList(),
        ExtraFields = ExtraFields.ToList()
    };
}
