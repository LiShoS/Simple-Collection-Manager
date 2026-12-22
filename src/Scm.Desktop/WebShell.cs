using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Scm.Core;

namespace Scm.Desktop;
// The browser is a presentation layer only. All persistent data and file access stay in C#.
public sealed partial class WebShell : Window
{
    const string Origin = "https://scm.local/";
    const string Home = Origin + "index.html";
    readonly WebView2 view = new();
    readonly bool test;
    JsonElement? popup;
    readonly WebShell? parentShell;
    CoreWebView2Environment? environment;
    WebShell? activePopup, cachedPopup, testedPopup;
    Task<WebShell?>? popupWarmup;
    bool initializationStarted, browserBoundsQueued;
    bool startupPending = true, warmPopupParked;
    readonly TaskCompletionSource<bool> initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    bool allowPopupClose, popupClosePending, manuallyResized;
    bool popupTestPassed, popupOpening;
    string popupTestDetail = "No native popup result received.";
    Stopwatch? popupClock;
    long popupReadyMilliseconds;
    double sizingWidth, sizingHeight;
    JsonElement? popupNavigation;
    string? popupLayoutProfile;
    HwndSource? popupSource;
    readonly Dictionary<string, CatalogueItem> records = new(StringComparer.Ordinal);
    CatalogueStamp? snapshotStamp;
    long snapshotSequence, acknowledgedSnapshot = -1;
    Dictionary<string, string[]>? snapshotChoices;
    object? snapshotTypes;
    (CatalogueStamp Stamp, List<CatalogueItem> Rows)? pendingImport;
    WebReaderSession? reader;
    bool readerFull;
    WindowState previousWindowState;
    WindowStyle previousWindowStyle;
    readonly CancellationTokenSource lifetime = new();
    CancellationTokenSource? popupRequests;
    void CancelPopupRequests()
    {
        var current = popupRequests;
        popupRequests = null;
        if (current != null)
        {
            current.Cancel();
            current.Dispose();
        }
    }

    bool closed, busy, webReady;
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };
    static readonly Dictionary<string, string> Assets = new(StringComparer.Ordinal)
    {
        ["index.html"] = "text/html; charset=utf-8",
        ["dialogs.js"] = "text/javascript; charset=utf-8",
        ["titles.js"] = "text/javascript; charset=utf-8",
        ["item-editor.js"] = "text/javascript; charset=utf-8",
        ["settings.js"] = "text/javascript; charset=utf-8",
        ["library-tools.js"] = "text/javascript; charset=utf-8",
        ["reader.js"] = "text/javascript; charset=utf-8",
        ["catalogue.js"] = "text/javascript; charset=utf-8",
        ["desktop-bridge.js"] = "text/javascript; charset=utf-8",
        ["app.js"] = "text/javascript; charset=utf-8",
        ["catalogue-view.js"] = "text/javascript; charset=utf-8",
        ["catalogue-index.js"] = "text/javascript; charset=utf-8",
        ["theme.css"] = "text/css; charset=utf-8"
    };
    public WebShell(bool selfTest, WebShell? parent = null, JsonElement? descriptor = null)
    {
        test = selfTest;
        parentShell = parent;
        popup = descriptor;
        Icon = new IconBitmapDecoder(new Uri("pack://application:,,,/Web/library.ico", UriKind.Absolute), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.OrderByDescending(frame => frame.PixelWidth).First();
        Title = "Simple Collection Manager — loading";
        MinWidth = 760;
        MinHeight = 520;
        SetResourceReference(StyleProperty, typeof(Window));
        SizeToContent = System.Windows.SizeToContent.Manual;
        HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch;
        VerticalContentAlignment = System.Windows.VerticalAlignment.Stretch;
        view.HorizontalAlignment = HorizontalAlignment.Stretch;
        view.VerticalAlignment = VerticalAlignment.Stretch;
        Content = new Grid
        {
            Children =
            {
                view
            }
        };
        // HwndHost can retain its previous native bounds when a reusable window is resized while hidden.
        view.SizeChanged += (_, _) => QueueBrowserBoundsSync();
        view.IsVisibleChanged += (_, _) => QueueBrowserBoundsSync();
        SizeChanged += (_, _) => QueueBrowserBoundsSync();
        SourceInitialized += (_, _) => HideCaptionIcon();
        view.DefaultBackgroundColor = App.Pref.Dark ? System.Drawing.Color.FromArgb(19, 22, 27) : System.Drawing.Color.FromArgb(244, 246, 248);
        if (parent == null)
            LoadWindow();
        else
        {
            Owner = parent;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            MinWidth = 340;
            MinHeight = 240;
            ResizeMode = ResizeMode.CanResize;
            ConfigurePopup(descriptor!.Value);
        }
        SourceInitialized += (_, _) =>
        {
            popupSource = PresentationSource.FromVisual(this) as HwndSource;
            popupSource?.AddHook(PopupWindowMessage);
        };

        Loaded += async (_, _) => await InitializeAsync();
        Closing += (_, e) =>
        {
            if (busy)
            {
                e.Cancel = true;
                return;
            }

            if (parentShell != null)
            {
                if (!allowPopupClose && webReady && view.CoreWebView2 != null)
                {
                    e.Cancel = true;
                    if (!popupClosePending)
                    {
                        popupClosePending = true;
                        _ = RequestPopupCloseAsync();
                    }
                }
                else if (IsVisible)
                {
                    SetReaderFullscreen(false);
                    SavePopupPlacement();
                }

                return;
            }

            if (!test && !startupPending)
                try
                {
                    SetReaderFullscreen(false);
                    SaveWindow();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Cannot save layout");
                }
        };
        Closed += (_, _) =>
        {
            closed = true;
            initialized.TrySetResult(false);
            if (cachedPopup is { closed: false } spare)
            {
                spare.allowPopupClose = true;
                spare.Close();
            }

            try
            {
                popupSource?.RemoveHook(PopupWindowMessage);
            }
            catch (InvalidOperationException)
            {
            }

            CancelPopupRequests();
            lifetime.Cancel();
            view.Dispose();
            lifetime.Dispose();
        };
    }

    void SynchronizeBrowserBounds()
    {
        if (closed || !IsVisible || !view.IsVisible || view.Handle == IntPtr.Zero)
            return;
        UpdateLayout();
        view.UpdateLayout();
        // This is the supported HwndHost API: it reapplies the layout rectangle to the child
        // HWND and calls WebView2's OnWindowPositionChanged, which updates browser bounds.
        view.UpdateWindowPos();
    }

    void QueueBrowserBoundsSync()
    {
        if (closed || browserBoundsQueued || !IsVisible)
            return;
        browserBoundsQueued = true;
        _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, new Action(() =>
        {
            browserBoundsQueued = false;
            SynchronizeBrowserBounds();
        }));
    }

    void ParkForStartup()
    {
        WindowState = WindowState.Normal;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowActivated = false;
        ShowInTaskbar = false;
        Left = SystemParameters.VirtualScreenLeft - Math.Max(Width, MinWidth) - 200;
        Top = SystemParameters.VirtualScreenTop - Math.Max(Height, MinHeight) - 200;
    }

    public async Task StartWithSplashAsync(StartupSplash? splash)
    {
        if (parentShell != null)
            throw new InvalidOperationException("Only the library window can start the application.");
        var splashShown = splash?.IsVisible == true;
        var desiredState = WindowState;
        try
        {
            ParkForStartup();
            Show();
            var mainParked = MonitorFromWindow(new WindowInteropHelper(this).Handle, 0) == IntPtr.Zero;
            if (!await initialized.Task.WaitAsync(TimeSpan.FromSeconds(45)) || closed)
                throw new InvalidOperationException("The library interface did not initialize. Install or repair Microsoft Edge WebView2 Runtime.");
            splash?.SetStage("Preparing secondary windows…");
            popupWarmup = WarmPopupAsync();
            var warmed = await popupWarmup;
            popupWarmup = null;
            if (closed)
                return;
            FitLibrary(SystemParameters.WorkArea);
            WindowState = desiredState;
            ShowInTaskbar = true;
            ShowActivated = true;
            HideCaptionIcon();
            SynchronizeBrowserBounds();
            QueueBrowserBoundsSync();
            startupPending = false;
            splash?.Dismiss();
            Activate();
            view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { eventName = "startupComplete", splashShown, mainParked, popupParked = warmPopupParked, popupWarmed = warmed != null, mainVisible = MonitorFromWindow(new WindowInteropHelper(this).Handle, 0) != IntPtr.Zero }));
        }
        finally
        {
            splash?.Dismiss();
        }
    }

    async Task<WebShell?> WarmPopupAsync()
    {
        if (closed || parentShell != null)
            return null;
        WebShell? child = null;
        try
        {
            // Warm the HWND outside the desktop; hide it before it can be reused.
            child = new WebShell(false, this, JsonSerializer.SerializeToElement(new { kind = "warm" }));
            cachedPopup = child;
            child.ParkForStartup();
            child.Show();
            warmPopupParked = MonitorFromWindow(new WindowInteropHelper(child).Handle, 0) == IntPtr.Zero;
            if (!await child.initialized.Task.WaitAsync(TimeSpan.FromSeconds(12)) || closed || child.closed)
                throw new InvalidOperationException("Popup initialization failed.");
            child.Hide();
            child.ShowActivated = true;
            return child;
        }
        catch
        {
            if (child != null && !child.closed)
            {
                child.allowPopupClose = true;
                child.Close();
            }

            if (cachedPopup == child)
                cachedPopup = null;
            return null;
        }
    }

    void PreparePopup(JsonElement descriptor, WebReaderSession? session)
    {
        CancelPopupRequests();
        popupRequests = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        popup = descriptor;
        reader = session;
        popupNavigation = null;
        pendingImport = null;
        allowPopupClose = false;
        popupClosePending = false;
        manuallyResized = false;
        popupTestPassed = false;
        popupTestDetail = "No native popup result received.";
        ConfigurePopup(descriptor);
    }

    void OpenPopup(JsonElement descriptor)
    {
        if (parentShell != null || activePopup != null || popupOpening)
            throw new InvalidOperationException("A popup is already open.");
        var copy = descriptor.Clone();
        var kind = Text(copy, "kind");
        if (kind is not ("editor" or "settings" or "party" or "preview" or "reader" or "bulk" or "history" or "newProfile" or "sidebar" or "nativeTest"))
            throw new ArgumentException("Unknown popup.");
        if (kind == "nativeTest" && !test)
            throw new InvalidOperationException("Test unavailable.");
        popupOpening = true;
        popupClock = Stopwatch.StartNew();
        popupReadyMilliseconds = 0;
        Dispatcher.BeginInvoke(new Action(async () =>
        {
            if (closed || activePopup != null)
            {
                popupOpening = false;
                return;
            }

            var beforeProfile = App.ActiveProfile;
            WebShell? child = null;
            try
            {
                if (popupWarmup != null)
                {
                    await popupWarmup;
                    popupWarmup = null;
                }

                if (closed || activePopup != null)
                    return;
                var reused = cachedPopup is { closed: false, webReady: true };
                if (!reused && cachedPopup is { closed: false } stale)
                {
                    stale.allowPopupClose = true;
                    stale.Close();
                    cachedPopup = null;
                }

                child = reused ? cachedPopup! : new WebShell(false, this, copy);
                child.PreparePopup(copy, kind == "reader" ? this.reader : null);
                activePopup = child;
                cachedPopup = child;
                if (reused)
                {
                    var readyChild = child;
                    // ShowDialog starts its nested dispatcher loop after making the HWND visible.
                    // Wait for that layout pass before telling the cached browser to render.
                    _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() =>
                    {
                        if (!readyChild.closed && readyChild.IsVisible && activePopup == readyChild)
                        {
                            try
                            {
                                readyChild.HideCaptionIcon();
                                readyChild.SynchronizeBrowserBounds();
                                readyChild.QueueBrowserBoundsSync();
                                readyChild.view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { eventName = "popupOpen", snapshot = readyChild.Snapshot() }));
                            }
                            catch (Exception ex)
                            {
                                DiagnosticLog.Write(App.DataDir, "Reopen popup", ex);
                                readyChild.popupTestDetail = ex.ToString();
                                readyChild.allowPopupClose = true;
                                readyChild.Close();
                                if (!test && !closed)
                                    MessageBox.Show(this, ex.Message, "Cannot reopen window");
                            }
                        }
                    }));
                }

                child.ShowDialog();
            }
            catch (Exception ex)
            {
                if (child != null)
                {
                    child.popupTestDetail = ex.ToString();
                    if (!child.closed)
                    {
                        child.allowPopupClose = true;
                        child.Close();
                    }
                }

                if (!test && !closed)
                    MessageBox.Show(this, ex.Message, "Cannot open window");
            }
            finally
            {
                popupOpening = false;
                activePopup = null;
                if (kind == "reader")
                    reader = null;
                if (child != null)
                {
                    child.CancelPopupRequests();
                    child.reader = null;
                    child.pendingImport = null;
                    if (child.closed || !child.webReady)
                        cachedPopup = null;
                }

                if (!closed)
                {
                    try
                    {
                        if (beforeProfile != App.ActiveProfile)
                            LoadWindow();
                        if (kind == "nativeTest")
                        {
                            popupTestPassed = child?.popupTestPassed == true && (testedPopup == null || ReferenceEquals(testedPopup, child));
                            testedPopup = child;
                        }

                        view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { eventName = "popupClosed", snapshot = Snapshot(true), navigation = child?.popupNavigation, nativeTest = kind == "nativeTest" ? (bool? )popupTestPassed : null, nativeTestMs = kind == "nativeTest" ? (long? )popupReadyMilliseconds : null, nativeTestDetail = kind == "nativeTest" ? (child?.popupTestDetail ?? "Native popup could not be created.") + (popupTestPassed ? "" : "; host identity/reuse or geometry check failed.") : null }));
                    }
                    catch (Exception ex)
                    {
                        snapshotStamp = null;
                        DiagnosticLog.Write(App.DataDir, "Refresh after popup", ex);
                        if (test)
                            App.CompleteWebTest(ex.ToString(), false);
                        else
                            try
                            {
                                view.CoreWebView2.PostWebMessageAsJson("{\"eventName\":\"popupRefreshFailed\"}");
                            }
                            catch (Exception notifyError)
                            {
                                DiagnosticLog.Write(App.DataDir, "Notify after popup", notifyError);
                                if (!closed)
                                    MessageBox.Show(this, "Reopen SCM to reload the latest catalogue.", "Catalogue refresh failed");
                            }
                    }
                }
            }
        }));
    }

    PopupPlacement MainPlacement()
    {
        var p = App.Pref;
        return new()
        {
            Left = p.WindowLeft ?? double.NaN, Top = p.WindowTop ?? double.NaN,
            Width = p.WindowWidth, Height = p.WindowHeight,
            Automatic = p.AutomaticWindowSize, Maximized = p.Maximized
        };
    }

    void FitLibrary(Rect fallback)
    {
        var saved = MainPlacement();
        var area = saved.IsValid ? SavedWorkArea(saved) : null;
        var target = area ?? fallback;
        ApplyWindowSize("main", target, saved);
        PlaceVisibleTitle(
            area.HasValue ? saved.Left + (saved.Width - Width) / 2 : target.Left + (target.Width - Width) / 2,
            area.HasValue ? saved.Top + (saved.Height - Height) / 2 : target.Top + (target.Height - Height) / 2,
            target);
    }

    void LoadWindow()
    {
        WindowState = WindowState.Normal;
        if (IsLoaded)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            FitLibrary(MonitorWorkArea(new WindowInteropHelper(this).Handle));
        }
        else
        {
            // Before the HWND exists the saved monitor cannot be resolved. Refit after warmup.
            ApplyWindowSize("main", SystemParameters.WorkArea, MainPlacement());
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        WindowState = App.Pref.Maximized ? WindowState.Maximized : WindowState.Normal;
    }

    void SaveWindow()
    {
        var b = RestoreBounds;
        var p = App.Pref;
        if (b.Width > 0 && b.Height > 0 && double.IsFinite(b.Width) && double.IsFinite(b.Height) && double.IsFinite(b.Left) && double.IsFinite(b.Top))
        {
            p.AutomaticWindowSize = !manuallyResized;
            p.WindowWidth = b.Width;
            p.WindowHeight = b.Height;
            p.WindowLeft = b.Left;
            p.WindowTop = b.Top;
        }

        p.Maximized = WindowState == WindowState.Maximized;
        SavePref();
    }

    async Task InitializeAsync()
    {
        if (initializationStarted)
            return;
        initializationStarted = true;
        try
        {
            var options = new CoreWebView2EnvironmentOptions("--disable-background-networking --disable-sync --no-first-run");
            var env = parentShell?.environment ?? await CoreWebView2Environment.CreateAsync(null, Path.Combine(App.DataDir, "WebView"), options);
            if (CoreWebView2Environment.CompareBrowserVersions(env.BrowserVersionString, "131.0.2903.40") < 0)
                throw new InvalidOperationException("Update Microsoft Edge WebView2 Runtime to version 131.0.2903.40 or later.");
            environment = env;
            if (closed)
                return;
            await view.EnsureCoreWebView2Async(env);
            if (closed)
                return;
            var core = view.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.NavigationStarting += (_, e) =>
            {
                if (!string.Equals(e.Uri, Home, StringComparison.Ordinal))
                    e.Cancel = true;
            };
            core.FrameNavigationStarting += (_, e) => e.Cancel = true;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += ResourceRequested;
            view.AllowExternalDrop = true;
            core.WebMessageReceived += (_, e) =>
            {
                if (!string.Equals(e.Source, Home, StringComparison.Ordinal))
                    return;
                string json = e.WebMessageAsJson;
                var files = e.AdditionalObjects?.OfType<CoreWebView2File>().Select(f => f.Path).Take(101).ToArray();
                // Leave the WebView event callback before opening any Windows modal dialog.
                Dispatcher.BeginInvoke(new Action(() => Receive(json, files)));
            };
            core.ProcessFailed += (_, e) =>
            {
                webReady = false;
                initialized.TrySetResult(false);
                var kind = e.ProcessFailedKind;
                if (!closed)
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (test)
                            App.CompleteWebTest("WebView2 process failed: " + kind, false);
                        else if (parentShell != null && parentShell.activePopup != this)
                        {
                            allowPopupClose = true;
                            if (!closed)
                                Close();
                        }
                        else
                            MessageBox.Show(this, "The embedded browser stopped. Restart the application.", "Simple Collection Manager");
                    }));
            };
            SynchronizeBrowserBounds();
            QueueBrowserBoundsSync();
            core.Navigate(Home);
        }
        catch (Exception e)
        {
            DiagnosticLog.Write(App.DataDir, "WebView initialization", e);
            initialized.TrySetResult(false);
            if (test)
            {
                App.CompleteWebTest(e.ToString(), false);
                return;
            }

            if (parentShell?.test == true)
            {
                allowPopupClose = true;
                Close();
                return;
            }

            if (closed)
                return;
            Content = new TextBlock
            {
                Text = "Unable to initialize the embedded browser. Install or update Microsoft Edge WebView2 Runtime.\n\n" + e.Message,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(30)
            };
            Title = "Simple Collection Manager — WebView2 unavailable";
        }
    }
}
