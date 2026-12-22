using System.Text.Json.Serialization;

namespace Scm.Core;

// A tag describes this spelling or translation. It is never an item tag or a title itself.
public sealed record AlternativeTitle(
    [property: JsonRequired] string Text,
    [property: JsonRequired] List<string> Tags)
{
    internal static List<AlternativeTitle> Normalize(List<AlternativeTitle>? titles)
    {
        if (titles == null) throw new ArgumentException("Missing alternative titles.");
        if (titles.Count == 0) return titles;

        var result = new List<AlternativeTitle>(titles.Count);
        var byName = new Dictionary<string, (AlternativeTitle Title, HashSet<string> Tags)>(StringComparer.OrdinalIgnoreCase);
        foreach (var title in titles)
        {
            if (string.IsNullOrWhiteSpace(title?.Text) || title.Text.Any(char.IsControl) || title.Tags == null)
                throw new ArgumentException("Enter a single line of text for each alternative title.");
            var text = title.Text.Trim();
            if (!byName.TryGetValue(text, out var entry))
            {
                entry = (new(text, []), new(StringComparer.OrdinalIgnoreCase));
                byName.Add(text, entry);
                result.Add(entry.Title);
            }
            foreach (var tag in title.Tags)
            {
                if (string.IsNullOrWhiteSpace(tag) || tag.Contains(',') || tag.Any(char.IsControl))
                    throw new ArgumentException("Each title tag must be a nonempty label without commas or line breaks.");
                var label = tag.Trim();
                if (entry.Tags.Add(label)) entry.Title.Tags.Add(label);
            }
        }
        return result;
    }
}
