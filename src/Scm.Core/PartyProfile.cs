namespace Scm.Core;

// Portraits and logos serve the sidebar. All entry metadata uses the list's field definitions.
public sealed class PartyProfile
{
    public string SmallLogo { get; set; } = "";
    public string FullLogo { get; set; } = "";
    public string Portrait { get; set; } = "";
    public Dictionary<string, string> Custom { get; set; } = new();
}
