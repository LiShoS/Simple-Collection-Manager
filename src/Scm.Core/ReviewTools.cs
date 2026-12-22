using System.Text.RegularExpressions;

namespace Scm.Core;
public sealed record DuplicateMatch(string Reason, List<CatalogueItem> Works);
public sealed record PathIssue(CatalogueItem Work, string Field, string Path, string Reason);
public static class ReviewTools
{
    public static List<DuplicateMatch> Duplicates(IEnumerable<CatalogueItem> works)
    {
        var keys = new List<(string Key, CatalogueItem Work)>();
        foreach (var w in works)
        {
            foreach (var id in Regex.Matches(w.RJ + " " + w.RE, @"\b(?:RJ|RE)\d+\b", RegexOptions.IgnoreCase).Cast<Match>())
                keys.Add(("ID: " + id.Value.ToUpperInvariant(), w));
            foreach (var title in w.AllTitles())
                keys.Add(("Title: " + Regex.Replace(title.Normalize().Trim(), @"\s+", " "), w));
        }

        return keys.GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Select(g => new DuplicateMatch(g.Key, g.Select(x => x.Work).DistinctBy(x => x.Id).ToList())).Where(g => g.Works.Count > 1).OrderBy(g => g.Reason).ToList();
    }

    public static List<PathIssue> BrokenPaths(IEnumerable<CatalogueItem> works, string root)
    {
        var issues = new List<PathIssue>();
        foreach (var w in works)
        {
            void Check(string field, string path, bool? folder = null)
            {
                if (string.IsNullOrWhiteSpace(path))
                    return;
                try
                {
                    var resolved = Paths.Resolve(root, path);
                    bool found = folder == true ? Directory.Exists(resolved) : folder == false ? File.Exists(resolved) : File.Exists(resolved) || Directory.Exists(resolved);
                    if (!found)
                        issues.Add(new(w, field, path, "Missing or inaccessible"));
                }
                catch (Exception e)
                {
                    issues.Add(new(w, field, path, e.Message));
                }
            }

            Check("Cover", w.Cover, false);
            foreach (var p in w.Previews)
                Check("Preview", p, false);
            foreach (var e in w.Editions)
            {
                foreach (var target in e.Targets())
                    Check(e.Name + " " + (target.Kind == "Other" ? "file" : target.Kind.ToLowerInvariant()), target.Value, target.Kind == "Folder" ? true : null);
            }
        }

        return issues;
    }
}
