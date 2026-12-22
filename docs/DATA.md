# Storage, exchange and recovery

## Start with a clean library

SCM 1.1 uses database schema 10, layout format 7, full backup format 8 and template format 1. SCM CSV exports use version 4 and workbooks use version 2. There is no migration or compatibility mode. Keep previous software and its data together, outside the new directory. Never change a version number to force a file to open.

The first-launch window displays the exact data folder before creation. If you choose a normal parent folder, SCM adds `SCM\Catalogues-v10`. If you choose the executable's own directory, SCM uses portable storage in `Data\Catalogues-v10`. The latter requires a writable location. The location preference is stored in `%LOCALAPPDATA%\SCM\Location-v10.json`. If a remembered data directory is unavailable, reconnect it before proceeding.

| Path inside the data directory | Contents |
| --- | --- |
| `Profiles\<library>\Library.db` | Active and recycled records, ordered metadata, editions, type definitions, lists, profiles and history |
| `Profiles\<library>\Settings.json` | Display, window positions, collection terms, relative path root, shortcuts, saved views and presets |
| `Profiles\<library>\Settings.json.bak` | Prior layout, when present |
| `Artwork\` | Shared local copies of covers, previews, image fields, type icons and profile images |
| `Templates.json` | Custom templates and edited presets, when present |
| `ActiveProfile.txt` | Selected library |
| `RemovedProfiles\` | Libraries removed from the active set |
| `Logs\SCM.log` | Local diagnostics, when generated |
| `custom.css` | Optional local style overrides |

Leave temporary recovery journals, safety copies and staging directories in place. SCM checks unfinished Settings operations at startup. Linked games, media files and folders remain wherever you placed them. A relative path resolves against the library's **Collection folder**. Changing this folder can redirect many links at once.

## Back up before a move or a major edit

All backup actions are in **Settings → Catalogue**.

| Action | Use it for | Scope |
| --- | --- | --- |
| **Full backup…** | Moving computers or protecting multiple libraries | Active libraries, catalogue data, layouts, templates, managed images and optional CSS |
| **Create backup…** | A snapshot of the current library | Its SQLite database, including custom lists, field definitions, history and recycle bin |
| **Export Excel / CSV…** | Reviewing or sharing metadata | Active records from the current library, including assignments and references |

Keep backups outside the live data tree. Back up your linked media separately. Full backups exclude removed libraries, external media, old safety copies, recovery quarantines and browser caches. A damaged required image blocks the backup. A damaged unreferenced image can be omitted with a warning. A database-only backup cannot reconstruct the artwork files or layout.

### Recover

1. For a recently deleted record, use **Undo** or **Recycle bin → Restore selected**. For a bulk edit, undo once.
2. For a database replacement, first make a separate backup. Open the intended library and choose **Restore backup…**. SCM validates a staged copy and keeps a safety copy of the replaced database. The current layout and collection folder stay in place.
3. For a complete ZIP, choose **Extract full backup…** and select a fresh destination. Verify the extracted profiles and artwork. Close SCM before swapping directories. Keep the original data directory under a separate name. Put the verified directory containing `Profiles` and `Artwork` at the location shown in General. Avoid an extra nested `Catalogues-v10` folder. Reopen SCM and check library names, record counts, artwork and a sample media assignment.
4. If a library fails to start, use the startup recovery window to restore the affected library from a matching backup. Preserve the damaged directory until you have checked the restored data. A ZIP used this way restores one library.
5. After moving media, correct **General → Collection folder** for relative paths. Review **Catalogue → Check assigned paths** for remaining absolute paths. Review launch targets and program arguments before opening imported records.

**Review storage…** inventories artwork, including references in local history, recycled records and removed libraries. An unreferenced image may still belong to an external backup. The review does not delete images. History trimming creates a safety copy and preserves the redo chain. Compact the database separately when you want to reclaim free SQLite pages.

## Import and export

Use **Import Excel / CSV…** to review the first 100 rows and the total count. Confirming imports all accepted rows as new records in one transaction. Reimporting an export can therefore create duplicates. Review **Find duplicates** or undo the import if needed.

A minimal external UTF-8 CSV looks like this.

```csv
PrimaryTitle,Type,Date,Rating,Notes
Northbound,RPG,15/03/2026,4,Completed
Night Sky,Adventure,2025,0,Try next
```

- Use a nonempty **PrimaryTitle** column. Headers must be unique after trimming and ignoring case. Omit the reserved **Id** column in external files. Include **Type** to choose a type explicitly. A blank type uses the first library type, so create one first in an Empty library.
- The scalar headers are `PrimaryTitle`, `Creator`, `Circle`, `Developer`, `Collection`, `Franchise`, `Date`, `Type`, `Engine`, `Status`, `RJ`, `RE`, `Cover`, `Notes`, `Favorite`, `Bookmark` and `Rating`. Creator and Circle are the storage keys for the starter Artist and Publisher fields. Extra columns become custom metadata.
- **Rating** is an integer from 0 to 5. Zero means unrated. Boolean columns use true or false. Date validation follows the selected type's field definition.
- **Genres**, **Tags** and **Previews** are JSON string arrays. **Custom** is a JSON object of string values. **Editions** is a JSON array with explicit media selections. Export a sample record for the exact structure. Preserve multi-entry IDs and use matching list definitions in the receiving library.
- Leave the CSV escape column, workbook format sheet and any long-value sheet intact in SCM exports. Workbooks use the **Catalog** sheet when available. External spreadsheets can use the first worksheet. Exported paths and managed image references do not contain the media bytes.

### AlternativeTitles column

Use a JSON array with a **Text** string and a **Tags** array for each name. Use an empty tag array for an unlabelled name. Here is a single spreadsheet cell.

```json
[{"Text":"雪国","Tags":["Original","Japanese"]},{"Text":"Yukiguni","Tags":["Romaji"]},{"Text":"Snow Country","Tags":[]}]
```

For CSV, quote the entire cell and double each internal quotation mark. A spreadsheet application can do this automatically. A minimal file written by hand looks like this.

```csv
PrimaryTitle,Type,AlternativeTitles
Snow Country,Novel,"[{""Text"":""雪国"",""Tags"":[""Original"",""Japanese""]}]"
```

A plain string array, missing tag array, blank title or blank tag is rejected. Title tags stay attached to their spelling in exports, edits, copies and history.

For a faithful copy of an entire collection, use a full backup.
