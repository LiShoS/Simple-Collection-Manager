using System.Text.Json;

namespace Scm.Core;

public sealed partial class Preferences
{
    static readonly JsonSerializerOptions LayoutJson = new() { WriteIndented = true, AllowDuplicateProperties = false };
    static readonly HashSet<string> LayoutProperties = typeof(LayoutSettings).GetProperties()
        .Select(property => property.Name).ToHashSet(StringComparer.Ordinal);

    static Preferences ReadSettings(string path) => ParseSettings(File.ReadAllText(path));
    internal static Preferences ParseSettings(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("SettingsVersion", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int v) || v != CurrentSettingsVersion)
            throw new InvalidDataException("Unsupported settings version. Start with current SCM data.");
        var keys = document.RootElement.EnumerateObject().Select(property => property.Name).ToArray();
        if (keys.Length != LayoutProperties.Count || !LayoutProperties.SetEquals(keys))
            throw new InvalidDataException("Invalid or incomplete layout file.");
        var p = JsonSerializer.Deserialize<Preferences>(json, LayoutJson) ?? throw new InvalidDataException("Empty settings file.");
        try { p.SetTerms(p.ItemSingular, p.ItemTypeLabel ?? ""); }
        catch (ArgumentException ex) { throw new InvalidDataException("Invalid collection terminology.", ex); }

        try { ValidateShortcuts(p.Shortcuts); }
        catch (ArgumentException ex) { throw new InvalidDataException("Invalid keyboard shortcuts.", ex); }
        if (p.GalleryShape is not ("Portrait" or "Square" or "Landscape") || p.SavedViews == null || p.CardFields == null || p.LayoutPresets == null || p.SidebarCategories == null || p.CollapsedCategories == null || p.ColumnOrder == null || p.ColumnWidths == null || p.Root == null)
            throw new InvalidDataException("Invalid layout settings.");
        p.PopupWindows = (p.PopupWindows ?? new()).Where(x => x.Value != null && x.Value.IsValid).ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        return p;
    }

    public static Preferences Load(string path)
    {
        if (!File.Exists(path) && !File.Exists(path + ".bak"))
            return new();
        try
        {
            return ReadSettings(path);
        }
        catch (Exception ex)when (ex is JsonException or InvalidDataException or FileNotFoundException)
        {
            if (!File.Exists(path + ".bak"))
                throw new InvalidDataException("Settings are damaged and no recovery copy is available: " + path, ex);
            var recovered = ReadSettings(path + ".bak");
            if (File.Exists(path))
                File.Copy(path, path + ".corrupt-" + Guid.NewGuid().ToString("N"));
            var stage = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(path + ".bak", stage);
                File.Move(stage, path, true);
            }
            finally
            {
                if (File.Exists(stage))
                    File.Delete(stage);
            }

            return recovered;
        }
    }

    public void Save(string path)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize<LayoutSettings>(stream, this, LayoutJson);
                stream.Flush(true);
            }
            ReadSettings(temp);
            if (File.Exists(path))
                File.Replace(temp, path, path + ".bak");
            else
                File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }
}
