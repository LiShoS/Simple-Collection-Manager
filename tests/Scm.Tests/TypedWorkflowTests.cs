using Scm.Core;
using System.Text.Json;

static class TypedWorkflowTests
{
    public static void Run(string temp, Action<bool,string> check, Action<Action,string> throws)
    {
        var p=new Preferences();
        var e=p.EditorProfile("Game");
        e.BuiltIns["Date"]=new("Date","Caption",[]);
        p.SetEditorProfile("Game",e);
        var w=new CatalogueItem{PrimaryTitle="Example",Date="Autumn"};
        FieldRule.ValidateRows([w],p);
        e=p.EditorProfile("Game");
        e.BuiltIns.Remove("Date");e.VisibleFields.Remove("Date");e.RemovedFields.Add("Date");
        var batch=new SettingsBatch([],new(){["Game"]=new(e,"Windows default","")},p.CustomLists,p.Profiles);
        var detached=batch.Prepare(p,[w],()=>[],v=>v);
        FieldRule.ValidateRows([w],detached.Settings);
        check(w.Date=="Autumn","BUG-07 removed retyped date preserves non-calendar value");
        e=detached.Settings.EditorProfile("Game");
        e.ExtraFields.Add("Creator");e.Rules.Add(new("Creator","Caption",[]));
        e.Labels["Creator"]="Illustrator";e.BuiltInLabels["Creator"]="Artist name";
        detached.Settings.SetEditorProfile("Game",e);
        check(e.Definitions().Where(f=>f.Key=="Creator").Select(f=>f.Caption).SequenceEqual(["Artist name","Illustrator"]),"BUG-08 independent built-in and custom field labels");
        var root=Directory.CreateDirectory(Path.Combine(temp,"Refinement11")).FullName;
        var image=Path.Combine(root,"sample.webp");
        File.WriteAllBytes(image,Convert.FromBase64String("UklGRh4AAABXRUJQVlA4TBEAAAAvD8AFAAdQ1SKWuf+BiOh/AAA="));
        string Copy(string v)=>ArtworkStore.Copy(root,"",v);
        var settings=detached.Settings;
        e=settings.EditorProfile("Game");
        e.ExtraFields.Add("Artwork");e.Rules.Add(new("Artwork","Caption",[]));
        settings.SetEditorProfile("Game",e);
        w.Custom["Artwork"]=image;
        var db = new Library(Path.Combine(root,"Library.db"), settings);db.SaveMany([w],false,"Fixture",settings);db.Delete(w.Id);
        e.Rules.RemoveAll(r=>r.Name=="Artwork");e.Rules.Add(new("Artwork","Image",[]));
        var retype=new SettingsBatch([],new(){["Game"]=new(e,"Windows default","")},settings.CustomLists,settings.Profiles)
            .Prepare(settings,[],db.Trash,Copy);
        check(retype.Items.Count==0 && retype.RecycledItems.Count==1 && ArtworkStore.IsManaged(retype.RecycledItems[0].Custom["Artwork"]),"BUG-09 managed image prepared for recycled item");
        db.SaveMany(retype.RecycledItems,false,"Retype artwork",retype.Settings,recycledIds:retype.RecycledItems.Select(x=>x.Id).ToHashSet());
        check(db.All().Count==0 && ArtworkStore.IsManaged(db.Trash().Single().Custom["Artwork"]),"BUG-09 retains recycle state while saving image");
        check(db.Undo()&&db.Trash().Single().Custom["Artwork"]==image&&db.Redo()&&ArtworkStore.IsManaged(db.Trash().Single().Custom["Artwork"]),"BUG-09 recycled artwork undo and redo");
        db.Recover([w.Id]);check(ArtworkStore.IsManaged(db.All().Single().Custom["Artwork"]),"BUG-09 recovering item retains managed image");
        var music=TemplateDefinition.From(CollectionTemplate.Find("Music"));
        var copy=(music with {Name="My music"}).Create();
        check(copy.GalleryShape=="Square"&&!copy.FitCoverHeight&&copy.GenreChoices("Studio",[]).Contains("Jazz"),"template copies retain gallery and genres");
        var books=CollectionTemplate.Find("Books").Create();
        var editor=books.EditorProfile("Novel");
        var author=editor.Rules.Single(r=>r.Name=="Author");
        var list=books.CustomLists[author.Source];list.Entries=["A","B"];CustomList.Validate(books);
        var ids=JsonSerializer.Serialize(list.EntryIds.Values.ToArray());
        var book=new CatalogueItem{PrimaryTitle="Book",Type="Novel",Custom=new(){["Author"]=ids}};
        FieldRule.ValidateRows([book],books);
        var renamed=CatalogueSettings.Clone(books);renamed.CustomLists[author.Source].Entries=["C","B"];
        var result=new SettingsBatch([new(author.Source,"rename","A","C",0,"")],new(),renamed.CustomLists,renamed.Profiles)
            .Prepare(books,[book],()=>[],v=>v);
        check(result.Settings.CustomLists[author.Source].EntryIds["C"]==list.EntryIds["A"]&&result.Items.Count==0,"multi-list rename retains stable metadata identity");
        check(FieldRule.DurationSeconds("1:02:03")==3723 && FieldRule.DurationSeconds("1:60")==null,"duration validation");
        throws(()=>new FieldRule("Progress","Progress",[]).ValidateValue("101",books),"progress rejects above 100");
        var changed=new CatalogueEdits(books,[book],()=>[]).Bulk([book],"@custom:Author",ids);
        check(changed.Single().Custom["Author"]==ids,"typed bulk edit accepts valid multi-list values");
    }
}
