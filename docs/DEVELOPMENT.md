# Development and release

Start at the folder containing `SimpleCollectionManager.sln`. See [Architecture](ARCHITECTURE.md) for code ownership, [Data](DATA.md) for file formats and [Dependencies](DEPENDENCIES.md) for the package inventory. NuGet access is needed for the initial restore. The solution uses the .NET 10 SDK selected by `global.json`.

## Build for Windows

Use Windows x64 with an interactive desktop and the Microsoft Edge WebView2 Runtime. Close an earlier copy running from the output folder. Run **Build.cmd** in Explorer or use this command for an unattended exit code.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```

The script publishes into a unique temporary directory, verifies that the only output is the x64 application, checks each embedded icon, runs core tests and starts two isolated copies of the published application. Each theme has 120 seconds to finish its populated-library smoke test. Both reports appear in the terminal. The script copies the executable to `Release\SimpleCollectionManager.exe` after the checks pass.

If a check fails, inspect the first failing command or UI assertion. A file from an earlier run can still be present in Release. For a failed restore, check `dotnet --list-sdks` and your NuGet source. For a startup timeout, check the installed WebView2 runtime and availability of an interactive desktop. The PowerShell switches `-SkipTests` and `-SkipUiSmoke` are for diagnosing individual stages. Leave both off for a release.

## Automated checks

The extended suite runs on Windows or Linux x64. Install Python 3.11 or later and Node.js 22 or later alongside the SDK. No npm install is needed. A Python virtual environment outside the source tree keeps the working copy clean.

```sh
python -m pip install playwright Pillow pefile
python -m playwright install chromium
python tests/validation/verify.py --publish
```

The runner builds all four projects and runs the core tests, source checks, SQLite tests, JavaScript syntax and behavior tests, icon checks, scale test, catalogue benchmark and browser suites. With `--publish` it also cross-publishes a Windows application, inspects the executable and removes the temporary package. It cannot certify native WPF behavior. Use the Windows build above for that step.

- Set `CHROMIUM` to an existing browser executable to skip the browser download. Install the system libraries needed by Chromium on Linux.
- Set `SCM_SCREENSHOTS` to an output folder to retain browser screenshots. The runner isolates each suite in a subfolder.
- Use `--jobs 1` for sequential browser execution on smaller machines. The default is three simultaneous suites.
- Run Python with assertions enabled. Tests use synthetic data in isolated directories. The benchmark reports timings for comparison on the same hardware.

### Focused checks

| Scope | Command |
| --- | --- |
| Compile the solution | `dotnet build SimpleCollectionManager.sln -c Release` |
| Core and storage | `dotnet run --project tests/Scm.Tests -c Release` |
| Schema and SQL behavior | `python tests/validation/backend_sql_test.py` |
| Frontend logic | `node tests/validation/frontend_regressions.cjs` |
| Title tags and editor layout, with CHROMIUM set | `python tests/validation/title_tags_test.py` |
| Editor to SQLite, with CHROMIUM set | `python tests/validation/editor_integration.py` |
| Large database and replay | `dotnet run --project tests/validation/Scale -c Release` |

## Changing the code

Put domain rules in Core and add a focused test under `tests/Scm.Tests`. When adjusting a stored field, check the editor, search projection, exchange, history, artwork collection and backups. For desktop operations, verify both the RPC and the response after a refresh. New embedded scripts need an entry in the native resource allowlist and a position in the HTML load order.

Browser scenarios use the real HTML and scripts with an isolated fixture. Name new scenarios `*_test.py` under `tests/validation` for automatic discovery. Test the data boundary separately with the .NET bridge when an operation writes metadata. Keep restored packages, fixtures generated at runtime, private data and test output outside the release archive.

## Release checklist

1. Confirm application version, supported formats and [user instructions](USER-GUIDE.md). Check that old data is rejected without modification.
2. Run the extended suite on a fresh extraction. Run the Windows build in both themes and complete the [manual desktop checks](VERIFICATION.md).
3. Review the file list and record results and gaps. Create source packages from tracked files only. Exclude binaries, user data, caches and screenshots.
