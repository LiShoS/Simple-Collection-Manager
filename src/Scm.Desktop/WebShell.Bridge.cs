using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Microsoft.Win32;
using Scm.Core;

namespace Scm.Desktop;
public sealed partial class WebShell
{
    static string Text(JsonElement d, string k, string fallback = "") => d.ValueKind == JsonValueKind.Object && d.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? fallback : fallback;
    static bool Flag(JsonElement d, string k) => d.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
    static int Number(JsonElement d, string k, int fallback = 0) => d.TryGetProperty(k, out var v) && v.TryGetInt32(out int n) ? n : fallback;
    static T Read<T>(JsonElement d, string k)
        where T : class => d.GetProperty(k).Deserialize<T>(JsonOptions) ?? throw new InvalidDataException("Invalid " + k + ".");
    static void SavePref() => App.Pref.Save(App.SettingsFile);
    CatalogueItem Find(string id) => records.TryGetValue(id, out var w) ? w : throw new InvalidOperationException("This record no longer exists.");
    string? ExtractArchive(string archive, string target)
    {
        using var cancellation = new CancellationTokenSource();
        var cancel = new Button { Content = "Cancel", MinWidth = 100, HorizontalAlignment = HorizontalAlignment.Right };
        var message = new TextBlock { Text = "Verifying and extracting the backup…", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,12) };
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(message);
        panel.Children.Add(new ProgressBar { Height = 6, IsIndeterminate = true, Margin = new Thickness(0,0,0,16) });
        panel.Children.Add(cancel);
        var dialog = new Window
        {
            Owner = this, Title = "Extract backup", WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 430, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Content = panel
        };
        bool finished = false, cancelled = false;
        Exception? error = null;
        void RequestCancel()
        {
            cancellation.Cancel();
            cancel.IsEnabled = false;
            message.Text = "Cancelling and removing temporary files…";
        }
        cancel.Click += (_,_)=>RequestCancel();
        dialog.Closing += (_, e) => { if (!finished) { e.Cancel = true; RequestCancel(); } };
        dialog.Loaded += async (_,_) =>
        {
            try { await Task.Run(()=>BackupService.Extract(archive,target,cancellation.Token)); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { cancelled = true; }
            catch (Exception ex) { error = ex; }
            finally { finished = true; dialog.Close(); }
        };
        dialog.ShowDialog();
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        return cancelled ? null : target;
    }
    async Task<object?> DispatchAsync(string action, JsonElement d)
    {
        // Dialogs stay on the dispatcher; expensive IO runs off it. RPC remains single-flight.
        switch (action)
        {
            case "importPreview":
            {
                pendingImport = null;
                var file = FileDialog("Catalogue files|*.xlsx;*.csv");
                if (file == null) return null;
                var preferences = App.Pref;
                var stamp = new CatalogueStamp(App.Db, preferences);
                var rows = await Task.Run(() =>
                    Exchange.Read(file, preferences.PublicationTypes.FirstOrDefault() ?? "", preferences));
                pendingImport = (stamp, rows);
                return new { count = rows.Count, rows = rows.Take(100).ToArray() };
            }

            case "importCommit":
            {
                if (pendingImport is not { } preview || !preview.Stamp.IsCurrent(App.Db, App.Pref))
                {
                    pendingImport = null;
                    throw new InvalidOperationException("Import preview expired. Preview the file again before importing.");
                }

                var items = preview.Rows.Select(w => w.Clone()).ToList();
                await Task.Run(() =>
                {
                    FieldRule.ValidateRows(items, App.Pref);
                    var next = CatalogueSettings.Clone(App.Pref);
                    foreach (var item in items)
                        App.CollectArtwork(item);
                    // Preserve observed ordering and persist template defaults with imported types.
                    foreach (var type in next.Choices("Type", items).Except(next.PublicationTypes, StringComparer.OrdinalIgnoreCase).ToArray())
                    {
                        next.PublicationTypes.Add(type);
                        next.InitializeType(type);
                    }
                    foreach (var item in items) CatalogueEdits.RegisterChoices(item,next);
                    App.CommitCatalogue(items, next, "Import items", insertOnly: true);
                });
                pendingImport = null;
                return Snapshot();
            }

            case "export":
            {
                var f = SaveDialog("Excel workbook|*.xlsx|CSV file|*.csv", "Catalog.xlsx");
                var db = App.Db;
                if (f != null)
                    await Task.Run(() => Exchange.Write(f, db.All()));
                return f;
            }

            case "backup":
            {
                var f = SaveDialog("SQLite library|*.db", "Library-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".db");
                var db = App.Db;
                if (f != null)
                {
                    App.EnsureBackupDestination(f);
                    await Task.Run(() => db.Backup(f));
                }

                return f;
            }

            case "fullBackup":
            {
                var f = SaveDialog("SCM backup|*.zip", "SCM-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
                if (f != null)
                {
                    var root = App.DataDir;
                    App.Pref.Save(App.SettingsFile);
                    var report = await Task.Run(() => BackupService.Create(root, f));
                    return new
                    {
                        path = f,
                        skippedDamagedArtwork = report.SkippedDamagedArtwork.Count
                    };
                }

                return null;
            }

            case "extractBackup":
            {
                var f = FileDialog("SCM backup|*.zip");
                if (f == null)
                    return null;
                var dlg = new OpenFolderDialog
                {
                    Title = "Choose a folder for a separate restored SCM copy"
                };
                if (dlg.ShowDialog(this) != true)
                    return null;
                var parent = Path.GetFullPath(dlg.FolderName);
                var root = Path.GetFullPath(App.DataDir).TrimEnd(Path.DirectorySeparatorChar);
                if (string.Equals(parent, root, StringComparison.OrdinalIgnoreCase) || parent.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Choose a folder outside the live SCM directory.");
                var target = Path.Combine(parent, "SCM-restored-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
                return ExtractArchive(f, target);
            }

            case "restore":
            {
                var f = FileDialog("SQLite library|*.db;*.bak");
                if (f != null && MessageBox.Show(this, "Replace this profile's catalogue? A safety copy is retained. Media files are unchanged.", "Restore backup", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    await Task.Run(() => App.RestoreCatalogue(f));
                }

                return Snapshot();
            }

            case "searchLibraries":
            {
                var query = Text(d, "query");
                var root = App.DataDir;
                return await Task.Run(() => Library.SearchLibraries(root, query));
            }

            case "paths":
            {
                var items = records.Values.ToArray();
                var root = App.Pref.Root;
                return await Task.Run(() => ReviewTools.BrokenPaths(items, root));
            }

            case "duplicates":
            {
                var items = records.Values.ToArray();
                return await Task.Run(() => ReviewTools.Duplicates(items));
            }

            case "repairArtwork":
            {
                var reference = Text(d, "reference");
                var original = FileDialog("Original image|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.avif;*.ico");
                if (original == null)
                    return false;
                var root = App.DataDir;
                await Task.Run(() => ArtworkStore.Repair(root, reference, original));
                return true;
            }

            case "storageStats":
            {
                var db = App.Db;
                var root = App.DataDir;
                return await Task.Run(() => new { history = db.HistoryStats(), database = db.DatabaseStats(), artwork = StorageReview.Scan(root) });
            }

            case "compactDatabase":
            {
                var db = App.Db;
                return await Task.Run(() => db.Compact());
            }

            case "trimHistory":
            {
                var db = App.Db;
                var keep = Number(d, "keep", -1);
                var remove = Flag(d, "removeAbandoned");
                return await Task.Run(() => db.TrimHistory(keep, remove));
            }

            case "history":
            {
                var id = Text(d, "workId");
                var before = d.TryGetProperty("before", out var seq) && seq.TryGetInt64(out long n) ? Math.Max(0, n) : 0;
                var db = App.Db;
                return await Task.Run(() => db.HistorySummaries(101, before, id));
            }

            case "historyDetail":
            {
                var entry = d.GetProperty("entry").GetInt64();
                var workId = Text(d, "workId");
                var offset = Number(d, "offset");
                var db = App.Db;
                return await Task.Run(() => db.ReadHistoryDetails(entry, workId, offset));
            }

            case "batchCreate":
            case "saveWork":
            case "delete":
            case "flag":
            case "preferences":
            case "choice":
            case "genreChoice":
            case "customListEntry":
            case "party":
            case "bulk":
            case "recover":
            case "undo":
            case "redo":
            case "trash":
            {
                var result = await Task.Run(() => DispatchData(action, d));
                if (action == "preferences")
                    App.Theme();
                return action == "trash" ? result : Snapshot(operationApplied: result is bool changed ? changed : null);
            }

            case "applySettings":
                await Task.Run(() => ApplySettings(d));
                App.Theme();
                if (Flag(d,"resetWindows"))
                {
                    (parentShell ?? this).LoadWindow();
                    if (parentShell != null && popup is JsonElement descriptor) ConfigurePopup(descriptor);
                }
                return Snapshot(false);

            case "manageProfile":
            {
                var name = Text(d, "name").Trim();
                if (Text(d, "op") != "delete")
                    ProfileName.Validate(name);
                var before = App.ActiveProfile;
                if (Text(d, "source") == before) (parentShell ?? this).SaveWindow();
                await Task.Run(() => App.ManageProfile(Text(d, "source"), Text(d, "op"), name));
                if (before != App.ActiveProfile)
                {
                    reader = null;
                    pendingImport = null;
                    App.Theme();
                    if (parentShell == null) LoadWindow();
                }
                return Snapshot(false);
            }

            case "openLink":
            {
                var link = Text(d, "link");
                if (!FieldRule.WebLink(link))
                    throw new ArgumentException("Use an HTTP or HTTPS link.");
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(new Uri(link).AbsoluteUri) { UseShellExecute = true });
                return null;
            }

            case "switchProfile":
                reader = null;
                SetReaderFullscreen(false);
                if (parentShell == null)
                    SaveWindow();
                else
                    parentShell.SaveWindow();
                await Task.Run(() =>
                {
                    bool create = Flag(d, "create");
                    var template = TemplateStore.Load(App.DataDir).Single(t => t.Name == Text(d, "template", "General"));
                    var initial = create ? template.Create(Text(d, "singular", template.Singular), Text(d, "plural", template.Plural)) : null;
                    App.SwitchProfile(Text(d, "name").Trim(), create, initial);
                });
                App.Theme();
                pendingImport = null;
                if (parentShell == null)
                    LoadWindow();
                return Snapshot();
            default:
                return Dispatch(action, d);
        }
    }

    object? Dispatch(string action, JsonElement d)
    {
        switch (action)
        {
            case "state":
                return Snapshot(false);
            case "ready":
                webReady = true;
                initialized.TrySetResult(true);
                if (parentShell == null)
                {
                    Title = "Simple Collection Manager";
                    return new
                    {
                        startupPending
                    };
                }

                return null;
            case "popup":
                OpenPopup(d);
                return null;
            case "popupTitle":
                if (parentShell != null)
                    Title = Text(d, "title");
                return null;
            case "popupFit":
                FitNativePopup(d);
                return null;
            case "popupNavigate":
                if (parentShell != null)
                    popupNavigation = d.Clone();
                return null;
            case "popupTestPassed":
            {
                if (parentShell?.test != true)
                    return null;
                parentShell.popupReadyMilliseconds = parentShell.popupClock?.ElapsedMilliseconds ?? 0;
                SynchronizeBrowserBounds();
                var ownHandle = new WindowInteropHelper(this).Handle;
                var ownerHandle = new WindowInteropHelper(parentShell).Handle;
                var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(view);
                double ratio = d.TryGetProperty("devicePixelRatio", out var ratioValue) && ratioValue.TryGetDouble(out var reportedRatio) ? reportedRatio : 0;
                int vw = Number(d, "viewportWidth"), vh = Number(d, "viewportHeight");
                int mw = Number(d, "modalWidth"), mh = Number(d, "modalHeight");
                int mx = Number(d, "modalLeft", int.MaxValue), my = Number(d, "modalTop", int.MaxValue);
                double nativeWidth = view.ActualWidth * dpi.DpiScaleX, nativeHeight = view.ActualHeight * dpi.DpiScaleY;
                bool independent = IsVisible && ownHandle != IntPtr.Zero && ownerHandle != IntPtr.Zero && ownHandle != ownerHandle && ResizeMode == ResizeMode.CanResize;
                bool browserFits = vw > 0 && vh > 0 && Math.Abs(mw - vw) <= 2 && Math.Abs(mh - vh) <= 2 && Math.Abs((double)mx) <= 2 && Math.Abs((double)my) <= 2;
                bool hostFits = double.IsFinite(ratio) && ratio > 0 && nativeWidth > 0 && nativeHeight > 0 && Math.Abs(nativeWidth - vw * ratio) <= Math.Max(4, 2 * ratio) && Math.Abs(nativeHeight - vh * ratio) <= Math.Max(4, 2 * ratio);
                var hostRectOk = GetClientRect(ownHandle, out var hostRect);
                var childRectOk = GetClientRect(view.Handle, out var childRect);
                int hostW = hostRect.Right - hostRect.Left, hostH = hostRect.Bottom - hostRect.Top;
                int childW = childRect.Right - childRect.Left, childH = childRect.Bottom - childRect.Top;
                bool hwndFits = hostRectOk && childRectOk && hostW > 0 && hostH > 0 && childW > 0 && childH > 0 && Math.Abs(hostW - childW) <= 4 && Math.Abs(hostH - childH) <= 4 && Math.Abs(childW - nativeWidth) <= 4 && Math.Abs(childH - nativeHeight) <= 4;
                var contentFits = Flag(d, "contentFits");
                bool captionClear = (GetWindowLong(ownHandle,-16) & 0x000B0000) == 0;
                popupTestPassed = independent && browserFits && hostFits && hwndFits && contentFits && captionClear;
                popupTestDetail = $"captionClear={captionClear}; independent={independent}; browserFits={browserFits}; hostFits={hostFits}; hwndFits={hwndFits}; contentFits={contentFits}; viewport={vw}x{vh} CSS px; modal={mw}x{mh} at {mx},{my}; DPR={ratio:F3}; WPF={view.ActualWidth:F2}x{view.ActualHeight:F2} DIP; DPI scale={dpi.DpiScaleX:F3},{dpi.DpiScaleY:F3}; native={nativeWidth:F1}x{nativeHeight:F1} px; window client={hostW}x{hostH}; WebView HWND={childW}x{childH}";
                return new
                {
                    ok = popupTestPassed,
                    detail = popupTestDetail
                };
            }

            case "popupClose":
                if (parentShell != null)
                {
                    if (parentShell.test && d.ValueKind == JsonValueKind.Object && d.TryGetProperty("testError", out var testError))
                    {
                        popupTestPassed = false;
                        popupTestDetail = testError.GetString() ?? popupTestDetail;
                    }

                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!closed)
                        {
                            SetReaderFullscreen(false);
                            SavePopupPlacement();
                            CancelPopupRequests();
                            Hide();
                        }
                    }));
                }

                return null;
            case "testResult":
            {
                var report = Text(d, "report");
                var passed = Flag(d, "passed");
                if (test)
                    Dispatcher.BeginInvoke(new Action(() => App.CompleteWebTest(report, passed)));
                return null;
            }

            case "newWork":
                return new CatalogueItem { Type = App.Pref.PublicationTypes.FirstOrDefault() ?? "" };
            case "choosePath":
                return ChoosePath(Text(d, "kind"), Flag(d, "absolute"));
            case "open":
                return OpenAssigned(d);
            case "readerClose":
                reader = null;
                SetReaderFullscreen(false);
                return null;
            case "readerFull":
                if (reader != null)
                    SetReaderFullscreen(Flag(d, "full"));
                return null;
            case "importCancel":
                pendingImport = null;
                return null;
            case "cssFile":
                if (!File.Exists(CustomFile))
                    File.WriteAllText(CustomFile, "/* Optional appearance overrides. Reload in Settings after saving. */\n:root {\n  /* --radius: 8px; */\n}\n", Encoding.UTF8);
                Process.Start(new ProcessStartInfo { FileName = "notepad.exe", UseShellExecute = true, Arguments = "\"" + CustomFile + "\"" });
                return CustomFile;
            default:
                throw new InvalidOperationException("Unsupported action.");
        }
    }
}
