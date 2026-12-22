# Dependencies

The project targets .NET 10. The desktop uses WPF and the installed Microsoft Edge WebView2 Runtime. Package versions are defined in the [core](../src/Scm.Core/Scm.Core.csproj) and [desktop](../src/Scm.Desktop/Scm.Desktop.csproj) projects.

| Direct NuGet package | Version | Purpose |
| --- | --- | --- |
| [Microsoft.Data.Sqlite](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.16) | 10.0.16 | SQLite access |
| [ClosedXML](https://www.nuget.org/packages/ClosedXML/0.105.1) | 0.105.1 | XLSX import and export |
| [SharpCompress](https://www.nuget.org/packages/SharpCompress/0.50.12) | 0.50.12 | Archive reading |
| [Microsoft.Web.WebView2](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.2903.40) | 1.0.2903.40 | Embedded browser host |

For an inventory including transitive dependencies, run `dotnet list SimpleCollectionManager.sln package --include-transitive` after restoring packages. Review notices and license terms for the actual files you redistribute, particularly when preparing a binary release. This source package does not bundle restored NuGet packages.

Additional checks use Node.js, Python, Chromium, Playwright, Pillow and pefile. See the [development guide](DEVELOPMENT.md).
