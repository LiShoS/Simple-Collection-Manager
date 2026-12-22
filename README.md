# Simple Collection Manager 1.1.0

SCM is an offline catalogue for Windows x64. Keep games, music, books, photos and other collections in separate libraries. Choose the files you want to catalogue, edit their metadata and open them from their cards. SCM stores managed artwork locally and leaves linked media in place.

**This source release starts with a new data format.** Use a fresh library. Earlier databases, layout files, templates, SCM exports and backups are unsupported. Keep the matching application and a verified backup for any previous collection. The new data directory is `Catalogues-v10`.

## Alternative titles

In **Edit → Details → Add alternative title**, enter a spelling or translation and choose **Original**, **English** or **Romaji**. For custom tags, enter labels separated by commas. Search by title or tag to see the matching name on the result. See the [examples](docs/USER-GUIDE.md#alternative-titles-and-tags).

## Build and start

1. Install the .NET 10 SDK and Microsoft Edge WebView2 Runtime 131.0.2903.40 or later on Windows x64. NuGet access is needed for the initial restore.
2. Extract the complete source archive into a writable folder. Open **Build.cmd** from an interactive Windows desktop.
3. The build stages one self-contained executable, checks its icon, runs core tests and launches isolated UI checks in both themes. When the checks succeed, start **Release\SimpleCollectionManager.exe**.
4. Choose storage, name your first library, select a template and review the plural and singular labels. Choose **New item** to create a record or **Add files…** to review several at once.

Only source, project assets, tests and documentation are included. SCM uses the installed WebView2 runtime even when published as a single file.

## Documentation

| If you want to… | Read |
| --- | --- |
| Organize a library, edit fields, open media or restore a record | [User guide](docs/USER-GUIDE.md) |
| Move a collection, recover data or import a spreadsheet | [Storage, exchange and recovery](docs/DATA.md) |
| Understand the components and their data contracts | [Architecture](docs/ARCHITECTURE.md) |
| Run tests or publish the Windows executable | [Development and release](docs/DEVELOPMENT.md) |
| Check what was tested and what remains platform-specific | [Verification record](docs/VERIFICATION.md) |
| Inspect package versions or report a security issue | [Dependencies](docs/DEPENDENCIES.md) · [Security](SECURITY.md) |
