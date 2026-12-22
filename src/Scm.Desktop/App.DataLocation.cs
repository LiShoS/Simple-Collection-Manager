using System.IO;
using Scm.Core;

namespace Scm.Desktop;
public partial class App
{
    // AppContext.BaseDirectory can vary with extraction mode. The executable's directory remains portable.
    static string InstallDir => Environment.ProcessPath is string exe && !string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(exe) ?? AppContext.BaseDirectory : AppContext.BaseDirectory;
    static string TestReport => Path.Combine(InstallDir, "SelfTestResult.txt");
    public static string DataDir { get; private set; } = "";

    static string DocumentsParent()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrWhiteSpace(documents))
            documents = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
        return documents;
    }

    static string LocationFile => Path.Combine(DataLocation.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)), "SCM", DataLocation.PreferenceFileName);

    static DataLocation? SelectDataLocation(out bool remember)
    {
        remember = false;
        string? warning = null;
        try
        {
            var saved = DataLocation.Load(LocationFile);
            if (saved != null)
            {
                var root = Path.Combine(saved.Resolve(InstallDir), DataLocation.CatalogueDirectoryName);
                if (Directory.Exists(root))
                    return saved;
                warning = "The saved data folder is unavailable: " + root + ". Choose a location or cancel to reconnect it.";
            }
        }
        catch (Exception ex)
        {
            warning = "The saved data location could not be read. " + ex.Message;
        }

        var picker = new DataLocationWindow(DocumentsParent(), InstallDir, warning);
        if (picker.ShowDialog() != true)
            return null;
        remember = true;
        return picker.Selection;
    }
}
