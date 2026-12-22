using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Scm.Core;

namespace Scm.Desktop;
public sealed partial class WebShell
{
    async Task RequestPopupCloseAsync()
    {
        try
        {
            await view.CoreWebView2.ExecuteScriptAsync("window.scmRequestNativeClose?.()");
        }
        catch
        {
            allowPopupClose = true;
            Close();
        }
        finally
        {
            popupClosePending = false;
        }
    }

    IntPtr PopupWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x0231)
        {
            sizingWidth = ActualWidth;
            sizingHeight = ActualHeight;
        }
        else if (message == 0x0232 && (Math.Abs(ActualWidth - sizingWidth) > 1 || Math.Abs(ActualHeight - sizingHeight) > 1))
            manuallyResized = true;
        return IntPtr.Zero;
    }

    void FitNativePopup(JsonElement d)
    {
        if (parentShell == null || WindowState != WindowState.Normal)
            return;
        bool force = Flag(d, "force");
        if (manuallyResized && !force)
            return;
        if (force)
            manuallyResized = false;
        int iw = Number(d, "imageWidth"), ih = Number(d, "imageHeight"), chrome = Number(d, "chrome", 100), pad = Number(d, "padding", 20);
        if (iw <= 0 || ih <= 0)
            return;
        // Current monitor work area in device-independent units (not the owner's window bounds).
        var hwnd = new WindowInteropHelper(this).Handle;
        var screen = MonitorWorkArea(hwnd);
        var frameW = Math.Max(0, ActualWidth - view.ActualWidth);
        var frameH = Math.Max(0, ActualHeight - view.ActualHeight);
        var scale = Math.Max(.01, Math.Min(1, Math.Min((screen.Width - frameW - pad) / iw, (screen.Height - frameH - chrome) / ih)));
        Width = Math.Min(screen.Width, Math.Max(MinWidth, Math.Ceiling(iw * scale + pad + frameW)));
        Height = Math.Min(screen.Height, Math.Max(MinHeight, Math.Ceiling(ih * scale + chrome + frameH)));
        Left = Math.Max(screen.Left, Math.Min(Left, screen.Right - Width));
        Top = Math.Max(screen.Top, Math.Min(Top, screen.Bottom - Height));
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor, WorkArea;
        public uint Flags;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    Rect MonitorWorkArea(IntPtr hwnd, Window? reference = null)
    {
        var info = new MonitorInfo
        {
            Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>()
        };
        var source = PresentationSource.FromVisual(reference ?? this);
        if (GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info) && source?.CompositionTarget != null)
        {
            var transform = source.CompositionTarget.TransformFromDevice;
            var a = transform.Transform(new Point(info.WorkArea.Left, info.WorkArea.Top));
            var b = transform.Transform(new Point(info.WorkArea.Right, info.WorkArea.Bottom));
            return new Rect(a, b);
        }

        return SystemParameters.WorkArea;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetWindowLong(IntPtr hwnd, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr MonitorFromRect(ref NativeRect rect, uint flags);
    int? standardButtons;
    void HideCaptionIcon()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;
        // Preserve the resize frame and caption drag area, including when a parked popup is reused.
        if (parentShell != null)
        {
            const int controls = 0x000B0000; // WS_SYSMENU, WS_MINIMIZEBOX, WS_MAXIMIZEBOX
            int style = GetWindowLong(hwnd,-16);
            standardButtons ??= style & controls;
            bool settings = popup is JsonElement p && Text(p,"kind") is "settings" or "nativeTest";
            SetWindowLong(hwnd,-16,(style & ~controls) | (settings ? 0 : standardButtons.Value));
        }
        // WS_EX_DLGMODALFRAME suppresses the caption icon without clearing the application icon resource.
        SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x00000001);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0037); // FRAMECHANGED | NOMOVE | NOSIZE | NOZORDER | NOACTIVATE
    }

    static bool RememberPopup(string kind) => kind is "editor" or "settings" or "party" or "preview" or "reader" or "bulk" or "history" or "newProfile";
    Rect? SavedWorkArea(PopupPlacement p)
    {
        // Use the source's device transform to test the saved title-bar region against connected monitors.
        var source = PresentationSource.FromVisual(this) ?? (parentShell == null ? null : PresentationSource.FromVisual(parentShell));
        if (source?.CompositionTarget == null)
            return null;
        var toDevice = source.CompositionTarget.TransformToDevice;
        var fromDevice = source.CompositionTarget.TransformFromDevice;
        var a = toDevice.Transform(new Point(p.Left, p.Top));
        var b = toDevice.Transform(new Point(p.Left + p.Width, p.Top + 40));
        if (a.X < int.MinValue || a.Y < int.MinValue || b.X > int.MaxValue || b.Y > int.MaxValue)
            return null;
        var rect = new NativeRect
        {
            Left = (int)Math.Floor(a.X),
            Top = (int)Math.Floor(a.Y),
            Right = (int)Math.Ceiling(b.X),
            Bottom = (int)Math.Ceiling(b.Y)
        };
        var mon = MonitorFromRect(ref rect, 0);
        if (mon == IntPtr.Zero)
            return null;
        var info = new MonitorInfo
        {
            Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>()
        };
        if (!GetMonitorInfo(mon, ref info))
            return null;
        return new Rect(fromDevice.Transform(new Point(info.WorkArea.Left, info.WorkArea.Top)), fromDevice.Transform(new Point(info.WorkArea.Right, info.WorkArea.Bottom)));
    }

    void SavePopupPlacement()
    {
        if (parentShell == null || popup is not JsonElement descriptor || popupLayoutProfile != App.ActiveProfile || parentShell.test)
            return;
        var kind = Text(descriptor, "kind");
        if (!RememberPopup(kind))
            return;
        var b = RestoreBounds;
        var placement = new PopupPlacement
        {
            Left = b.Left,
            Top = b.Top,
            Width = b.Width,
            Height = b.Height,
            Automatic = !manuallyResized,
            Maximized = WindowState == WindowState.Maximized
        };
        if (!placement.IsValid)
            return;
        try
        {
            App.Pref.PopupWindows[kind] = placement;
            SavePref();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write(App.DataDir, "Save popup placement", ex);
        }
    }

    // Also used for the main window, after the target monitor has been resolved.
    void ApplyWindowSize(string kind, Rect area, PopupPlacement? saved)
    {
        var size = WindowSizing.Resolve(kind, area.Width, area.Height, saved);
        (MinWidth, MinHeight) = WindowSizing.Minimum(kind, area.Width, area.Height);
        Width = size.Width;
        Height = size.Height;
        manuallyResized = !size.Automatic;
    }

    void ConfigurePopup(JsonElement descriptor)
    {
        var kind = Text(descriptor, "kind");
        WindowState = WindowState.Normal;
        var area = parentShell is { IsLoaded: true }
            ? MonitorWorkArea(new WindowInteropHelper(parentShell).Handle, parentShell)
            : SystemParameters.WorkArea;
        popupLayoutProfile = App.ActiveProfile;
        var saved = parentShell?.test != true && RememberPopup(kind)
            ? App.Pref.PopupWindows.GetValueOrDefault(kind) : null;
        if (saved?.IsValid != true) saved = null;
        var savedArea = saved == null ? null : SavedWorkArea(saved);
        var target = savedArea ?? area;
        ApplyWindowSize(kind == "nativeTest" ? "settings" : kind, target, saved);
        if (kind == "nativeTest" && !Flag(descriptor, "large"))
        {
            Width = Math.Min(target.Width, 480);
            Height = Math.Min(target.Height, 380);
        }

        // Configure the hidden reusable host too. A parked window can have IsLoaded=false.
        if (parentShell != null && kind != "warm")
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            double x = area.Left + (area.Width - Width) / 2;
            double y = area.Top + (area.Height - Height) / 2;
            if (parentShell.WindowState == WindowState.Normal)
            {
                x = parentShell.Left + (parentShell.ActualWidth - Width) / 2;
                y = parentShell.Top + (parentShell.ActualHeight - Height) / 2;
            }
            if (savedArea.HasValue && saved != null)
            {
                x = saved.Left + (saved.Width - Width) / 2;
                y = saved.Top + (saved.Height - Height) / 2;
            }
            PlaceVisibleTitle(x, y, target);
        }
        if (saved?.Maximized == true && kind != "settings") WindowState = WindowState.Maximized;
        if (parentShell != null) HideCaptionIcon();

        Title = kind switch
        {
            "editor" => App.Pref.ItemSingular + " editor",
            "settings" => "Settings",
            "party" => "List entry",
            "preview" => "Preview images",
            "reader" => "Media viewer",
            "bulk" => "Bulk editing",
            "history" => "Metadata history",
            "sidebar" => "Edit sidebar",
            "newProfile" => "New library",
            "nativeTest" => "Settings",
            _ => "Simple Collection Manager"
        };
    }

    void PlaceVisibleTitle(double x, double y, Rect area)
    {
        Left = WindowSizing.Position(area.Left, area.Width, Width, x);
        Top = WindowSizing.Position(area.Top, area.Height, Height, y);
    }
}
