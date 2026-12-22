namespace Scm.Core;
public enum MediaKind
{
    Executable,
    Video,
    Viewer,
    Windows
}

public sealed record MediaTarget(string Path, MediaKind Kind);
public static class MediaSelection
{
    static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4",
        ".m4v",
        ".mkv",
        ".webm",
        ".avi",
        ".wmv",
        ".mov",
        ".mpg",
        ".mpeg",
        ".flv",
        ".ts",
        ".m2ts"
    };
    static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".bmp",
        ".gif",
        ".tif",
        ".tiff",
        ".webp",
        ".avif",
        ".ico"
    };
    public static bool IsImage(string path) => Images.Contains(Path.GetExtension(path));
    public static MediaKind Kind(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ? MediaKind.Executable : Videos.Contains(ext) ? MediaKind.Video : ComicArchive.Supports(path) || IsImage(path) || ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) || ext.Equals(".cbz", StringComparison.OrdinalIgnoreCase) ? MediaKind.Viewer : MediaKind.Windows;
    }

    public static string FolderToOpen(string root, Edition edition)
    {
        // An explicitly assigned directory should never silently fall back to its parent.
        var explicitFolder = !string.IsNullOrWhiteSpace(edition.Folder);
        var path = Paths.Resolve(root, explicitFolder ? edition.Folder : edition.Path);
        if (!explicitFolder && !Directory.Exists(path))
            path = Path.GetDirectoryName(path) ?? "";
        if (!Directory.Exists(path))
            throw new DirectoryNotFoundException("Assigned folder not found: " + path);
        return path;
    }

    public static MediaTarget Preferred(string root, Edition edition)
    {
        var assigned = Paths.Resolve(root, edition.Path);
        var folder = Directory.Exists(assigned) ? assigned : Paths.Resolve(root, edition.Folder);
        // Explicit file assignments always win. Never choose an arbitrary executable from multiple candidates.
        if (File.Exists(assigned))
            return new(assigned, Kind(assigned));
        if (!string.IsNullOrWhiteSpace(edition.Path) && !Directory.Exists(assigned))
            throw new FileNotFoundException("Assigned file is missing. Update Files & editions before opening.", assigned);
        if (!Directory.Exists(folder))
            throw new FileNotFoundException("Assigned file or folder not found: " + (assigned.Length > 0 ? assigned : folder));
        var files = Directory.EnumerateFiles(folder).ToArray();
        foreach (var kind in new[]
        {
            MediaKind.Executable,
            MediaKind.Video
        }

        )
        {
            var candidates = files.Where(p => Kind(p) == kind).Take(2).ToArray();
            if (candidates.Length > 1)
                throw new InvalidOperationException("Multiple " + (kind == MediaKind.Executable ? "executables" : "videos") + " found. Assign the intended file in Files & editions.");
            if (candidates.Length == 1)
                return new(candidates[0], kind);
        }

        if (files.Any(IsImage))
            return new(folder, MediaKind.Viewer);
        var archives = files.Where(p => Kind(p) == MediaKind.Viewer).Take(2).ToArray();
        if (archives.Length > 1)
            throw new InvalidOperationException("Multiple archives found. Assign the intended file in Files & editions.");
        return archives.Length == 1 ? new(archives[0], MediaKind.Viewer) : new(folder, MediaKind.Windows);
    }
}
