using Scm.Core;

internal static class DataLocationTests
{
    public static void Run(string temp, Action<bool, string> check, Action<Action, string> throws)
    {
        var documents = Path.Combine(temp, "Documents");
        var install = Path.Combine(temp, "Application");
        var other = Path.Combine(temp, "Other");
        var prefs = Path.Combine(temp, "LocalAppData", "SCM", "Location.json");
        var defaultLocation = DataLocation.FromParent(documents, install);
        check(defaultLocation.Resolve(install) == Path.Combine(documents, "SCM"), "Documents default creates SCM folder");
        var custom = DataLocation.FromParent(other, install);
        check(custom.Resolve(install) == Path.Combine(other, "SCM"), "custom parent creates SCM folder");
        var portable = DataLocation.FromParent(install + Path.DirectorySeparatorChar, install);
        check(portable.Portable && portable.Resolve(install) == Path.Combine(install, "Data"), "executable parent creates Data folder");
        check(portable.Resolve(other) == Path.Combine(other, "Data"), "portable selection follows executable directory");
        check(!Directory.Exists(documents) && !Directory.Exists(install) && !Directory.Exists(other), "previewing locations does not create folders");
        check(DataLocation.Load(prefs) == null, "fresh user has no remembered data location");
        DataLocation.Prepare(defaultLocation.Resolve(install));
        check(Directory.Exists(defaultLocation.Resolve(install)) && !Directory.EnumerateFileSystemEntries(defaultLocation.Resolve(install)).Any(), "confirmed writable root has no leftover probe");
        var sentinel = Path.Combine(defaultLocation.Resolve(install), "existing.txt");
        File.WriteAllText(sentinel, "keep");
        DataLocation.Prepare(defaultLocation.Resolve(install));
        check(File.ReadAllText(sentinel) == "keep", "selecting existing data root leaves contents unchanged");
        defaultLocation.Save(prefs);
        check(DataLocation.Load(prefs) == defaultLocation, "external storage preference persists exactly");
        custom.Save(prefs);
        check(DataLocation.Load(prefs) == custom && !Directory.Exists(custom.Resolve(install)), "loading location does not silently recreate unavailable storage");
        portable.Save(prefs);
        check(DataLocation.Load(prefs) == portable && DataLocation.Load(prefs)!.Resolve(other) == Path.Combine(other, "Data"), "portable location persists and resolves against current executable");
        check(Directory.GetFiles(Path.GetDirectoryName(prefs)!).Length == 1, "location updates leave no temporary files");
        File.WriteAllText(prefs, "{}");
        throws(() => DataLocation.Load(prefs), "invalid location is rejected rather than silently defaulted");
        throws(() => DataLocation.FromParent("relative", install), "relative data folder rejected");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "SCM"), "occupied");
        throws(() => DataLocation.Prepare(custom.Resolve(install)), "file occupying chosen directory is not overwritten");
        check(File.ReadAllText(Path.Combine(other, "SCM")) == "occupied", "occupied data path remains unchanged");
    }
}
