using Scm.Core;

internal static class ProfileNameTests
{
    public static void Run(string temp, Action<bool, string> check, Action<Action, string> throws)
    {
        check(ProfileName.IsValid("Default") && ProfileName.IsValid("Collection 日本語"), "valid profile names including Unicode");
        foreach (var name in new[] { "", ".", "..", "CON", "aux.txt", "name:stream", " leading", "trailing ", "nested/folder", "nested\\folder", new string('a', 61) })
            check(!ProfileName.IsValid(name), "shared profile naming rejects: " + name);
        var root = Path.Combine(temp, "ProfileNameValidation");
        throws(() => ProfileStore.Manage(root, "Default", "CON", "rename", "Other"), "profile management rejects reserved name before touching storage");
        throws(() => ProfileRecovery.Restore(root, "name:stream", "missing.zip"), "recovery rejects invalid profile before touching storage");
        check(!Directory.Exists(root), "invalid profile name leaves storage unchanged");
    }
}
