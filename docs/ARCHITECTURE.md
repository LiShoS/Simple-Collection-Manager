# Architecture

SCM is a single-process Windows application. The executable contains a WPF shell, local HTML/CSS/JavaScript and the .NET core library. SQLite is the durable catalogue. WebView2 renders the catalogue and its editors. There is no web server or remote catalogue service.

## Ownership

| Concern | Primary source | Responsibility |
| --- | --- | --- |
| Startup | `Scm.Desktop/App.xaml.cs`, `App.DataLocation.cs`, `App.Catalogue.cs` | Choose storage, hold the per-directory mutex, open a library and establish the active session |
| Native host | `WebShell.cs`, `WebShell.Popups.cs`, `WebShell.Resources.cs` | Manage windows, embedded assets, navigation, image delivery and popup reuse |
| Requests | `WebShell.Bridge.cs`, `WebShell.Catalogue.cs`, `WebShell.Settings.cs`, `WebShell.Media.cs` | Route messages, run native dialogs on the dispatcher and move database work off the UI thread |
| UI state | `Web/desktop-bridge.js`, `Web/catalogue-index.js`, `Web/catalogue.js` | Synchronize snapshots, build indexes, resolve types, filter, sort and render records |
| UI workflows | `Web/catalogue-view.js`, `item-editor.js`, `titles.js`, `settings.js`, `library-tools.js`, `dialogs.js`, `reader.js` | Present controls, collect drafts and issue commands |
| Domain | `Scm.Core/CatalogueItem.cs`, `AlternativeTitle.cs`, `Edition.cs`, `TypeEditorProfile.cs`, `FieldRule.cs`, `CustomList.cs` | Define metadata, active media, field identity, validation and shared vocabulary |
| Persistence | `Library.cs`, `Library.Storage.cs`, `Library.History.cs`, `Library.Maintenance.cs`, `HistoryIndex.cs` | Execute transactional writes, enforce the schema, maintain history and validate snapshots |
| Libraries | `ProfileStore.cs`, `Library.Search.cs`, `CollectionTemplate.cs`, `TemplateStore.cs` | Manage named libraries, read-only search and template defaults |
| Recovery | `Library.Backup.cs`, `SettingsRecovery.cs`, `ProfileRecovery.cs`, `BackupService.cs`, `BackupProfiles.cs` | Stage and verify changes, recover interrupted operations and check archive inventories |

Paths are relative to `src`. The embedded scripts share a document scope. `Web/index.html` specifies their load order. When adding an asset, also register it in the native resource allowlist and update the browser fixture.

## Data flow

1. The host resolves the versioned data directory and opens the selected library. The database initializer creates the schema and catalogue configuration in one SQLite transaction. Existing databases must match the supported version, object definitions and foreign keys and contain a configuration row. A live session opens its database without file creation, so a disconnected drive cannot produce a replacement file.
2. A full snapshot supplies records, preferences, field definitions, choices and template definitions. The frontend projects search text, facets and sort keys from that state. It renders a bounded page or continuous view.
3. A user command carries a record ID or selected IDs. Core edits work on copies and validate the resulting data. The host commits changes through the library. Successful writes advance its revision. An unchanged operation skips the history entry.
4. `WebShell.Synchronization.cs` sends a delta when the client has acknowledged a compatible baseline. The in-memory change log covers 32 revisions and up to 500 changed IDs. A missed baseline, oversized batch or database change requires a fresh snapshot. Multi-record reads use a bound JSON array of IDs and one query per relation.
5. Search across libraries opens each database read-only with a deferred transaction. It never activates a session. The response distinguishes results, the per-library limit and unavailable libraries. A rowid cursor loads active items in groups of 512, stopping after the 101st match in a library. Only the first 100 matches are returned. Rare searches can still scan every active row. Each result can carry the matching alternative title.

## Search and titles

`AlternativeTitle` stores the spelling and its labels together. Normalization preserves first-use order, merges duplicate spellings and validates label text. Each ordered `item_titles` row stores a value and a JSON array of tags. The exchange code uses the same object shape as the editor and history. `AllTitles()` exposes only spellings for duplicate detection. `SearchText()` and `searchEntry()` include the labels and exclude parent directories of file assignments.

`CatalogueProjection` maintains exact filter memberships, search text and a bounded sort cache. A record retains its title key and one other sort key. A small change uses binary insertion into the existing order. Larger changes merge sorted updates or invalidate the order. The UI builds an ID-to-name map for custom lists once per field index refresh. A changed schema invalidates the projection, including previously computed sort types. Gallery reuse includes the matching title in its cache key.

## Persistence boundaries

**LayoutSettings** defines the properties written to the layout JSON. **Preferences** combines the layout with catalogue rules for the active session. **CatalogueSettings** captures the SQLite-owned subset. Layout saves cannot overwrite catalogue dictionaries. Replay preserves the current window and appearance choices.

The `items` table holds scalar record data and the recycle flag. Ordered relations hold alternate titles, tags, genres, custom fields, artwork and editions. Each edition has one required media object. Its enabled kinds determine the visible paths. An inactive assignment is retained for re-enabling. Ratings use one integer per whole star, with zero reserved for unrated.

A field's storage key survives a caption change. Built-in and extra fields use separate namespaces. Single custom-list values use names. Multi-entry values hold stable IDs. Profile identities are encoded by list and entry ID in SQLite and resolved to names for the UI. A custom list owns its entries, IDs and flat profile schema. A template supplies a copy of the defaults at creation.

The SQL journal stores before and after states. Catalogue-rule changes share the same transaction as affected records. Triggers maintain the item-to-journal index. Replay verifies the expected current state before changing it. An edit after undo abandons the previous redo branch. Safety backups validate history in both reachable directions.

## Settings transaction

The UI holds one draft across tabs. Apply resolves type definitions, linked names and entry profiles before validation. Recycled records participate in checks where a change could break restoration. Template changes are validated together and published as one file. Managed artwork is staged privately.

The settings recovery journal preserves the previous layout, recovery copy and template file. A transaction ID in SQLite marks a committed operation. On recovery, an absent marker rolls back the file changes. A matching marker retains committed files. Cleanup targets the private staging area. Only catalogue changes participate in metadata undo.

## Engineering rules

- Keep validation and persistence in Core. Exercise both invalid and valid paths through the public operation.
- Keep native file dialogs and launches in the desktop host. Use the same typed field controls across record editing and bulk edits where possible.
- Keep artwork references separate from linked media paths. Deduplication must preserve references held in undo history, recycled records and safety copies.
- A storage contract change requires an explicit format decision, an updated rejection test and revised [data documentation](DATA.md). Do not silently rewrite an existing database while opening it.
