using System.Text.Json;

namespace Scm.Core;
public sealed class CatalogueItem
{
    static readonly System.Reflection.PropertyInfo[] StringFields = typeof(CatalogueItem).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string)).ToArray();
    static readonly System.Reflection.PropertyInfo[] EditionFields = typeof(Edition).GetProperties().Where(f => f.PropertyType == typeof(string)).ToArray();
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string PrimaryTitle { get; set; } = "";
    public List<AlternativeTitle> AlternativeTitles { get; set; } = new();
    public string Creator { get; set; } = "";
    public string Circle { get; set; } = "";
    public string Developer { get; set; } = "";
    public string Collection { get; set; } = "";
    public string Franchise { get; set; } = "";
    public string Date { get; set; } = "";
    public string Type { get; set; } = "Game";
    public List<string> Genres { get; set; } = new();

    public void ChangeType(string type, ISet<string> allowedGenres)
    {
        if (!MetadataValidation.SameChoice(Type, type))
            SetGenres(Genres.Where(allowedGenres.Contains).ToList());
        Type = type;
    }

    public void SetGenres(IEnumerable<string> values)
    {
        Genres = values.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public string Engine { get; set; } = "";
    public string Status { get; set; } = "Missing";
    public string RJ { get; set; } = "";
    public string RE { get; set; } = "";
    public string Cover { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool Favorite { get; set; }
    public bool Bookmark { get; set; }
    public int Rating { get; set; }
    public List<string> Tags { get; set; } = new();
    public List<string> Previews { get; set; } = new();
    public Dictionary<string, string> Custom { get; set; } = new();
    public List<Edition> Editions { get; set; } = new();
    [System.Text.Json.Serialization.JsonIgnore]
    public string Title => !string.IsNullOrWhiteSpace(PrimaryTitle) ? PrimaryTitle : "(Untitled)";

    public IEnumerable<string> AllTitles() => AlternativeTitles.Select(t => t.Text)
        .Prepend(Title).Distinct(StringComparer.OrdinalIgnoreCase);
    public string Year => MetadataValidation.Year(Date);

    public CatalogueItem Clone() => JsonSerializer.Deserialize<CatalogueItem>(JsonSerializer.Serialize(this))!;

    public string SearchText()
    {
        // Match the catalogue search. A parent directory or artwork hash is not a title.
        static string FileLabel(string path) => Path.GetFileName(path.Replace('\\', '/').TrimEnd('/'));
        var fields = new[] { PrimaryTitle, Creator, Circle, Developer, Collection, Franchise, Date,
            Type, Engine, Status, RJ, RE, Notes, ArtworkStore.IsManaged(Cover) ? "" : FileLabel(Cover) };
        return string.Join(" ", fields
            .Concat(AlternativeTitles.SelectMany(t => t.Tags.Prepend(t.Text)))
            .Concat(Genres).Concat(Tags)
            .Concat(Custom.SelectMany(x => new[] { x.Key, x.Value }))
            .Concat(Editions.SelectMany(e => new[] { e.Name, e.Language, e.Version, e.Notes, e.Arguments }
                .Concat(e.Targets().Select(t => FileLabel(t.Value)))))
            .Where(s => !ArtworkStore.IsManaged(s)));
    }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(PrimaryTitle))
            throw new ArgumentException("Enter at least one title.");
        if (!Guid.TryParseExact(Id, "N", out _))
            throw new ArgumentException("Invalid record identifier.");
        if (StringFields.Any(p => p.GetValue(this) == null) || Custom == null || Editions == null)
            throw new ArgumentException("Null metadata fields are invalid.");
        FieldRule.NormalizeKeys(this);
        if (Genres == null || Genres.Any(x => x == null))
            throw new ArgumentException("Invalid genres.");
        SetGenres(Genres);
        AlternativeTitles = AlternativeTitle.Normalize(AlternativeTitles);
        if (Rating < 0 || Rating > 5 || Tags == null || Previews == null || Tags.Any(string.IsNullOrWhiteSpace) || Previews.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Invalid rating, tag or preview metadata.");
        if (Custom.Any(x => x.Value == null) || Editions.Any(x => x == null || x.Media == null || !x.Media.Valid() || EditionFields.Any(p => p.GetValue(x) == null)))
            throw new ArgumentException("Invalid edition or custom metadata.");
        if (Editions.Any(x => string.IsNullOrWhiteSpace(x.Name)))
            throw new ArgumentException("Every edition needs a name.");
    }
}
