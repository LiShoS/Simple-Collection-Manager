using System.Text.Json;

namespace Scm.Core;

// Only these properties are persisted to Settings.json. Catalogue data lives in SQLite.
public abstract class LayoutSettings
{
    public const int CurrentSettingsVersion = 7;
    public int SettingsVersion { get; set; } = CurrentSettingsVersion;
    public static Dictionary<string,string> DefaultShortcuts() => new()
    {
        ["Search"]="Ctrl+K", ["New"]="Ctrl+N", ["Edit"]="Ctrl+E",
        ["Undo"]="Ctrl+Z", ["Redo"]="Ctrl+Y", ["Settings"]="Ctrl+,"
    };
    public Dictionary<string,string> Shortcuts { get; set; } = DefaultShortcuts();
    public static void ValidateShortcuts(Dictionary<string,string> shortcuts)
    {
        if (shortcuts == null || !DefaultShortcuts().Keys.ToHashSet().SetEquals(shortcuts.Keys) ||
            shortcuts.Values.Any(v=>v==null || (v!="" && !System.Text.RegularExpressions.Regex.IsMatch(v,@"^Ctrl\+(?:Shift\+)?[A-Z,]$"))) ||
            shortcuts.Values.Where(v=>v!="").Distinct().Count()!=shortcuts.Values.Count(v=>v!=""))
            throw new ArgumentException("Choose unique Ctrl or Ctrl+Shift shortcuts.");
    }
    public bool ContinuousScroll { get; set; }
    public bool FitCoverHeight { get; set; } = true;
    public string GalleryShape { get; set; } = "Portrait";
    public int CardWidth { get; set; } = 156;
    public List<string> CardFields { get; set; } = new()
    {
        "Title",
        "Type",
        "Year",
        "Rating",
        "Favorite"
    };
    public Dictionary<string, JsonElement> SavedViews { get; set; } = new();
    public Dictionary<string, JsonElement> LayoutPresets { get; set; } = new();
    public string Root { get; set; } = "";
    public bool Dark { get; set; } = true;
    public string ItemTypeLabel { get; set; } = "Items";
    public string ItemSingular { get; set; } = "Item";

    public void SetTerms(string singular, string plural)
    {
        static string Term(string? value)
        {
            var term = value?.Trim() ?? "";
            if (term.Length is < 1 or > 40 || term.Any(char.IsControl))
                throw new ArgumentException("Enter singular and plural names of 1–40 characters each.");
            return term;
        }
        var one = Term(singular);
        ItemTypeLabel = Term(plural);
        ItemSingular = one;
    }

    public string AccentColor { get; set; } = "";
    public int CornerRadius { get; set; } = 8;
    public string Density { get; set; } = "Comfortable";

    public static bool ValidAccent(string value) => value == "" || System.Text.RegularExpressions.Regex.IsMatch(value, @"^#[0-9a-fA-F]{6}$");
    public bool Gallery { get; set; } = true;
    public List<string> CollapsedCategories { get; set; } = new();
    public string GroupBy { get; set; } = "None";
    public string CustomSort { get; set; } = "";
    public int SortIndex { get; set; }
    public bool AdvancedFilters { get; set; }
    public double WindowWidth { get; set; } = 1420;
    public double WindowHeight { get; set; } = 870;
    public bool AutomaticWindowSize { get; set; } = true;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public bool Maximized { get; set; }
    public Dictionary<string, PopupPlacement> PopupWindows { get; set; } = new(StringComparer.Ordinal);
    public double SidebarWidth { get; set; } = 190;
    public double DetailsWidth { get; set; } = 300;
    public string TableSortProperty { get; set; } = "";
    public bool TableSortDescending { get; set; }
    public Dictionary<string, int> ColumnOrder { get; set; } = new();
    public Dictionary<string, double> ColumnWidths { get; set; } = new();
    public List<string> SidebarCategories { get; set; } = new()
    {
        "Type",
        "Creator",
        "Developer",
        "Circle",
        "Tag"
    };
}
