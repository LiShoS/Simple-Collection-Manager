using System.Text.Json.Serialization;

namespace Scm.Core;
public sealed class Edition
{
    public string Name { get; set; } = "Original";
    public string Language { get; set; } = "";
    public string Version { get; set; } = "";
    public string Path { get; set; } = "";
    public string Folder { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string Notes { get; set; } = "";
    [JsonRequired]
    public EditionMedia Media { get; set; } = new() { Kinds = ["Other", "Folder"] };

    public IEnumerable<(string Kind, string Value)> Targets()
    {
        if (Media.Kinds.Contains("Other")) yield return ("Other", Path);
        if (Media.Kinds.Contains("Video")) yield return ("Video", Media.Video);
        if (Media.Kinds.Contains("Audio")) yield return ("Audio", Media.Audio);
        if (Media.Kinds.Contains("Image")) yield return ("Image", Media.Image);
        if (Media.Kinds.Contains("Folder")) yield return ("Folder", Folder);
    }

    public Edition Active(string kind = "")
    {
        var files = Targets().Where(t => !string.IsNullOrWhiteSpace(t.Value)).ToList();
        var target = files.FirstOrDefault(t => kind.Length == 0 || t.Kind == kind);
        if (target.Value == null) throw new ArgumentException("Assign a file or folder to this edition first.");
        return new()
        {
            Path = target.Kind == "Folder" ? "" : target.Value,
            Folder = files.FirstOrDefault(t => t.Kind == "Folder").Value ?? "",
            Arguments = target.Kind == "Other" ? Arguments : ""
        };
    }
}

public sealed class EditionMedia
{
    [JsonRequired]
    public List<string> Kinds { get; set; } = [];
    public string Video { get; set; } = "";
    public string Audio { get; set; } = "";
    public string Image { get; set; } = "";
    internal bool Valid() => Video != null && Audio != null && Image != null && Kinds != null &&
        Kinds.Distinct().Count() == Kinds.Count && Kinds.All(k => k is "Folder" or "Video" or "Audio" or "Image" or "Other");
}
