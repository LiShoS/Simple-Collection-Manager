namespace Scm.Core;

// WPF device-independent units. The supplied work area excludes the taskbar.
public readonly record struct WindowSize(double Width, double Height, bool Automatic);

public static class WindowSizing
{
    public static WindowSize Resolve(string kind, double width, double height, PopupPlacement? saved)
    {
        var (minW, minH) = Minimum(kind, width, height);
        if (saved is { IsValid: true, Automatic: false })
            return new(Math.Clamp(saved.Width, minW, width), Math.Clamp(saved.Height, minH, height), false);

        var (w, h) = kind switch
        {
            "main" => (Math.Clamp(width * .92, 1480, 1960), Math.Clamp(height * .94, 940, 1280)),
            "sidebar" => (452d, 482d),
            "settings" => (Math.Clamp(width * .70, 1180, 1380), Math.Clamp(height * .90, 920, 1080)),
            "editor" => (Math.Clamp(width * .68, 1160, 1360), Math.Clamp(height * .92, 940, 1140)),
            "reader" => (Math.Clamp(width * .85, 1200, 1880), Math.Clamp(height * .92, 920, 1320)),
            "history" or "bulk" => (1140d, 900d),
            "party" => (1060d, 880d),
            "newProfile" => (800d, 740d),
            "preview" => (480d, 380d),
            _ => (1020d, 830d)
        };
        // Leave a small gutter at the edge, including on scaled laptop displays.
        return new(Math.Clamp(Math.Round(w), minW, Math.Max(minW, width - 32)),
                   Math.Clamp(Math.Round(h), minH, Math.Max(minH, height - 24)), true);
    }

    public static (double Width, double Height) Minimum(string kind, double width, double height)
    {
        var (w, h) = kind switch
        {
            "main" => (760, 520),
            "reader" => (520, 360),
            _ => (340, 240)
        };
        return (Math.Min(w, width), Math.Min(h, height));
    }

    public static double Position(double start, double length, double size, double desired) =>
        Math.Clamp(desired, start, start + Math.Max(0, length - size));
}
