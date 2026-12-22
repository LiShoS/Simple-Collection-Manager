using System.Text.Json;

namespace Scm.Core;

// Build on detached values. A later invalid operation must leave all earlier edits unapplied.
public sealed record SettingsOperation(string Field, string Op, string Old, string Name, int Delta, string Type);
public sealed record TypeChange(TypeEditorProfile Editor, string Action, string External);
public sealed record SettingsBatch(List<SettingsOperation> Ops, Dictionary<string, TypeChange> Types,
    Dictionary<string, CustomList> Lists, Dictionary<string, PartyProfile> Profiles)
{
    public CatalogueEdit Prepare(Preferences layout, IEnumerable<CatalogueItem> active,
        Func<List<CatalogueItem>> trash, Func<string,string> copy)
    {
        var next = CatalogueSettings.Clone(layout);
        var lists = JsonSerializer.Deserialize<Dictionary<string,CustomList>>(JsonSerializer.Serialize(Lists))!;
        var profiles = JsonSerializer.Deserialize<Dictionary<string,PartyProfile>>(JsonSerializer.Serialize(Profiles))!;
        var rows = active.ToDictionary(w => w.Id);
        var changed = new HashSet<string>();
        var recycled = new Lazy<List<CatalogueItem>>(trash);
        var finalTypes = new Dictionary<string,TypeChange>(Types,StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < Ops.Count; i++)
        {
            var o = Ops[i];
            TypeChange? FinalChange(string current)
            {
                var final = current;
                foreach (var later in Ops.Skip(i).Where(x => x.Field == "Type" && x.Op == "rename"))
                    if (MetadataValidation.SameChoice(final, later.Old)) final = later.Name;
                return finalTypes.GetValueOrDefault(final);
            }
            // Type operations retain their original ordering; starter-list operations use final rules.
            if (o.Field != "Type")
                foreach (var type in next.PublicationTypes.ToArray())
                    if (FinalChange(type) is TypeChange cfg)
                        next.SetEditorProfile(type, cfg.Editor);
            var edits = new CatalogueEdits(next, rows.Values, () => recycled.Value);
            bool party = Preferences.IsParty(o.Field);
            var change = o.Field switch
            {
                "Genre" => edits.Genre(o.Type,o.Op,o.Old,o.Name,o.Delta),
                "Type" => edits.Choice(o.Field,o.Op,o.Old,o.Name,o.Delta),
                _ when party => edits.Choice(o.Field,o.Op,o.Old,o.Name,o.Delta),
                _ when Guid.TryParseExact(o.Field,"N",out _) => null,
                _ => throw new ArgumentException("Unknown list.")
            };
            if (change != null)
            {
                next = change.Settings;
                foreach (var row in change.Items) { rows[row.Id] = row; changed.Add(row.Id); }
            }
            if (o.Field is "Type" or "Genre" || o.Op is not ("rename" or "remove")) continue;
            bool Update(CatalogueItem w) => CustomList.RenameLinks(w,FinalChange(w.Type)?.Editor ?? next.EditorProfile(w.Type),o.Field,o.Old,o.Name);
            if (recycled.Value.Any(w => Update(w.Clone())))
                throw new InvalidOperationException("Restore recycled records using this entry before changing it.");
            foreach (var row in rows.Values)
            {
                var item = row.Clone();
                if (!Update(item)) continue;
                if (o.Op == "remove") throw new InvalidOperationException("This entry is still in use.");
                rows[item.Id] = item;
                changed.Add(item.Id);
            }
        }
        // IDs are owned by the catalogue, never accepted as edits from the UI.
        foreach (var (id,list) in lists)
        {
            // Starter entries were validated and applied by Choice, including observed values.
            if (Preferences.IsParty(id)) list.Entries = next.StoredChoices(id);
            if (layout.CustomLists.TryGetValue(id,out var original))
                list.EntryIds = new(original.EntryIds);
            else list.EntryIds = new();
            foreach (var op in Ops.Where(o=>o.Field==id))
            {
                if (op.Op is "rename" or "remove") list.RenameIdentity(op.Old,op.Op=="rename"?op.Name:"");
            }
        }
        next.CustomLists = lists;
        next.Profiles = profiles;
        foreach (var (type,cfg) in Types)
        {
            if (cfg.Action is not ("Windows default" or "Manga reader" or "Image gallery"))
                throw new ArgumentException("Invalid opening behavior.");
            next.SetEditorProfile(type,cfg.Editor);
            next.TypeActions[type] = cfg.Action;
            next.SetExternalApp(type,cfg.External);
        }
        CustomList.Validate(next);
        if (Types.Count > 0 || Ops.Count > 0 || JsonSerializer.Serialize(layout.CustomLists) != JsonSerializer.Serialize(lists))
            FieldRule.ValidateRows(rows.Values.Concat(recycled.Value).Select(w=>w.Clone()), next);
        var recycledEdits=new List<CatalogueItem>();
        foreach (var (name,_) in Types)
        {
            var editor = next.TypeEditorProfiles.First(x=>MetadataValidation.SameChoice(x.Key,name)).Value;
            editor.Icon = copy(editor.Icon);
            if (!editor.Rules.Concat(editor.BuiltIns.Values).Any(r=>r.Kind=="Image")) continue;
            foreach (var row in rows.Values.Concat(recycled.Value).Where(w=>MetadataValidation.SameChoice(name,w.Type)))
            {
                var item = row.Clone();
                bool modified = false;
                CustomList.Collect(item, editor, path => {
                    var stored = copy(path);
                    modified |= stored != path;
                    return stored;
                });
                if (modified) { if (rows.ContainsKey(item.Id)) { rows[item.Id] = item; changed.Add(item.Id); } else recycledEdits.Add(item); }
            }
        }
        foreach (var (key,profile) in profiles)
        {
            ArtworkStore.Collect(profile,copy);
            CustomList.Collect(profile.Custom,lists[key.Split(':')[0]].Fields,copy);
        }
        return new(changed.Select(id=>rows[id]).ToList(),next,"Apply settings") {RecycledItems=recycledEdits};
    }
}
