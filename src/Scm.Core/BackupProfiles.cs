using System.IO.Compression;
using System.Text.Json;

namespace Scm.Core;
// Required inventory detects profiles missing entirely from the file manifest.
internal static class BackupProfiles
{
    internal static string[] Discover(string root)
    {
        var names = ProfileStore.Names(root);
        ValidateNames(names);
        return names;
    }

    private static void ValidateNames(IReadOnlyCollection<string> names)
    {
        if (names.Count == 0 || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count || names.Any(n => !ProfileName.IsValid(n)))
            throw new InvalidDataException("Invalid or duplicate library profile name.");
    }

    internal static void Verify(ZipArchive zip, JsonElement manifest, string[] paths)
    {
        var catalogues = paths.Where(p => p.StartsWith("Profiles/", StringComparison.Ordinal) && p.EndsWith("/Library.db", StringComparison.Ordinal)).Select(p => p.Split('/')[1]).ToArray();
        ValidateNames(catalogues);
        var actual = new HashSet<string>(catalogues, StringComparer.OrdinalIgnoreCase);
        foreach (var name in paths.Where(p => p.StartsWith("Profiles/", StringComparison.Ordinal)).Select(p => p.Split('/')[1]))
        {
            if (!actual.Contains(name))
                throw new InvalidDataException("Missing or invalid profile database for " + name);
        }

        if (!manifest.TryGetProperty("profiles", out var inventory))
            throw new InvalidDataException("Missing backup profile inventory.");
        var expected = inventory.Deserialize<string[]>() ?? throw new InvalidDataException("Invalid profile list.");
        ValidateNames(expected);
        if (!actual.SetEquals(expected))
            throw new InvalidDataException("Incomplete profile backup.");
        var active = zip.GetEntry("ActiveProfile.txt");
        if (active == null)
            return;
        if (active.Length > 1024)
            throw new InvalidDataException("Invalid active profile marker.");
        using var reader = new StreamReader(active.Open());
        var selected = reader.ReadToEnd().Trim();
        if (!actual.Contains(selected))
            throw new InvalidDataException("Missing active profile database for " + selected);
    }
}
