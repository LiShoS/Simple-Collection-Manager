# SCM 1.1.0 verification

Tested on 22 December 2026 using Linux x64, .NET SDK 10.0.100, Node.js 24.24.0, Python 3.12 and headless Chromium 131. The Windows application was cross-published for x64. The native Windows runtime checks remain outstanding.

## Automated results

| Scope | Result | What the check establishes |
| --- | --- | --- |
| Release solution | Passed | Core, WPF desktop, test executable and scale project compile with zero warnings and zero errors |
| .NET core | 654 passed | Storage, schema rejection, validation, templates, profiles, artwork, import/export, undo, redo, recovery and backups |
| Independent SQLite | 19 passed | Relational constraints, history operations and integrity |
| Source validation | 388 passed | Static checks on project files, SQL, resource wiring, code and UI contracts |
| JavaScript | 69 passed | Frontend logic including sorting, identity, presentation and selection. All eleven browser scripts also pass syntax checks |
| Chromium | 543 passed in 14 suites | Actual HTML, CSS and JavaScript using synthetic catalogue and host responses |
| Editor integration | 11 passed | Chromium editor with the .NET core and temporary SQLite database behind a test message bridge |
| Branding | 11 passed | Splash pixels and ten source icon sizes |
| Windows x64 package | 11 passed | Exactly one x64 executable and all ten embedded icon images match the source ICO |

The static checks and behavioral tests cover different kinds of evidence. A passing source check does not exercise a live user workflow. The dependency vulnerability feed was disabled during the offline verification run.

### Large collections

The three database scale checks used 10,000 synthetic records. Search returned the first 100 matches for a common title tag and found a rare alternative title on the last record. The test also reopened the database, changed one record and exercised undo and redo for both individual and bulk changes. Every restored record matched the original serialized metadata. A verified backup preserved the record count and the redo branch. The separate Node.js benchmark exercised state loading, sorting, a one-record update and filtered search at 1,000, 10,000 and 100,000 records. It measures data processing without UI painting.

### Regression focus

- Each alternative title retains its tags through a save, copy, undo, redo, recycling, CSV and workbook exchange, and a full backup. Duplicate detection uses spellings. A tag without a title returns focus to the incomplete row.
- A disconnected live database cannot be silently replaced by a blank one. A missing catalogue configuration blocks opening, backup and restoration. Failed validation preserves the last verified backup.
- A Date field used as a caption can round-trip through CSV and Excel. Duplicate headings and ambiguous custom metadata fail before commit.
- List assignments and renames respect the field definitions being applied together. Distinct Unicode entries keep separate profiles. Changing a field's capitalization retains its profile value.
- Numeric starter fields sort by value. Mixed-type bulk editing rejects incompatible units and protects hidden fields.
- Cross-library search reports inaccessible libraries, limits matches and leaves the active library unchanged.
- Backup verification rejects changed schema objects and extra or missing item history links.

## Windows checks still required

Run **Build.cmd** on an interactive Windows x64 desktop. It runs both native theme checks against a temporary populated library. Verify the following with a disposable library before relying on the application for a collection.

1. Choose a writable location on first launch, create a library from a template and reopen it. Verify the expected library and storage path.
2. At 100%, 125% and 150% display scaling, check the search focus outline, settings footer, compact sidebar editor and item editor. Move a popup between monitors, reopen it and confirm every action remains reachable.
3. Drop a file and an image into the editor. Check the Windows file picker, media association and cancellation of an executable launch prompt. Confirm linked files remain in place after recycling and restoring a record.
4. Save a full backup outside the data folder. Extract to an empty destination and confirm record counts, custom profiles, artwork and a sample media link in the restored copy.
5. Give one alternative title two tags, such as **Romaji, Hepburn**. Save, reopen the library and search for **Hepburn**. Check the displayed title and tags. Delete that spelling from a copy and verify the original remains intact.
6. Check the taskbar and Explorer icon. A cached shell icon can differ from the verified resources inside the executable.

See [Development and release](DEVELOPMENT.md) for reproduction commands.
