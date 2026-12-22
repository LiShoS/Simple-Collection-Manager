using System.Text.Json;

namespace Scm.Core;
// Per-user location preference is kept outside the catalogue, never in the executable directory.
public sealed record DataLocation(string Parent, bool Portable)
{
    public static string CatalogueDirectoryName => $"Catalogues-v{Library.SchemaVersion}";
    public static string PreferenceFileName => $"Location-v{Library.SchemaVersion}.json";
    public static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("Choose a fully qualified folder path.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    public static DataLocation FromParent(string parent, string installDir)
    {
        parent = Normalize(parent);
        return new(parent, string.Equals(parent, Normalize(installDir), StringComparison.OrdinalIgnoreCase));
    }

    public string Resolve(string installDir) => Portable ? Path.Combine(Normalize(installDir), "Data") : Path.Combine(Normalize(Parent), "SCM");
    public static DataLocation? Load(string path)
    {
        if (!File.Exists(path))
            return null;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(nameof(Parent), out var parent) || parent.ValueKind != JsonValueKind.String || !root.TryGetProperty(nameof(Portable), out var portable) || portable.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException("Invalid SCM storage location preference.");
        return new(Normalize(parent.GetString()!), portable.GetBoolean());
    }

    public void Save(string path)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        var stage = Path.Combine(folder, ".location-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(stage, JsonSerializer.Serialize(this));
            File.Move(stage, path, true);
        }
        finally
        {
            if (File.Exists(stage))
                File.Delete(stage);
        }
    }

    // Only called after explicit confirmation in the first-launch window.
    public static void Prepare(string root)
    {
        root = Normalize(root);
        Directory.CreateDirectory(root);
        var probe = Path.Combine(root, ".scm-write-" + Guid.NewGuid().ToString("N") + ".tmp");
        using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.DeleteOnClose);
        stream.WriteByte(0);
    }
}
