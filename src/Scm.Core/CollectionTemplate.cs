namespace Scm.Core;

/// <summary>Starter choices only. Once created, a library owns its types, fields and opening actions.</summary>
public sealed record CollectionTemplate(string Name, string Singular, string Plural, string[] Types,
    string[] Fields, string Action = "Windows default")
{
    public static IReadOnlyList<CollectionTemplate> All { get; } =
    [
        new("General", "Item", "Items", [.. new Preferences().PublicationTypes], []),
        new("Empty", "Item", "Items", [], []),
        new("Games", "Game", "Games",
            ["RPG", "Action", "Adventure", "Strategy", "Simulation", "Puzzle", "Shooter", "Platformer", "Racing", "Sports", "Other"],
            ["Platform"]),
        new("Music", "Album", "Albums",
            ["Studio", "Live", "EP", "Single", "Compilation", "Soundtrack", "Other"],
            ["Track count", "Duration", "Format"]),
        new("Manga", "Manga", "Manga",
            ["Series", "Volume", "Chapter", "One-shot", "Anthology", "Other"],
            ["Author", "Volume number", "Page count"], "Manga reader"),
        new("Books", "Book", "Books",
            ["Novel", "Short stories", "Nonfiction", "Reference", "Textbook", "Audiobook", "Other"],
            ["Author", "ISBN", "Page count", "Format"]),
        new("Comics", "Comic", "Comics",
            ["Issue", "Volume", "Graphic novel", "Collection", "One-shot", "Other"],
            ["Writer", "Issue number", "Page count"], "Image gallery"),
        new("Movies", "Movie", "Movies",
            ["Feature", "Short", "Documentary", "Animation", "Concert", "Other"],
            ["Director", "Duration", "Resolution"]),
        new("TV shows", "Show", "Shows",
            ["Series", "Miniseries", "Season", "Episode", "Special", "Other"],
            ["Season number", "Episode number", "Duration", "Resolution"]),
        new("Photos", "Photo", "Photos",
            ["Family", "Friends", "Travel", "Celebrations", "Pets", "Everyday", "Portrait", "Landscape", "Other"],
            ["Camera", "Resolution"], "Image gallery")
    ];

    public static CollectionTemplate Find(string name) =>
        All.FirstOrDefault(t => t.Name == name) ?? throw new ArgumentException("Choose a collection template.");

    public static string ListId(string template,string name) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("SCM:"+template+":"+name))[..16]).ToLowerInvariant();
    static bool IsMultiProfileField(string name) => name is "Author" or "Writer" or "Colorist" or "Director" or "Cast" or "People" or "Photographer" or "Platform" or "Composer" or "Performer" or "Narrator" or "Translator" or "Producer";
    public static void ApplyDefaults(Preferences p,string template)
    {
        p.CardFields = template switch {
            "Music" => ["Title","Creator","Year","Rating","Favorite"],
            "Books" => ["Title","@field:author","Year","Rating","Favorite"],
            "Movies" => ["Title","Year","@field:director","Rating","Favorite"],
            "TV shows" => ["Title","Type","Year","Rating","Favorite"],
            "Photos" => ["Title","@field:date taken","@field:location","Favorite"],
            "Games" => ["Title","Type","@field:platform","Rating","Favorite"],
            "Manga" => ["Title","Type","@field:volume number","Rating","Favorite"],
            "Comics" => ["Title","Type","@field:issue number","Rating","Favorite"],
            _ => p.CardFields
        };
        if(template=="Music") {p.FitCoverHeight=false;p.CardWidth=180;p.GalleryShape="Square";}
        if(template=="Photos"){p.CardWidth=196;p.GalleryShape="Landscape";p.FitCoverHeight=false;}
        if(template is "Books" or "Manga" or "Comics")p.CardWidth=150;
        foreach(var (id,list) in p.CustomLists.Where(x=>!Preferences.IsParty(x.Key)))
            if(p.TypeEditorProfiles.Values.Any(e=>e.Rules.Any(r=>r.Source==id)) && !p.SidebarCategories.Contains(id))
                p.SidebarCategories.Add(id);
        var genres=template switch {
            "Music"=>new[]{"Rock","Pop","Jazz","Classical","Electronic","Hip hop","Folk","Soundtrack","Other"},
            "Books"=>new[]{"Fantasy","Science fiction","Mystery","History","Romance","Biography","Other"},
            "Manga" or "Comics"=>new[]{"Adventure","Comedy","Drama","Fantasy","Romance","Science fiction","Slice of life","Other"},
            "Movies" or "TV shows"=>new[]{"Action","Comedy","Drama","Fantasy","Horror","Mystery","Science fiction","Documentary","Other"},
            _=>Array.Empty<string>()
        };
        foreach(var t in p.PublicationTypes) if(p.EditorProfile(t).VisibleFields.Contains("Genre") && genres.Length>0) p.SetGenreChoices(t,genres);
    }

    public Preferences Create(string? singular = null, string? plural = null)
    {
        var p = new Preferences { CollectionTemplateName = Name, PublicationTypes = [.. Types] };
        p.SetTerms(singular ?? Singular, plural ?? Plural);
        if (Name == "Empty")
        {
            p.SidebarCategories = ["Type", "Tag"];
            p.SortIndex = 2;
            return p;
        }
        if (Name == "General")
            return p;
        if (Name != "Games")
            p.SidebarCategories.Remove("Developer");
        foreach (var type in Types)
            p.InitializeType(type);
        foreach(var rule in p.TypeEditorProfiles.Values.SelectMany(e=>e.Rules).Where(r=>r.UsesList).DistinctBy(r=>r.Source))
            if(!p.CustomLists.ContainsKey(rule.Source))
                p.CustomLists[rule.Source]=new CustomList{Name=rule.Name switch {"People"=>"People","Cast"=>"Cast","Author"=>"Authors","Writer"=>"Writers","Platform"=>"Platforms",_=>rule.Name+"s"}};
        ApplyDefaults(p,Name);
        return p;
    }

    public TypeEditorProfile Editor(string type)
    {
        if (Name == "Empty") return new();
        if (Name == "General") return Preferences.DefaultEditorProfile(type);
        string[] visible = Name switch
        {
            "Photos" => ["Collection", "Notes"],
            "Games" => ["Developer", "Circle", "Date", "Engine", "Collection", "Franchise", "Notes"],
            "Music" => ["Creator", "Date", "Genre", "Collection", "Notes"],
            "Movies" or "TV shows" => ["Date", "Genre", "Collection", "Franchise", "Notes"],
            "Books" => ["Circle", "Date", "Genre", "Collection", "Franchise", "Notes"],
            _ => ["Creator", "Circle", "Date", "Genre", "Collection", "Franchise", "Notes"]
        };
        string[] fields = Name switch
        {
            "Photos" => ["Date taken", "People", "Location", "Photographer", .. type switch
            {
                "Family" or "Friends" or "Celebrations" => new[] { "Occasion" },
                "Travel" or "Landscape" => ["Trip", "Country"],
                "Pets" => ["Pet name"],
                "Portrait" => ["Subject", "Lens"],
                _ => Array.Empty<string>()
            }, "Camera", "Resolution"],
            "Games" => ["Platform", "Store", "Play time", "Play status", "Completion date", .. type switch
            {
                "RPG" => new[] { "Character", "Level" },
                "Racing" => ["Vehicle"],
                "Sports" => ["Sport", "Season"],
                "Puzzle" => ["Difficulty"],
                _ => ["Players"]
            }],
            "Music" => ["Label", "Format", "Duration", "Disc count", .. (type == "Single" ? Array.Empty<string>() : ["Track count"]),
                .. type switch
                {
                    "Live" => new[] { "Venue", "Recorded on" },
                    "Soundtrack" => ["Composer", "Source title"],
                    "Compilation" => ["Curator"],
                    _ => ["Producer"]
                }],
            "Books" when type == "Audiobook" => ["Author", "Narrator", "Duration", "Language", "Format"],
            "Books" => ["Author", "ISBN", "Language", "Page count", "Format", "Reading status", "Reading progress", "Series number",
                .. (type is "Reference" or "Textbook" or "Nonfiction" ? new[] { "Subject", "Edition number" } : ["Translator"])],
            "Manga" when type == "Series" => ["Author", "Volume count", "Completed", "Reading progress"],
            "Manga" when type == "Chapter" => ["Author", "Volume number", "Chapter number", "Page count"],
            "Manga" when type == "Volume" => ["Author", "Volume number", "ISBN", "Page count", "Reading progress"],
            "Manga" => ["Author", "Page count", "Language"],
            "Comics" => ["Writer", type == "Issue" ? "Issue number" : "ISBN", "Page count", "Colorist"],
            "Movies" => ["Director", "Duration", "Language", "Resolution", "Watch status",
                type switch { "Concert" => "Performer", "Documentary" => "Subject", "Animation" => "Studio", _ => "Cast" }],
            "TV shows" when type is "Series" or "Miniseries" => ["Network", "Season count", "Episode count", "Completed", "Viewing progress"],
            "TV shows" when type == "Season" => ["Network", "Season number", "Episode count"],
            "TV shows" => ["Season number", "Episode number", "Director", "Duration", "Resolution", "Watch status"],
            _ => Fields
        };
        static string Kind(string f) => f switch
        {
            "Recorded on" or "Date taken" or "Completion date" => "Date",
            "Duration" or "Play time" => "Duration",
            "Reading progress" or "Viewing progress" => "Progress",
            "Completed" => "Checkbox",
            "Players" or "Level" or "Play time (hours)" => "Number",
            _ when f.EndsWith(" count") || f.EndsWith(" number") => "Number",
            _ => "Caption"
        };
        return new()
        {
            VisibleFields = [.. visible],
            RemovedFields = Preferences.OptionalEditorFields.Select(f => f.Key).Except(visible).ToList(),
            ExtraFields = [.. fields],
            Rules = fields.Select(f => IsMultiProfileField(f) ? new FieldRule(f,"MultiCustomList",[]){Source=ListId(Name,f)} :
                f is "Play status" or "Watch status" or "Reading status" ? new FieldRule(f,"List", f=="Play status"?["Not played","Playing","Completed","Paused","Dropped"]:f=="Watch status"?["Not watched","Watching","Watched","Dropped"]:["Not read","Reading","Read","Paused","Dropped"]) :
                new FieldRule(f, Kind(f), [])).ToList()
        };
    }
}
