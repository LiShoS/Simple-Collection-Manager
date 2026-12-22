using Scm.Core;

static class WindowSizingTests
{
    internal static void Run(string temp, Action<bool,string> check)
    {
        foreach (var (w,h) in new[] { (1920,1040), (2560,1390), (1536,824), (1280,680), (1024,560), (640,420), (300,200) })
        {
            foreach (var kind in new[] { "main", "editor", "settings", "bulk", "party", "history", "newProfile", "reader", "preview" })
            {
                var size = WindowSizing.Resolve(kind,w,h,null);
                var (minW,minH) = WindowSizing.Minimum(kind,w,h);
                check(size.Automatic && size.Width >= minW && size.Width <= w && size.Height >= minH && size.Height <= h,
                    $"{kind} fits work area {w}x{h}");
            }
        }
        var previous = new PopupPlacement { Left = 120, Top = 65, Width = 900, Height = 740 };
        var settings = WindowSizing.Resolve("settings", 1920,1040, previous);
        check(settings.Automatic && settings.Width == 1344 && settings.Height == 936,"automatic sizing uses the available work area");
        check(WindowSizing.Resolve("editor",1920,1040,previous).Height > settings.Height,"editor has separate vertical allowance");
        previous.Automatic = false;
        check(WindowSizing.Resolve("settings",1920,1040,previous) == new WindowSize(900,740,false),
            "intentional resize stays manual");
        previous.Width = 1080;
        check(WindowSizing.Resolve("settings",1920,1040,previous) == new WindowSize(1080,740,false),
            "custom window is retained");
        check(WindowSizing.Resolve("settings",800,600,previous) == new WindowSize(800,600,false),
            "a manual window shrinks to fit a smaller monitor");
        previous.Automatic = true;
        check(WindowSizing.Resolve("settings",1920,1040,previous) == settings,
            "automatic window grows when more screen space becomes available");
        check(WindowSizing.Position(-1920,1920,1200,-2800)==-1920 &&
              WindowSizing.Position(-1920,1920,1200,-600)==-1200 &&
              WindowSizing.Position(40,1000,900,450)==140,
              "restored windows stay within left, right and taskbar edges");
        var pref = new Preferences { AutomaticWindowSize = false };
        pref.PopupWindows["settings"] = previous;
        var path = Path.Combine(temp,"window-sizes.json");
        pref.Save(path);
        var loaded = Preferences.Load(path);
        check(loaded.AutomaticWindowSize == false && loaded.PopupWindows["settings"].Automatic == true,
            "automatic and manually sized windows survive a settings round trip");
    }
}
