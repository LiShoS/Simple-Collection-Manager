using Scm.Core;
using System.Text.Json;

static class SettingsTests
{
    public static void Run(string temp, Action<bool,string> check, Action<Action,string> throws)
    {
        var root = Directory.CreateDirectory(Path.Combine(temp,"Draft")).FullName;
        var dir = Directory.CreateDirectory(Path.Combine(root,"Profiles","Default")).FullName;
        var image = Path.Combine(temp,"Emblem.webp");
        File.WriteAllBytes(image,Convert.FromBase64String("UklGRh4AAABXRUJQVlA4TBEAAAAvD8AFAAdQ1SKWuf+BiOh/AAA="));
        string Copy(string v) => ArtworkStore.Copy(root,"",v);
        var original = new Preferences();
        original.StoredChoices("Creator").Add("Blue");
        var db = new Library(Path.Combine(dir,"Library.db"), original);
        string id = Guid.NewGuid().ToString("N");
        var editor = original.EditorProfile("Game");
        editor.ExtraFields = ["Studio","Illustration","Biography"];
        editor.Rules = [new("Studio","CustomList",[]) {Source=id},new("Illustration","Image",[]),new("Biography","Text",[])];
        editor.BuiltIns["Creator"] = new("Creator","Caption",[]);
        editor.BuiltIns["Engine"] = new("Engine","CustomList",[]) {Source=id};
        editor.BuiltIns["Date"] = new("Date","Caption",[]);
        editor.BuiltIns["Notes"] = new("Notes","Image",[]);
        var lists = CustomList.Defaults();
        lists[id] = new CustomList {Name="Studios", Entries=["Blue"], Fields=new(){
            ExtraFields=["Logo","Code","Founded"],Rules=[new("Logo","Image",[]),new("Code","Caption",[]),new("Founded","Date",[])]}};
        var profile = new PartyProfile {Custom=new(){["Logo"]=image,["Code"]="ABC",["Founded"]="29/02/2024"}};
        var batch = new SettingsBatch([new(id,"add","","Blue",0,"")],
            new(){["Game"]=new(editor,"Windows default","")},lists,new(){[Preferences.ProfileKey(id,"Blue")]=profile});
        var wire = JsonSerializer.Serialize(batch,new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase});
        var edit = JsonSerializer.Deserialize<SettingsBatch>(wire,new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!
            .Prepare(original,[],db.Trash,Copy);
        var p = edit.Settings;
        check(!original.CustomLists.ContainsKey(id) && p.CustomLists[id].Entries.Single()=="Blue","settings prepared on detached data");
        var logo = p.Profiles.Single().Value.Custom["Logo"];
        check(ArtworkStore.IsManaged(logo) && File.Exists(ArtworkStore.Resolve(root,logo)),"entry image copied into SCM");
        var row = new CatalogueItem{PrimaryTitle="Fixture",Creator="Blue",Date="Autumn",Notes=image,Engine="Blue",
            Custom = new(){["studio"]="Blue",["Illustration"]=image,["Biography"]="Two\nlines"}};
        CustomList.Collect(row,p.EditorProfile("Game"),Copy);
        check(row.Notes==logo && row.Custom["Illustration"]==logo && Directory.GetFiles(Path.Combine(root,"Artwork")).Length==1,
            "custom, built-in and list images share one immutable managed copy");
        db.SaveMany([row],false,"Test settings",p);
        var restored = new Preferences();
        CatalogueSettings.Apply(restored,db.ReadCatalogueSettings()!);
        var saved = db.All().Single();
        check(saved.Date=="Autumn" && restored.EditorProfile("Game").BuiltIns["Date"].Kind=="Caption","retyped date persists as caption");
        var draft = CatalogueSettings.Clone(restored);
        draft.CustomLists[id].Entries=["Azure"];
        draft.Profiles[Preferences.ProfileKey(id,"Azure")] = draft.Profiles[Preferences.ProfileKey(id,"Blue")];
        draft.Profiles.Remove(Preferences.ProfileKey(id,"Blue"));
        var rename = new SettingsBatch([new(id,"rename","Blue","Azure",0,""),new("Creator","rename","Blue","Red",0,"")],new(),draft.CustomLists,draft.Profiles);
        var result = rename.Prepare(restored,[saved],db.Trash,Copy);
        check(restored.CustomLists[id].EntryIds["Blue"]==result.Settings.CustomLists[id].EntryIds["Azure"], "entry identity survives transactional rename");
        check(restored.CustomLists["Creator"].EntryIds["Blue"]==result.Settings.CustomLists["Creator"].EntryIds["Red"], "starter entry identity survives rename");
        var labelled = result.Settings.EditorProfile("Game");
        labelled.Labels["Biography"]="Description";
        labelled.BuiltInLabels["Engine"]="Game studio";
        var labelledSettings = CatalogueSettings.Clone(result.Settings);
        labelledSettings.SetEditorProfile("Game",labelled);
        var labelRound = new Preferences();
        CatalogueSettings.Apply(labelRound,CatalogueSettings.Capture(labelledSettings));
        check(labelRound.EditorProfile("Game").Label("Biography","Biography")=="Description" &&
            labelRound.EditorProfile("Game").ExtraFields.Contains("Biography") &&
            saved.Custom["Biography"]=="Two\nlines", "caption changes preserve stored metadata identity");
        check(labelRound.EditorProfile("Game").Label("Engine","Engine",true)=="Game studio", "built-in caption persists");
        labelled.Labels["Biography"]="Game studio";
        throws(()=>labelledSettings.SetEditorProfile("Game",labelled),"duplicate field captions rejected");
        var shortcuts = Preferences.DefaultShortcuts();
        shortcuts["Edit"]="Ctrl+Shift+E";
        Preferences.ValidateShortcuts(shortcuts);
        shortcuts["New"]="Ctrl+Shift+E";
        throws(()=>Preferences.ValidateShortcuts(shortcuts),"duplicate shortcuts rejected");
        shortcuts["New"]="F2";
        throws(()=>Preferences.ValidateShortcuts(shortcuts),"unsupported shortcut rejected");
        check(saved.Engine=="Blue" && result.Items.Single().Engine=="Azure" && result.Items.Single().Custom["studio"]=="Azure" &&
            result.Items.Single().Creator=="Blue","rename updates both links, ignores matching retyped artist and leaves source detached");
        db.SaveMany(result.Items,false,result.Label,result.Settings);
        using (var wireConfig = JsonDocument.Parse(db.ReadCatalogueSettings()!))
        {
            var stableKey=id+":"+result.Settings.CustomLists[id].EntryIds["Azure"];
            check(wireConfig.RootElement.GetProperty("Profiles").TryGetProperty(stableKey,out _) &&
                !wireConfig.RootElement.GetProperty("Profiles").TryGetProperty(Preferences.ProfileKey(id,"Azure"),out _),
                "catalogue stores entry profile by permanent identity");
        }
        check(db.Undo() && db.All().Single().Engine=="Blue" && db.Redo() && db.All().Single().Engine=="Azure","settings changes and linked records form one undo step");
        // A final schema determines link rewrites, independent of order in the settings UI.
        var caption = result.Settings.EditorProfile("Game");
        caption.BuiltIns["Engine"] = new("Engine","Caption",[]);
        var newNames = CatalogueSettings.Clone(result.Settings);
        newNames.CustomLists[id].Entries = ["Indigo"];
        newNames.Profiles.Clear();
        var unlink = new SettingsBatch([new(id,"rename","Azure","Indigo",0,"")],
            new(){["Game"]=new(caption,"Windows default","")},newNames.CustomLists,newNames.Profiles);
        var unlinked = unlink.Prepare(result.Settings,db.All(),db.Trash,Copy);
        check(unlinked.Items.Single().Engine=="Azure" && unlinked.Items.Single().Custom["studio"]=="Indigo",
            "BUG-02 removing association preserves unrelated metadata");
        var linkedEditor = unlinked.Settings.EditorProfile("Game");
        linkedEditor.BuiltIns["Engine"] = new("Engine","CustomList",[]){Source=id};
        var linkLists = CatalogueSettings.Clone(unlinked.Settings);
        linkLists.CustomLists[id].Entries=["Azure"];
        var link = new SettingsBatch([new(id,"rename","Indigo","Azure",0,"")],
            new(){["Game"]=new(linkedEditor,"Windows default","")},linkLists.CustomLists,linkLists.Profiles);
        var rowToLink=unlinked.Items.Single().Clone();
        rowToLink.Engine="Indigo";
        var linked=link.Prepare(unlinked.Settings,[rowToLink],()=>[],Copy);
        check(linked.Items.Single().Engine=="Azure" && linked.Items.Single().Custom["studio"]=="Azure",
            "BUG-04 adding association and renaming an entry in one apply");
        foreach (var ext in new[]{".csv",".xlsx"})
        {
            var export=Path.Combine(temp,"RetypedDate"+ext);
            Exchange.Write(export,[saved]);
            check(Exchange.Read(export,"Game",p).Single().Date=="Autumn","BUG-01 retyped Date roundtrip "+ext);
            throws(()=>Exchange.Read(export,"Game",new Preferences()),"ordinary Date rejects Autumn "+ext);
        }
        var unicode=CatalogueSettings.Clone(result.Settings);
        unicode.CustomLists[id].Entries=["Straße","Strasse"];
        unicode.Profiles.Clear();
        unicode.Profiles[Preferences.ProfileKey(id,"Straße")]=new(){Custom=new(){["Code"]="First"}};
        unicode.Profiles[Preferences.ProfileKey(id,"Strasse")]=new(){Custom=new(){["Code"]="Second"}};
        CustomList.Validate(unicode);
        var unicodeRound=CatalogueSettings.Clone(unicode);
        check(unicodeRound.Profiles[unicodeRound.ExistingProfileKey(id,"Straße")].Custom["Code"]=="First" &&
            unicodeRound.Profiles[unicodeRound.ExistingProfileKey(id,"Strasse")].Custom["Code"]=="Second",
            "BUG-03 Unicode profiles keep separate identities");
        var invalid = CatalogueSettings.Clone(result.Settings);
        invalid.CustomLists[id].Fields.Rules.Add(new("Nested","CustomList",[]){ Source = "Creator" });
        throws(()=>CustomList.Validate(invalid),"nested lists rejected by core");
        invalid=CatalogueSettings.Clone(result.Settings);
        invalid.Profiles.Single().Value.Custom["Code"]="Two\nlines";
        throws(()=>CustomList.Validate(invalid),"caption rejects multiple lines");
        invalid.Profiles.Single().Value.Custom["Code"]="OK";
        invalid.Profiles.Single().Value.Custom["Founded"]="29/02/2025";
        throws(()=>CustomList.Validate(invalid),"entry dates validated");
        invalid=CatalogueSettings.Clone(result.Settings);
        invalid.CustomLists.Remove(id);
        throws(()=>CustomList.Validate(invalid),"list in use cannot disappear");
        var removal = rename with {Ops=[new(id,"remove","Azure","",0,"")]};
        throws(()=>removal.Prepare(result.Settings,db.All(),db.Trash,Copy),"linked entries protected");
        var bad = db.All().Single();
        bad.Custom["studio"]="Unknown";
        throws(()=>db.Save(bad),"unknown custom list value rejected");
        var recycledRow = db.All().Single().Clone();
        var invalidEditor = result.Settings.EditorProfile("Game");
        invalidEditor.Rules = [new("Studio","Number",[])];
        var retype = new SettingsBatch([],new(){["Game"]=new(invalidEditor,"Windows default","")},result.Settings.CustomLists,result.Settings.Profiles);
        throws(()=>retype.Prepare(result.Settings,[],()=>[recycledRow],Copy),"recycled records validated during schema changes");
        var alternate = Path.Combine(temp,"same.tiff");
        var originalTiff = Path.Combine(temp,"same.tif");
        File.WriteAllBytes(originalTiff,[0x49,0x49,0x2a,0x00,0x08,0x00,0x00,0x00]);
        File.Copy(originalTiff,alternate);
        var separate = Directory.CreateDirectory(Path.Combine(temp,"ArtworkAliases")).FullName;
        var alias = ArtworkStore.Copy(separate,"",originalTiff);
        check(alias==ArtworkStore.Copy(separate,"",alternate),"TIFF aliases deduplicate");
        File.WriteAllText(ArtworkStore.Resolve(separate,alias),"damaged");
        throws(()=>ArtworkStore.Copy(separate,"",alias),"corrupted managed artwork rejected");
        var settingsPath = Path.Combine(dir,"Settings.json");
        result.Settings.Save(settingsPath);
        var before = File.ReadAllBytes(settingsPath);
        var other = ProfileStore.Open(root,"Other",new Preferences());
        var interrupted = SettingsRecovery.Begin(root,dir);
        File.WriteAllText(settingsPath,"interrupted");
        var orphan = Path.Combine(root,"Artwork","orphan.tmp");
        File.WriteAllText(orphan,"orphan");
        var source = Path.Combine(temp,"staged.png");
        File.WriteAllBytes(source,[137,80,78,71,13,10,26,10]);
        var staged = SettingsRecovery.StageArtwork(root,interrupted,"",source);
        check(!File.Exists(ArtworkStore.Resolve(root,staged)), "uncommitted artwork stays private");
        // Even when another profile is the selected startup library, recover the owning profile first.
        ProfileStore.StartupName(root);
        check(File.ReadAllBytes(settingsPath).SequenceEqual(before) && File.Exists(orphan) && !Directory.Exists(Path.Combine(root,".settings-"+interrupted)),
            "global recovery rolls back owning settings and preserves unrelated artwork");
        var committed = SettingsRecovery.Begin(root,dir);
        File.WriteAllText(settingsPath,"committed marker fixture");
        db.SaveMany([],false,"Settings marker",result.Settings,settingsTransaction:committed);
        SettingsRecovery.Recover(root,dir,db);
        check(File.ReadAllText(settingsPath)=="committed marker fixture","committed settings retained on recovery");
        File.WriteAllBytes(settingsPath,before);
        throws(()=>FieldRule.ValidateNames(["Name"," name "]),"duplicate field names rejected consistently");
        File.Delete(image);
        File.Delete(orphan);
        var inventory = StorageReview.Scan(root);
        check(inventory.Files==1 && inventory.UnreferencedFiles==0 && inventory.Missing.Count==0,
            "storage review tracks field artwork after original deletion");
        var preset = new TemplateDefinition("Studio games","Game","Games",["Game"],new(){["Game"]=editor},new(){["Game"]="Windows default"}){CustomLists=lists};
        TemplateStore.Apply(root, [("",preset)]);
        var fresh=TemplateStore.Load(root).Single(t=>t.Name=="Studio games").Create();
        TemplateStore.Apply(root, [("Studio games", null), ("", preset with { Name = "Renamed studio games" })]);
        check(!TemplateStore.Load(root).Any(t=>t.Name=="Studio games") && TemplateStore.Load(root).Any(t=>t.Name=="Renamed studio games"),"explicit template rename removes original");
        check(fresh.CustomLists[id].Fields.ExtraFields.Contains("Logo") && fresh.EditorProfile("Game").BuiltIns["Engine"].Source==id,
            "template roundtrip keeps list schema and references");
    }
}
