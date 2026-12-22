import re, pathlib, xml.etree.ElementTree as ET, sqlite3, json, tempfile

root = pathlib.Path(__file__).resolve().parents[2]
checks = []


class CodeText(str):
    """Match source wiring independent of indentation and line wrapping."""

    @staticmethod
    def compact(value):
        return re.sub(r"\s+", "", value)

    def __contains__(self, value):
        return self.compact(value) in self.compact(str(self))

    def index(self, value, start=0, end=None):
        compact = self.compact(str(self))
        return compact.index(self.compact(value), start, len(compact) if end is None else end)


def code(path):
    return CodeText(path.read_text(encoding="utf-8"))


def joined_code(paths):
    return CodeText("\n".join(p.read_text(encoding="utf-8") for p in paths))


def check(name, condition):
    assert condition, name
    checks.append(name)


for p in root.rglob("*.xaml"):
    if {"bin", "obj"}.intersection(p.parts):
        continue
    ET.parse(p)
    check("XML " + str(p), True)
for p in root.rglob("*.csproj"):
    if {"bin", "obj"}.intersection(p.parts):
        continue
    ET.parse(p)
    check("Project " + str(p), True)
ui = joined_code(sorted((root / "src/Scm.Desktop").glob("*.cs")))
# braces outside strings, comments and character literals (interpolation ignored within strings)
for p in root.rglob("*.cs"):
    if {"bin", "obj"}.intersection(p.parts):
        continue
    s = p.read_text()
    s = re.sub(
        r'//[^\n]*|/\*[\s\S]*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'', "", s
    )
    stack = []
    for c in s:
        if c in "([{":
            stack.append(c)
        elif c in ")]}":
            assert stack and "([{".index(stack.pop()) == ")]}".index(c), str(p)
    check("balanced " + str(p), not stack)
lib = joined_code(sorted((root / "src/Scm.Core").glob("Library*.cs")))
schema_version = re.search(r"const int SchemaVersion = (\d+);", lib).group(1)
schema = lib.split('string Schema = $"""')[1].split('"""')[0].replace("{SchemaVersion}", schema_version)
with tempfile.TemporaryDirectory() as d:
    c = sqlite3.connect(pathlib.Path(d) / "test.db")
    c.executescript(schema)
    check("current schema version", c.execute("PRAGMA user_version").fetchone() == (10,))
    for table in (
        "item_titles",
        "item_tags",
        "item_fields",
        "item_genres",
        "item_artwork",
        "item_editions",
    ):
        check(
            "referential integrity " + table,
            c.execute("PRAGMA foreign_key_list(" + table + ")").fetchone()[2] == "items",
        )
    c.close()
# validate wiring for each new feature, not runtime tests
# regression wiring checks; not a substitute for executing the C# suite.
app = joined_code(
    [
        root / "src/Scm.Desktop/App.xaml.cs",
        *sorted(p for p in (root / "src/Scm.Desktop").glob("App.*.cs") if p.name != "App.xaml.cs"),
    ]
)
build = code(root / "Build.ps1")
tests = code(root / "tests/Scm.Tests/Program.cs")
check(
    "cancellable async thumbnails", "ThumbnailWorkers.WaitAsync(token)" in ui and "b.Freeze()" in ui
)
check(
    "bounded cache eviction",
    "cache.Count>=256" in ui and "cache.MinBy" in ui and "lock(CacheLock)" in ui,
)
check("isolated self test path", "DataDir=testRoot" in app and "SCM-UI-" in app)
check(
    "build gate calls interaction smoke before publish copy",
    build.index("Test-Interaction -Published $stage")
    < build.index("Copy-Item -LiteralPath (Join-Path $stage 'SimpleCollectionManager.exe')"),
)
check("unique restore backup", "pre-restore-" in lib and 'Guid.NewGuid().ToString("N")[..8]' in lib)
# Windows regression and consistent branding (source checks only).
check("legacy fixture explicitly disables pooling", "DataSource=oldDbPath,Pooling=false" in tests)
check(
    "legacy fixture tests exclusive file access",
    "File.Open(oldDbPath,FileMode.Open,FileAccess.ReadWrite,FileShare.None)" in tests,
)
check(
    "legacy fixture tests file move and deletion",
    "File.Move(oldDbPath,renamedOldDb)" in tests and "File.Delete(renamedOldDb)" in tests,
)
check(
    "test cleanup clears SQLite pools before deleting directory",
    tests.index("SqliteConnection.ClearAllPools();") < tests.index("Directory.Delete(temp,true);"),
)
check(
    "test cleanup does not swallow sole failure",
    "when(testFailure!=null)" in tests and "testFailure=ex;throw;" in tests,
)
check("application connections still unpooled", "Pooling = false" in lib)
check(
    "failed database open disposed",
    "catch\n        {\n            c.Dispose();\n            throw;\n        }" in lib,
)
project = code(root / "src/Scm.Desktop/Scm.Desktop.csproj")
check(
    "new product executable name",
    "<AssemblyName>SimpleCollectionManager</AssemblyName>" in project
    and "SimpleCollectionManager.exe" in build
    and "Anthology.exe" not in build,
)
check("stable root namespace", "<RootNamespace>Scm.Desktop</RootNamespace>" in project)
check("per-directory SCM mutex", 'SCM-"+key' in app)
check(
    "no automatic legacy import and stable filenames",
    "CopyLegacyData" not in app and '"Settings.json"' in app and '"Library.db"' in app,
)
# check ordinary character literals rather than stripping them unchecked.
# This is a lexical guard, not a C# compiler or a complete interpolated-string parser.
lex = re.compile(
    r"//[^\n]*|/\*[\s\S]*?\*/|@\"(?:\"\"|[^\"])*\"|\"(?:\\.|[^\"\\])*\"|(?P<char>'(?:\\.|[^'\\\r\n])*')"
)
valid_char = re.compile(
    r"'(?:[^'\\\r\n]|\\(?:['\"\\0abefnrtv]|x[0-9a-fA-F]{1,4}|u[0-9a-fA-F]{4}))'"
)
for p in root.rglob("*.cs"):
    if {"bin", "obj"}.intersection(p.parts):
        continue
    source = p.read_text()
    for m in lex.finditer(source):
        if m.group("char") is not None:
            assert valid_char.fullmatch(
                m.group("char")
            ), f"Invalid character literal in {p}: {source.count(chr(10),0,m.start())+1} {m.group('char')}"
    check("ordinary character literals " + str(p), True)
# targeted regression for inherited WPF Window member collisions.
check(
    "no method shadows Window.Top",
    not re.search(
        r"\b(?:void|StackPanel|WrapPanel|DockPanel|double|int|object|Window)\s+Top\s*\(", ui
    ),
)
check(
    "compiler rejects hidden inherited members",
    "CS0108;CS0114" in project and "WarningsAsErrors" in project,
)
check(
    "compile before core tests and publish gate",
    build.index("@('publish','src/Scm.Desktop/Scm.Desktop.csproj'")
    < build.index("@('run','--project','tests/Scm.Tests/Scm.Tests.csproj'")
    < build.index("Test-Interaction -Published $stage")
    < build.index("Copy-Item -LiteralPath (Join-Path $stage 'SimpleCollectionManager.exe')"),
)


# The configured text and accent colors must remain legible on all four main surfaces.
def luminance(color):
    channels = [int(color[i : i + 2], 16) / 255 for i in (1, 3, 5)]
    channels = [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in channels]
    return sum(x * w for x, w in zip(channels, (0.2126, 0.7152, 0.0722)))


colors = re.findall(r"#[0-9A-Fa-f]{6}", app)
ratios = []
for i, theme in enumerate(("dark", "light")):
    palette = dict(
        zip(
            ("Bg", "Panel", "Field", "Fg", "Muted", "Line", "Accent", "Selected"),
            colors[i * 8 : i * 8 + 8],
        )
    )
    for fg in ("Fg", "Muted", "Accent"):
        for bg in ("Bg", "Panel", "Field", "Selected"):
            a, b = sorted((luminance(palette[fg]), luminance(palette[bg])))
            ratio = (b + 0.05) / (a + 0.05)
            ratios.append(ratio)
            check(f"{theme}: {fg} on {bg} contrast {ratio:.2f}:1", ratio >= 4.5)
# embedded browser and packaging regression checks.
web = joined_code(sorted((root / "src/Scm.Desktop").glob("WebShell*.cs")))
js = joined_code(sorted((root / "src/Scm.Desktop/Web").glob("*.js")))
html = code(root / "src/Scm.Desktop/Web/index.html")
css = code(root / "src/Scm.Desktop/Web/theme.css")
check(
    "embedded resource naming",
    'LogicalName="SCM.Web.%(Filename)%(Extension)"' in project
    and 'GetManifestResourceStream("SCM.Web." + name)' in web,
)
check(
    "external navigations disabled",
    "e.Cancel = true" in web and "NavigationStarting" in web and "FrameNavigationStarting" in web,
)
check("bridge only accepts own document", "e.Source, Home, StringComparison.Ordinal" in web)
check(
    "resource handler restricts local origin and GET",
    'uri.Host == "scm.local"' in web and 'e.Request.Method == "GET"' in web,
)
check(
    "browser permissions and downloads denied",
    "CoreWebView2PermissionState.Deny" in web and "DownloadStarting" in web,
)
check(
    "CSP blocks network requests and frames",
    "connect-src 'none'" in web and "frame-src 'none'" in web,
)
check(
    "CSS override after base theme",
    html.index("theme.css") < html.index("custom.css")
    and 'Path.Combine(App.DataDir, "custom.css")' in web,
)
for action in set(re.findall(r"(?:rpc|mutate)\('([a-zA-Z]+)'", js)):
    check(
        "bridge dispatch " + action,
        'case "' + action + '":' in web or 'if(action=="' + action + '")' in web,
    )
check(
    "single-file publication gate",
    "$publishedItems.Count -ne 1" in build and "PublishSingleFile=true" in build,
)
check(
    "both WebView themes in build gate",
    "-Mode '--web-self-test'" in build and "-Mode '--web-self-test-light'" in build,
)
dark_css, light_css = re.split(r":root\[data-theme=['\"]light['\"]\]", css, maxsplit=1)
for label, section in [("dark", dark_css), ("light", light_css.split("}")[0])]:
    palette = {
        k: ("#" + "".join(c * 2 for c in v[1:]) if len(v) == 4 else v)
        for k, v in re.findall(
            r"--([a-z-]+):\s*(#[0-9a-fA-F]{6}|#[0-9a-fA-F]{3})(?![0-9a-fA-F])", section
        )
    }
    for fg, bg in [
        (f, b) for f in ("text", "muted", "accent") for b in ("bg", "panel", "field", "selected")
    ] + [("accent-ink", "accent")]:
        a, b = sorted((luminance(palette[fg]), luminance(palette[bg])))
        ratio = (b + 0.05) / (a + 0.05)
        check(f"CSS {label}: {fg} on {bg} contrast {ratio:.2f}:1", ratio >= 4.5)
# additive models, media and customization wiring.
models = joined_code(
    root / "src/Scm.Core" / f"{name}.cs"
    for name in [
        "CatalogueItem",
        "Edition",
        "PartyProfile",
        "TypeEditorProfile",
        "PopupPlacement",
        "Preferences",
        "LayoutSettings",
        "Preferences.Persistence",
        "Paths",
    ]
)
exchange = code(root / "src/Scm.Core/Exchange.cs")
review = code(root / "src/Scm.Core/ReviewTools.cs")
reader = code(root / "src/Scm.Desktop/WebReaderSession.cs")
check(
    "single WebView UI and no old WPF catalogue",
    "--legacy-ui" not in app and not (root / "src/Scm.Desktop/MainWindow.xaml").exists(),
)
check(
    "current title and genre model",
    "public string PrimaryTitle" in models
    and "public List<string> Genres" in models
    and "public string Original {" not in models
    and "AdditionalGenres" not in models,
)
check("artwork migration removed", "MigrateArtwork" not in lib)
check("no full managed bundle extraction", "IncludeAllContentForSelfExtract" not in build)
check(
    "alternative titles exported and imported",
    '"AlternativeTitles" => JsonSerializer.Serialize(w.AlternativeTitles)' in exchange
    and "Decode<List<AlternativeTitle>>(titles)" in exchange,
)
check(
    "alternative titles participate in search and duplicate detection",
    ".Concat(AlternativeTitles.SelectMany(t => t.Tags.Prepend(t.Text))).Concat(Genres).Concat(Tags)" in models
    and "w.AllTitles()" in review,
)
check(
    "new stock types omit old hybrid",
    'PublicationTypes {get;set;}=new(){"Game","Manga","CG collection","Anime","Video","Artbook","Digital art","Other"}'
    in models,
)
check(
    "explicit user-defined types preserved",
    "explicit custom types survive settings reload" in tests and "UpgradeTypeDefaults" not in app,
)
check(
    "all user appearance values accepted by host",
    all(
        'case "' + field + '"' in web
        for field in ("ItemTypeLabel", "AccentColor", "CornerRadius", "Density")
    ),
)
check(
    "appearance CSS remains overridable",
    "@layer scm-base" in css
    and "@layer scm-appearance" in js
    and html.index("appearanceStyle") < html.index("customStyle"),
)
check(
    "library icon is included in executable and WPF window",
    "<ApplicationIcon>Web/library.ico</ApplicationIcon>" in project
    and (root / "src/Scm.Desktop/Web/library.ico").read_bytes()[:4] == b"\x00\x00\x01\x00"
    and "pack://application:,,,/Web/library.ico" in web,
)
check(
    "WebP AVIF ICO are routed without WPF decoding",
    all(
        f'".{ext}"=>"{mime}"' in reader
        for ext, mime in [("webp", "image/webp"), ("avif", "image/avif"), ("ico", "image/x-icon")]
    )
    and "WebReaderSession.BrowserMime(full)" in web
    and "page.Value.Mime" in web,
)
check(
    "native WebP tests exercise three routes",
    all(
        x in js
        for x in ("native WebP cover decoded", "native WebP preview decoded", "native WebP decoded")
    ),
)
check(
    "image streaming size bounded",
    "length>MaxPage" in reader
    and "GC.AllocateUninitializedArray<byte>((int)length)" in reader
    and "source.ReadByte()!=-1" in reader,
)
# cover fit, preview assignment and role-specific image profiles.
check("gallery preserves complete cover", ".gallery-card .cover img{object-fit:contain" in css)
check(
    "preview strip and Details assignment",
    "body.append(previewStrip(w), dl)" in js and "previewEditor()\n      );" in js,
)
check(
    "profile artwork fields additive",
    all(
        "public string " + field + ' {get;set;}="";' in models
        for field in ("SmallLogo", "FullLogo", "Portrait")
    ),
)
check(
    "profile media route uses stored profile only",
    "App.Pref.Profiles.TryGetValue(App.Pref.ExistingProfileKey(parts[1], partyName)" in web
    and '("Creator", "Portrait") => profile.Portrait' in web,
)
check("native profile media test", "native credit artwork decoded" in js)
art = code(root / "src/Scm.Core/ArtworkStore.cs")
loc = code(root / "src/Scm.Core/DataLocation.cs")
picker = code(root / "src/Scm.Desktop/DataLocationWindow.cs")
check(
    "first launch uses Windows Documents known folder",
    "Environment.SpecialFolder.MyDocuments" in app
    and "new DataLocationWindow(DocumentsParent(),InstallDir,warning)" in app,
)
check(
    "data root naming",
    'Path.Combine(Normalize(installDir), "Data")' in loc
    and 'Path.Combine(Normalize(Parent), "SCM")' in loc,
)
check(
    "folder picker confirmation creates data root",
    "DataLocation.Prepare(choice.Resolve(installDir))" in picker and "OpenFolderDialog" in picker,
)
check(
    "missing remembered location prompts rather than silently recreating",
    "if(Directory.Exists(root))return saved;" in app
    and "The saved data folder is unavailable" in app,
)
check(
    "per-user saved storage preference",
    "Environment.SpecialFolder.LocalApplicationData" in app
    and "location.Save(LocationFile)" in app,
)
check(
    "default icon-matched orange",
    "--accent:#df720c" in css
    and "#DF720C" in app
    and "#DF720C" in code(root / "src/Scm.Desktop/StartupSplash.cs"),
)
check(
    "test storage remains isolated",
    "DataDir=testRoot;" in app
    and "if(rememberLocation&&location!=null)location.Save(LocationFile);" in app
    and "Paths.ManagedDataRoot=DataDir" in app,
)
check(
    "old database rejected without replacement",
    "oldBytes.SequenceEqual(File.ReadAllBytes(oldDbPath))" in tests
    and "version != SchemaVersion" in lib,
)
check(
    "artwork content-addressed copies",
    "SHA256.HashData(stream)" in art and "File.Copy(source, temp)" in art,
)
check(
    "managed artwork independent of collection root",
    "ArtworkStore.Resolve(ManagedDataRoot,path)" in models,
)
check(
    "copy on saving item and credit profile",
    "App.CollectArtwork(w, previous)" in web
    and "App.CollectArtwork(profile, previous)" in web
    and "App.CommitCatalogue" in web,
)
check(
    "brand contains three equal elements",
    "<strong>Simple</strong><strong>Collection</strong><strong>Manager</strong>" in html,
)
check(
    "shared popup geometry installed for both dialogs",
    "wirePopup($('modal'));\n  wirePopup($('confirm'))" in js,
)
check(
    "eight resize handles and viewport clamp",
    "['n', 's', 'e', 'w', 'ne', 'nw', 'se', 'sw']" in js
    and "keepPopupsOnScreen" in js
    and ".resize-se" in css,
)
check(
    "preview uses natural image dimensions and respects manual size",
    "image.naturalWidth" in js
    and "image.naturalHeight" in js
    and "popupState(dialog).resized" in js,
)
check(
    "native child is an owned desktop window",
    "child.ShowDialog()" in web
    and "Owner = parent" in web
    and "ResizeMode = ResizeMode.CanResize" in web,
)
check("native WebView environment reused", "parentShell?.environment ?? await" in web)
check(
    "native child refreshes owner on closure",
    'eventName = "popupClosed"' in web and "refreshFromPopup(m)" in js,
)
check(
    "native child preserves unsaved form on OS close",
    "RequestPopupCloseAsync" in web and "window.scmRequestNativeClose" in js,
)
check("native popup lifecycle in Windows test", "independent native WebView popup lifecycle" in js)
check(
    "date control enforces calendar validation",
    "type: 'date'" in js and "parseEuropeanDate(dateText) === null" in js,
)
check(
    "type-scoped genre choices and rename",
    "GenreChoices(string type" in models
    and "Same(w.Type, type) && w.Genres.Any(g => Same(g, old))"
    in code(root / "src/Scm.Core/CatalogueEdits.cs"),
)
check(
    "genre settings persistence and type migration",
    "GenresByType" in models
    and "p.RenameGenreChoices(old, name)" in code(root / "src/Scm.Core/CatalogueEdits.cs"),
)
check(
    "prewarm and reuse one native WebView controller",
    "WarmPopupAsync" in web
    and "child.Hide()" in web
    and 'eventName = "popupOpen"' in web
    and "initializationStarted" in web,
)
check(
    "native test proves repeated same host",
    "ReferenceEquals(testedPopup, child)" in web
    and "second native popup reuses the same host" in js,
)
check(
    "European date parsing and calendar input",
    "parseEuropeanDate" in js and "DD/MM/YYYY" in js and "Choose release date" in js,
)
splash = code(root / "src/Scm.Desktop/StartupSplash.cs")
check(
    "native splash precedes catalogue initialization",
    "splash.Show()" in app
    and app.index("splash.Show()")
    < app.index("await Task.Run(()=>SwitchProfile(name,", app.index("OnStartup(")),
)
check(
    "main and spare windows parked before showing",
    "ParkForStartup();\n            Show();" in web
    and "child.ParkForStartup();\n            child.Show();" in web
    and "VirtualScreenLeft" in web
    and "VirtualScreenTop" in web,
)
check(
    "startup awaits both browser readiness stages",
    "await initialized.Task.WaitAsync" in web
    and "var warmed = await popupWarmup" in web
    and web.index("var warmed = await popupWarmup")
    < web.index("startupPending = false;\n            splash?.Dismiss()"),
)
check(
    "nonwhite WebView initial background",
    "view.DefaultBackgroundColor" in web and "Color.FromArgb(19, 22, 27)" in web,
)
check(
    "startup handshake and native startup gate",
    "startupComplete" in js
    and "startup windows parked until reusable popup ready" in js
    and "MonitorFromWindow(new WindowInteropHelper(child).Handle, 0)" in web,
)
check(
    "splash dismisses on startup failure",
    "finally\n        {\n            splash?.Dismiss();\n        }" in web
    and 'catch(Exception ex){if(Directory.Exists(DataDir))DiagnosticLog.Write(DataDir,"Startup",ex);splash?.Dismiss();'
    in app
    and "IsIndeterminate=true" in splash,
)
import struct

ico = (root / "src/Scm.Desktop/Web/library.ico").read_bytes()
reserved, typ, count = struct.unpack_from("<HHH", ico)
dims = []
for i in range(count):
    w, h, _, _, planes, bits, length, offset = struct.unpack_from("<BBBBHHII", ico, 6 + i * 16)
    dims.append((w or 256, h or 256))
    assert (
        planes == 1
        and bits == 32
        and offset + length <= len(ico)
        and ico[offset : offset + 8] == b"\x89PNG\r\n\x1a\n"
    )
check(
    "full multiresolution executable icon",
    reserved == 0
    and typ == 1
    and set(dims) == {(n, n) for n in (16, 20, 24, 32, 40, 48, 64, 96, 128, 256)},
)
check(
    "original logo embedded for native splash",
    '<Resource Include="Web/logo.png" />' in project
    and 'Exclude="Web/library.ico;Web/logo.png"' in project
    and "pack://application:,,,/Web/logo.png" in splash
    and "Stretch=Stretch.Uniform" in splash,
)
check(
    "splash version comes from executable assembly",
    "Assembly.GetName().Version?.ToString(3)" in splash,
)
check(
    "saved per-kind popup placement and layout settings",
    "Dictionary<string,PopupPlacement> PopupWindows" in models
    and "SavePopupPlacement();\n                            CancelPopupRequests();\n                            Hide();"
    in web
    and "SavedWorkArea(saved)" in web,
)
check(
    "native viewport fills reader and host stretches",
    "width:100vw!important" in css
    and "height:100vh!important" in css
    and "HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch" in web,
)
check(
    "inline sidebar vector does not depend on CSS mask",
    'class="brand-glyph"' in html
    and 'fill-rule="evenodd"' in html
    and "var(--brand-logo-color,var(--accent))" in css
    and 'mask:url("logo-mask.png")' not in css,
)
check(
    "native caption icon suppressed without replacing executable asset",
    "GetWindowLong(hwnd, -20) | 0x00000001" in web,
)
check(
    "native popup DPI conversion and retry diagnostics",
    "VisualTreeHelper.GetDpi(view)" in web
    and "devicePixelRatio" in js
    and "nativeWidth - vw * ratio" in web
    and "attempt < 24" in js
    and "nativeTestDetail" in web
    and "firstNative.detail" in js,
)
check(
    "native smoke tests popup viewport and size transition",
    'Number(d, "viewportWidth")' in web and "launchPopup('nativeTest', { large: true })" in js,
)
check(
    "explicit native child bounds synchronization on visibility and resize",
    "view.UpdateWindowPos();" in web
    and "view.IsVisibleChanged += (_, _) => QueueBrowserBoundsSync();" in web
    and "view.SizeChanged += (_, _) => QueueBrowserBoundsSync();" in web,
)
check(
    "reused popup synchronizes after visible layout",
    "DispatcherPriority.ContextIdle" in web
    and "readyChild.IsVisible" in web
    and web.index("readyChild.SynchronizeBrowserBounds();") < web.index('eventName = "popupOpen"'),
)
check(
    "native test compares real client rectangles as well as browser and WPF",
    "GetClientRect(view.Handle, out var childRect)" in web
    and "GetClientRect(ownHandle, out var hostRect)" in web
    and "independent && browserFits && hostFits && hwndFits" in web,
)
check(
    "native WebView window uses the largest ICO frame",
    "Frames.OrderByDescending(frame => frame.PixelWidth).First()" in web,
)
check(
    "published PE resource verification runs before any smoke-test skips",
    "tests/validation/VerifyPublishedIcon.ps1" in build
    and build.index("tests/validation/VerifyPublishedIcon.ps1")
    < build.index("if (-not $SkipTests)"),
)
check(
    "shell icon update is targeted to published executable",
    "[ScmPublishedIconCheck]::RefreshShellIcon((Join-Path $output" in build,
)
# regression wiring: runtime checks live in Scm.Tests and frontend_regressions.cjs.
check(
    "restore transforms staged database before file replacement",
    lib.index("prepare(staged)") < lib.index("File.Replace(temp, destination")
    and "db.Restore(source, staged=>" in app,
)
check(
    "staged restore validation checks paged history",
    "HistoryForValidation()" in lib and "ValidateStaged(staged)" in lib,
)
check(
    "full backup extraction validates data before moving",
    "Library.ValidateBackupFile" in code(root / "src/Scm.Core/BackupService.cs"),
)
check(
    "initial records reused and warm popup avoids full catalogue load",
    "PrimeActiveSnapshot(db.All())" in code(root / "src/Scm.Core/ProfileStore.cs")
    and "TakeActiveSnapshot()" in web
    and '&&Text(descriptor,"kind")=="warm"' in web,
)
check(
    "bounded revision journal with fallback",
    "recentChanges.Count > 32" in lib
    and "changed.Count > 500" in lib
    and "TryChangedIds(snapshotRevision,out ids)" in web,
)
check(
    "worker dispatch for mutations",
    "await Task.Run(() => DispatchData(action, d))" in web
    and 'if (action == "preferences")\n                    App.Theme();' in web,
)
bridge = (root / "src/Scm.Desktop/WebShell.Bridge.cs").read_text(encoding="utf-8")
async_dispatch, sync_dispatch = bridge.split("object? Dispatch(string action, JsonElement d)", 1)
search_case = async_dispatch.split('case "searchLibraries":', 1)[-1].split('case "paths":', 1)[0]
check("cross-library search routes through async dispatch",
      'case "searchLibraries":' in async_dispatch and 'case "searchLibraries":' not in sync_dispatch)
check("cross-library search performs database reads on the worker",
      "return await Task.Run(() => Library.SearchLibraries(root, query))" in search_case and
      "OpenAt(ProfileStore.ExistingDatabase(root, name), SqliteOpenMode.ReadOnly)" in lib)
check(
    "native preview full image route and bounded encoded cache",
    "parts.Length == 4 ? 240 : 0" in web
    and "EncodedLimit = 24L * 1024 * 1024" in web
    and "if (nativeMime != null && width == 0)" in web,
)
check(
    "secondary monitor placement keeps title accessible",
    "PlaceVisibleTitle" in web and "SavedWorkArea(saved)" in web,
)
check(
    "frontend bounded tool and reader page lists",
    "const TOOL_PAGE = 100" in js and "session.names.slice(first, last)" in js,
)
check(
    "slow operation status and empty undo feedback",
    "function rpcStatus(action)" in js and "operationApplied === false" in js,
)
check(
    "CSV reversible formula protection",
    "SCM_CSV_Escape_v4" in code(root / "src/Scm.Core/Exchange.cs")
    and "CSV escape reverses on SCM import" in tests,
)
# synchronization and integrity wiring.
check(
    "client acknowledges exact snapshot and stale write is rejected",
    "clientSync!=snapshotSequence" in web
    and "syncId: state?.syncId" in js
    and "acknowledgedSnapshot==snapshotSequence" in web
    and "if (m.resyncRequired)" in js
    and "applyResync(m.value)" in js
    and "snapshotStamp?.IsCurrent(App.Db,App.Pref)" in web,
)
check(
    "missed or outdated snapshots cannot overwrite state",
    "hasSnapshotGap(next)" in js and "isOldSnapshot(next)" in js and "resyncCatalogue()" in js,
)
check(
    "schema verification on restore and open",
    "ValidateSchema(a, null, version)" in lib
    and "StageBackup(source, temp)" in lib
    and "ValidateSchema(c, tx, version)" in lib
    and "WriteConfig(c, tx, CatalogueSettings.Capture(initialSettings ?? new Preferences()))" in lib
    and "SELECT EXISTS(SELECT 1 FROM catalogue_config WHERE id=1)" in lib,
)
check(
    "strict backup manifest correspondence",
    "SetEquals(actual)" in code(root / "src/Scm.Core/BackupService.cs"),
)
check(
    "history trim retains redo and verifies safety backup",
    "Backup(backup)" in lib
    and "ValidateBackupFile(temp)" in lib
    and "WHERE state='Applied' ORDER BY seq DESC LIMIT -1 OFFSET $keep" in lib
    and "DELETE FROM journal_config WHERE seq IN" in lib,
)
check(
    "read-only managed artwork review",
    "Library.ScanArtworkReferences" in code(root / "src/Scm.Core/StorageReview.cs")
    and "storageStats" in web
    and "storageReview" in js,
)
check(
    "bounded image loading and cancelled popup requests",
    "ImageBounds.Validate(bytes" in reader
    and "CancelPopupRequests()" in web
    and "SemaphoreSlim Workers=new(2)" in reader,
)
check(
    "catalogue projection wired into browser and app",
    "catalogue-index.js" in code(root / "src/Scm.Desktop/Web/index.html")
    and "new CatalogueProjection" in js,
)
check(
    "profile inventory verified before publishing backup",
    "BackupProfiles.Verify(zip" in code(root / "src/Scm.Core/BackupService.cs"),
)
check(
    "catalogue view loaded in host and document",
    "catalogue-view.js" in web and html.index("catalogue-view.js") < html.index("app.js"),
)
check(
    "history index installed inside startup transaction",
    "CREATE TRIGGER journal_items_insert" in schema and "cmd.CommandText=Schema;" in "".join(lib.split()) and "HistoryIndex.ByItem" in lib,
)
check(
    "compaction exposed separately from trim",
    "compactDatabase" in web and "compactDatabase" in js and '"VACUUM"' in lib,
)
for script in re.findall(r'<script\s+src="([^"]+)"\s+defer\s*>\s*</script\s*>', html):
    check(
        "frontend resource " + script,
        (root / "src/Scm.Desktop/Web" / script).is_file() and '"' + script + '"' in web,
    )
check(
    "data operations extracted from desktop shell",
    "class CatalogueEdits" in code(root / "src/Scm.Core/CatalogueEdits.cs")
    and "Edits().Bulk" in web,
)
check("repair command connected", "repairArtwork" in web and "repairArtwork" in js)


check(
    "database backup validates before publication",
    lib.index("ValidateBackupFile(temp);") < lib.index("File.Move(temp, destination, true);"),
)
check(
    "history verifier checks both reachable directions",
    "ReplayForValidation(entry, undoStates" in lib
    and "ReplayForValidation(entry, current, ref redoConfig, true)" in lib,
)
check(
    "startup recovery uses staged replacement without opening damaged DB",
    "ProfileRecovery.Restore(DataDir,name,backup)" in app
    and "RestoreDatabase(destination, database" in code(root / "src/Scm.Core/ProfileRecovery.cs"),
)
check(
    "full backup verifies extracted database semantics",
    "Library.ValidateBackupFile(db);" in code(root / "src/Scm.Core/BackupService.cs"),
)
check(
    "damaged unused artwork omission exposed to interface",
    "skippedDamagedArtwork" in web and "skippedDamagedArtwork" in js,
)
print(len(checks), "checks passed")
print("\n".join(checks))
