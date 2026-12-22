using System.Text.RegularExpressions;

namespace Scm.Core;

/// <summary>One Windows-safe profile naming rule for opening, editing, backups and recovery.</summary>
public static class ProfileName
{
    const string InvalidWindowsCharacters = "<>:\"/\\|?*";

    public static bool IsValid(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 60 || name != name.Trim() || name.EndsWith('.'))
            return false;
        if (name.Any(c => char.IsControl(c) || InvalidWindowsCharacters.Contains(c)))
            return false;
        return !Regex.IsMatch(name.Split('.')[0], @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public static void Validate(string name)
    {
        if (!IsValid(name))
            throw new ArgumentException("Enter a valid library name (1–60 characters, no reserved Windows file names).");
    }
}
