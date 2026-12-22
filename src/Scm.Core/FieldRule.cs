using System.Text.Json;
using System.Globalization;

namespace Scm.Core;
public sealed record FieldRule(string Name, string Kind, List<string> Options)
{
    public string Source { get; init; } = "";
    public string Unit { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesList => Kind is "CustomList" or "MultiCustomList";
    public static bool Supported(string kind) => kind is "Caption" or "Text" or "Date" or "Number" or "Checkbox" or "Link" or "List" or "Image" or "CustomList" or "MultiList" or "MultiCustomList" or "Duration" or "Progress";
    public static string[] Values(string value)
    {
        if (value.Length==0) return [];
        try {
            var values=JsonSerializer.Deserialize<string[]>(value) ?? throw new ArgumentException("Expected a list of values.");
            if(values.Any(string.IsNullOrWhiteSpace)||values.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=values.Length)
                throw new ArgumentException("Choose unique non-empty values.");
            return values;
        } catch(JsonException error){throw new ArgumentException("Expected a list of values.",error);}
    }
    public static decimal? DurationSeconds(string value)
    {
        if (decimal.TryParse(value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var seconds) && seconds>=0) return seconds;
        var parts=value.Split(':');
        if(parts.Length is not (2 or 3)||parts.Any(x=>!int.TryParse(x,NumberStyles.None,CultureInfo.InvariantCulture,out _))) return null;
        var n=parts.Select(x=>int.Parse(x,CultureInfo.InvariantCulture)).ToArray();
        if(n[^1]>=60 || (n.Length==3&&n[1]>=60)) return null;
        return n.Length==3 ? n[0]*3600m+n[1]*60m+n[2] : n[0]*60m+n[1];
    }
    public static bool InvalidName(string name) => string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80 || name.Any(char.IsControl);
    public static void ValidateNames(IEnumerable<string> names)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
            if (InvalidName(name) || !seen.Add(name.Trim())) throw new ArgumentException("Choose unique valid field names.");
    }
    public FieldRule Clean(string name)
    {
        if (InvalidName(name)) throw new ArgumentException("Invalid field name.");
        if (!Supported(Kind))
            throw new ArgumentException("Unsupported field type.");
        var choices = Kind is "List" or "MultiList" ? Options.Select(x=>x.Trim()).Where(x=>x.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToList() : [];
        if (Kind is "List" or "MultiList" && choices.Count == 0) throw new ArgumentException("Add choices for " + name + ".");
        if (UsesList && string.IsNullOrWhiteSpace(Source)) throw new ArgumentException("Select a list for " + name + ".");
        return new(name,Kind,choices) {Source = UsesList ? Source : "", Unit=Kind=="Number"?Unit.Trim():""};
    }
    public static List<FieldRule> Normalize(TypeEditorProfile profile)
    {
        ValidateNames(profile.ExtraFields);
        ValidateNames(profile.Rules.Select(r=>r.Name));
        var rules = new List<FieldRule>();
        foreach (var name in profile.ExtraFields.Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var rule = profile.Rules.FirstOrDefault(r => MetadataValidation.SameChoice(r.Name,name));
            if (rule != null) rules.Add(rule.Clean(name));
        }
        return rules;
    }

    public static void NormalizeKeys(CatalogueItem work)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cleaned = new Dictionary<string, string>();
        foreach (var(raw, value)in work.Custom)
        {
            var name = raw.Trim();
            if (InvalidName(name))
                throw new ArgumentException("Custom field names cannot be empty.");
            if (!keys.Add(name))
                throw new ArgumentException("Duplicate custom field " + name + ".");
            cleaned.Add(name, value);
        }

        work.Custom = cleaned;
        work.Type = work.Type.Trim();
    }

    public static bool WebLink(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.Host.Length > 0;
    public static void ValidateRows(IEnumerable<CatalogueItem> rows, Preferences preferences)
    {
        var byType = new Dictionary<string, TypeEditorProfile>(StringComparer.OrdinalIgnoreCase);
        int row = 0;
        foreach (var work in rows)
        {
            row++;
            try
            {
                work.Validate();

                if (string.IsNullOrWhiteSpace(work.Type))
                    throw new ArgumentException("Choose a type.");
                if (!byType.TryGetValue(work.Type, out var rules))
                    byType[work.Type] = rules = preferences.EditorProfile(work.Type);
                if (!rules.RemovedFields.Contains("Date",StringComparer.OrdinalIgnoreCase) && (!rules.BuiltIns.TryGetValue("Date",out var dateRule) || dateRule.Kind == "Date"))
                    work.Date = MetadataValidation.Date(work.Date);
                if (rules.BuiltIns.ContainsKey("Genre") && work.Genres.Count > 1)
                    throw new ArgumentException("Choose a single genre before changing this field type.");
                foreach (var field in rules.Definitions())
                    if (field.Rule is { } rule && (field.Key != "Date" || !field.BuiltIn || rule.Kind != "Date"))
                        rule.ValidateValue(field.Read(work),preferences);
            }
            catch (ArgumentException error)
            {
                throw new InvalidDataException($"Record {row} ({work.PrimaryTitle}) - {error.Message}", error);
            }
        }
    }

    public void ValidateValues(Dictionary<string,string> values, Preferences p)
    {
        foreach (var pair in values.Where(x => MetadataValidation.SameChoice(x.Key,Name))) ValidateValue(pair.Value,p);
    }

    public void ValidateValue(string value, Preferences p)
    {
            if (value.Length == 0) return;
            bool valid = Kind switch
            {
                "Caption" => !value.Contains('\n') && !value.Contains('\r'),
                "CustomList" => p.CustomLists.TryGetValue(Source, out var list) &&
                    list.Entries.Contains(value, StringComparer.OrdinalIgnoreCase),
                "MultiList" => Values(value).All(v=>Options.Contains(v,StringComparer.OrdinalIgnoreCase)),
                "MultiCustomList" => p.CustomLists.TryGetValue(Source,out var multi) && Values(value).All(v=>multi.EntryIds.Values.Contains(v,StringComparer.Ordinal)),
                "Duration" => DurationSeconds(value)!=null,
                "Progress" => decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture,out var progress) && progress>=0 && progress<=100,
                "Date" => MetadataValidation.NormalizeDate(value)!=null,
                "Number" => decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
                "Checkbox" => bool.TryParse(value, out _),
                "Link" => WebLink(value),
                "List" => Options.Contains(value, StringComparer.OrdinalIgnoreCase),
                _ => true
            };
            if (!valid)
                throw new ArgumentException("Invalid " + Kind.ToLowerInvariant() + " value for " + Name + ".");
    }
}
