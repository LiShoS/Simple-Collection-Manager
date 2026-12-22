using System.Windows;
using System.IO;
using Scm.Core;

namespace Scm.Desktop;
public partial class App : Application
{
    Mutex? gate;
    bool webSelfTest;
    string? testRoot;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        webSelfTest = e.Args.Contains("--web-self-test", StringComparer.Ordinal) || e.Args.Contains("--web-self-test-light", StringComparer.Ordinal);
        StartupSplash? splash = null;
        try
        {
            DataLocation? location = null;
            bool rememberLocation = false;
            if (webSelfTest)
            {
                testRoot = Path.Combine(Path.GetTempPath(), "SCM-UI-" + Guid.NewGuid().ToString("N"));
                DataDir = testRoot;
            }
            else
            {
                Theme();
                location = SelectDataLocation(out rememberLocation);
                if (location == null)
                {
                    Shutdown();
                    return;
                }

                var root = location.Resolve(InstallDir);
                if (!Directory.Exists(root)) throw new DirectoryNotFoundException("Reconnect the data folder before starting SCM.");
                DataDir = Directory.CreateDirectory(Path.Combine(root,DataLocation.CatalogueDirectoryName)).FullName;
            }

            splash = new StartupSplash();
            splash.Show();
            await Dispatcher.InvokeAsync(() =>
            {
            }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Paths.ManagedDataRoot = DataDir;
            var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(DataDir.ToUpperInvariant())));
            // Only one process may access a given data directory.
            gate = new Mutex(true, "Local\\SCM-" + key, out var created);
            if (!created)
            {
                splash?.Dismiss();
                MessageBox.Show("This library is already open.");
                Shutdown();
                return;
            }

            if (webSelfTest)
                Directory.CreateDirectory(DataDir);
            else if (!Directory.Exists(DataDir))
                throw new DirectoryNotFoundException("The selected data folder is unavailable. Reconnect it and restart SCM.");
            if (rememberLocation && location != null)
                location.Save(LocationFile);
            var name = "Default";
            Preferences? initial = null;
            Exception? profileError = null;
            try
            {
                var existing = ProfileStore.StartupName(DataDir);
                if (existing != null)
                    name = existing;
                else if (webSelfTest)
                    initial = new Preferences();
                else
                {
                    splash.Hide();
                    var setup = new LibrarySetupWindow();
                    if (setup.ShowDialog() != true)
                    {
                        splash.Dismiss();
                        Shutdown();
                        return;
                    }
                    name = setup.LibraryName;
                    initial = setup.InitialSettings;
                    splash.Show();
                }
            }
            catch (Exception ex)
            {
                profileError = ex;
            }

            bool createRecovery = initial != null;
            string? restoreRecovery = null;
            while (true)
            {
                try
                {
                    if (profileError != null)
                        throw profileError;
                    if (restoreRecovery is string backup)
                    {
                        restoreRecovery = null;
                        ProfileName.Validate(name);
                        splash?.SetStage("Verifying and restoring backup…");
                        var recovered = await Task.Run(() => ProfileRecovery.Restore(DataDir, name, backup));
                        var report = "Catalogue restored.";
                        if (recovered.SafetyCopy is string safety)
                            report += "\nPrevious database: " + safety;
                        if (recovered.UnavailableArtwork > 0)
                            report += "\n" + recovered.UnavailableArtwork + " managed image(s) are missing or damaged. Use Storage maintenance to repair them.";
                        if (recovered.SettingsWarning is string warning)
                            report += "\n" + warning;
                        if (splash != null && splash.IsVisible)
                            MessageBox.Show(splash, report, "SCM recovery");
                        else
                            MessageBox.Show(report, "SCM recovery");
                        splash?.SetStage("Opening restored library…");
                    }

                    await Task.Run(() => SwitchProfile(name, createRecovery, initial));
                    Theme();
                    break;
                }
                catch (Exception ex)
                {
                    if (webSelfTest)
                        throw;
                    DiagnosticLog.Write(DataDir, "Open profile", ex);
                    var recovery = new ProfileRecoveryWindow(name, ex.Message, ProfileNames());
                    if (splash != null && splash.IsVisible)
                        recovery.Owner = splash;
                    if (recovery.ShowDialog() != true)
                    {
                        splash?.Dismiss();
                        Shutdown(1);
                        return;
                    }

                    initial = null;
                    name = recovery.SelectedProfile;
                    createRecovery = recovery.CreateProfile;
                    restoreRecovery = recovery.BackupPath;
                    profileError = null;
                }
            }

            if (webSelfTest)
                PrepareSelfTestFixtures(e.Args.Contains("--web-self-test-light", StringComparer.Ordinal));
            Theme();
            splash?.SetStage("Preparing library interface…");
            var shell = new WebShell(webSelfTest);
            MainWindow = shell;
            await shell.StartWithSplashAsync(splash);
            if (!webSelfTest)
                ShutdownMode = ShutdownMode.OnMainWindowClose;
        }
        catch (Exception ex)
        {
            if (Directory.Exists(DataDir))
                DiagnosticLog.Write(DataDir, "Startup", ex);
            splash?.Dismiss();
            if (webSelfTest)
            {
                File.WriteAllText(TestReport, ex.ToString());
                Shutdown(1);
            }
            else
            {
                MessageBox.Show(ex.Message + "\nOriginal assigned media has not been changed. Keep your SCM data and safety copies.", "Startup failed");
                Shutdown(1);
            }
        }
    }

    internal static void CompleteWebTest(string report, bool passed)
    {
        File.WriteAllText(TestReport, report);
        Current.Shutdown(passed ? 0 : 1);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        gate?.Dispose();
        base.OnExit(e);
        if (testRoot != null)
        {
            try
            {
                Directory.Delete(testRoot, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
