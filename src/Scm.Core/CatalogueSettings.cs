using System.Text.Json;

namespace Scm.Core;
// Catalogue dictionaries participate in the database transaction; window and theme settings do not.
public static class CatalogueSettings
{
    static readonly JsonSerializerOptions StrictJson = new() { AllowDuplicateProperties = false };
    public static string Capture(Preferences p)
    {
        CustomList.Validate(p);
        // SQLite configuration/history stores profiles by stable ID, not mutable display name.
        var profiles = new Dictionary<string,PartyProfile>();
        foreach (var (key,profile) in p.Profiles)
        {
            var split=key.IndexOf(':');
            if (split<0) throw new ArgumentException("Invalid profile key.");
            var listId=key[..split];
            var list=p.CustomLists[listId];
            var name=key[(split+1)..];
            var entry=list.EntryIds.FirstOrDefault(e=>MetadataValidation.SameChoice(e.Key,name)).Value
                ?? throw new ArgumentException("Profile entry not found.");
            profiles.Add(listId+":"+entry,profile);
        }
        return JsonSerializer.Serialize(new { p.CustomLists, p.CollectionTemplateName, p.StarterFields, p.PublicationTypes, Profiles=profiles, p.GenresByType, p.TypeActions, p.ExternalApps, p.TypeEditorProfiles });
    }
    public static Preferences Clone(Preferences p) => JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(p))!;
    public static void Apply(Preferences p, string payload)
    {
        try { ApplyValidated(p, payload); }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NullReferenceException or KeyNotFoundException)
        {
            throw new InvalidDataException("Invalid catalogue settings. " + ex.Message, ex);
        }
    }

    static void ApplyValidated(Preferences p, string payload)
    {
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 9 || new[]
        {
            "CustomLists",
            "CollectionTemplateName",
            "StarterFields",
            "PublicationTypes",
            "Profiles",
            "GenresByType",
            "TypeActions",
            "ExternalApps",
            "TypeEditorProfiles"
        }.Any(k => !root.TryGetProperty(k, out _)))
            throw new InvalidDataException("Incomplete catalogue settings.");
        var c = JsonSerializer.Deserialize<Preferences>(payload, StrictJson) ?? throw new InvalidDataException("Invalid catalogue settings.");
        if (c.CustomLists == null || c.StarterFields == null || string.IsNullOrWhiteSpace(c.CollectionTemplateName) || c.PublicationTypes == null || c.Profiles == null || c.GenresByType == null || c.TypeActions == null || c.ExternalApps == null || c.TypeEditorProfiles == null)
            throw new InvalidDataException("Invalid catalogue settings collections.");
        if (c.Profiles.Any(x => x.Value == null || x.Value.Custom == null || typeof(PartyProfile).GetProperties().Where(v => v.PropertyType == typeof(string)).Any(v => v.GetValue(x.Value) == null)) || c.GenresByType.Any(x => x.Value == null) || c.TypeEditorProfiles.Any(x => x.Value == null || x.Value.RemovedFields == null || x.Value.HiddenFields == null || x.Value.ExtraFields == null || x.Value.VisibleFields == null || x.Value.Icon == null || x.Value.Rules == null || x.Value.Rules.Any(r => r == null || string.IsNullOrWhiteSpace(r.Name) || r.Options == null || !FieldRule.Supported(r.Kind))))
            throw new InvalidDataException("Invalid catalogue profile data.");
        foreach (var editor in c.TypeEditorProfiles.Values.Concat(c.StarterFields.Values))
        {
            if (editor.BuiltIns == null || editor.BuiltIns.Keys.Except(Preferences.OptionalEditorFields.Select(f=>f.Key)).Any())
                throw new InvalidDataException("Invalid built-in fields.");
            editor.ValidateLabels();
            foreach (var rule in editor.BuiltIns.Values) rule.Clean(rule.Name);
        }
        foreach (var list in c.CustomLists.Values)
        {
            if (list.EntryIds.Values.Any(id => !Guid.TryParseExact(id, "N", out _)) ||
                list.EntryIds.Values.Distinct().Count() != list.EntryIds.Count ||
                list.Entries.Any(name => !list.EntryIds.ContainsKey(name)))
                throw new InvalidDataException("Invalid entry identity registry.");
        }
        var profiles=new Dictionary<string,PartyProfile>();
        foreach (var (key,profile) in c.Profiles)
        {
            var split=key.IndexOf(':');
            if (split<0 || !c.CustomLists.TryGetValue(key[..split],out var list))
                throw new InvalidDataException("Invalid profile identity.");
            var entryId=key[(split+1)..];
            var name=list.EntryIds.SingleOrDefault(e=>e.Value==entryId).Key
                ?? throw new InvalidDataException("Unknown profile identity.");
            profiles.Add(Preferences.ProfileKey(key[..split],name),profile);
        }
        c.Profiles=profiles;
        CustomList.Validate(c);
        p.CustomLists = c.CustomLists;
        p.CollectionTemplateName = c.CollectionTemplateName;
        p.StarterFields = c.StarterFields;
        p.PublicationTypes = c.PublicationTypes;
        p.Profiles = c.Profiles;
        p.GenresByType = c.GenresByType;
        p.TypeActions = c.TypeActions;
        p.ExternalApps = c.ExternalApps;
        p.TypeEditorProfiles = c.TypeEditorProfiles;
    }
}
