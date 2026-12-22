namespace Scm.Core;
public static class Paths
{
    public static string ManagedDataRoot { get; set; } = "";

    public static string Resolve(string root, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "";
        if (ArtworkStore.IsManaged(path))
            return ArtworkStore.Resolve(ManagedDataRoot, path);
        if (System.IO.Path.IsPathFullyQualified(path))
            return System.IO.Path.GetFullPath(path);
        if (string.IsNullOrWhiteSpace(root))
            throw new InvalidOperationException("Set a library root for relative paths.");
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(root, path));
    }

    public static string Store(string root, string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        if (string.IsNullOrWhiteSpace(root))
            return full;
        var rel = System.IO.Path.GetRelativePath(root, full);
        return rel == ".." || rel.StartsWith(".." + System.IO.Path.DirectorySeparatorChar) || System.IO.Path.IsPathRooted(rel) ? full : rel;
    }
}
