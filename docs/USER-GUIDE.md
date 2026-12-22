# Using Simple Collection Manager

## Your first library

Choose a storage location for the application, then enter a library name. A library contains records, a vocabulary, type definitions and its own display preferences. The **collection folder** in General is a different setting. It supplies the base directory for relative paths to your media.

Pick a template and review the plural on the left and singular on the right. For example, a library called **Backlog** can use **Games** and **Game**. Types such as Action and RPG organize its contents. The same word can be used in both boxes.

| Template | Default names | Examples |
| --- | --- | --- |
| General | Items / Item | Game, Manga, Video |
| Empty | Items / Item | Start with **New item → New type…** |
| Games | Games / Game | RPG, Action, Strategy |
| Music | Albums / Album | Studio, Live, EP |
| Manga | Manga / Manga | Series, Volume, Chapter |
| Books | Books / Book | Novel, Nonfiction, Audiobook |
| Comics | Comics / Comic | Issue, Graphic novel, One-shot |
| Movies | Movies / Movie | Feature, Documentary, Animation |
| TV shows | Shows / Show | Series, Season, Episode |
| Photos | Photos / Photo | Family, Friends, Travel |

Use the **+** beside the library selector to create another library. **Settings → General** lets you open, duplicate, rename or delete a library. Every library can be renamed. To remove the last one, first create another working library. Deleting the active library opens another one and moves the removed directory outside the active set. Full backups exclude removed libraries.

## Add, edit and delete

- Choose **New item**, the empty card at the end of the gallery, or **Ctrl+N**. The button uses your library terminology and can show a selected type. Choose a type and enter a title. Alternative titles participate in search and duplicate detection.
- **Add files…** proposes one record per selected file or folder. Choose a type, review the titles and remove unwanted rows. You can create up to 500 records in one undoable operation. Selecting a folder adds a link to it. Its contents are not catalogued.
- On **Details**, add a cover and metadata. Calendar fields accept a year, month or full date, such as `2026`, `03/2026` or `15/03/2026`. Use **More genres** to choose additional genres when available.
- On **Personal**, set favorites, bookmarks, tags and ratings. The outline star clears a rating. The five filled-star buttons select one through five stars. Changes in the editor wait for Save. Clicking a star in the details panel saves immediately.
- Select a card and choose **Edit** or **Ctrl+E**. In the table, hover over a supported cell and use its pencil for a quick change. Save or cancel the pending edit before switching libraries.
- **Create copy** assigns an independent record ID. Both records initially refer to the same artwork and media.
- To delete an existing record, choose **Edit → Delete** at the bottom left and confirm. Unsaved edits are discarded. The record goes to **Settings → Catalogue → Recycle bin**. Select it there and choose **Restore selected**, or undo the deletion. Original files stay in place.

## Alternative titles and tags

Open **Edit → Details → Add alternative title** for each translation, transcription or earlier name. Choose a suggested tag or type any number of your own in **Title tags**, separated by commas. Tags are optional. A tag can contain spaces. Click a suggested tag again to clear it, or edit the text directly.

For a book titled **Snow Country**, you could add these names.

| Alternative title | Title tags |
| --- | --- |
| 雪国 | Original, Japanese |
| Yukiguni | Romaji, Hepburn |
| Snow Country | English, Published title |
| Снежная страна | Russian, Translation |

- Each name keeps its own tags. The first three shortcuts are always available. Up to three more come from frequently used tags in this library.
- To label the same spelling as the main title, enter it as a tagged alternative. Repeated alternative spellings merge their tags on save, ignoring case and surrounding spaces. The first spelling is retained.
- Use the × on a row to remove that name and its tags from the draft. Save to commit, or cancel to keep the previous version. Deleting a name leaves other names and the primary title intact.
- Search for **Hepburn** or **Snow Romaji**. The gallery and table show the matching spelling with its tags. **Search libraries** also identifies a matching name. Duplicate detection uses the spellings. Title tags remain separate from personal tags such as **Read later**.

## Files and editions

On a record with no editions, the **Assign files & editions** button opens the assignment tab directly. Use **Files & editions → Add edition** for each translation, release or media bundle. Name it, enable the relevant checkboxes and choose paths for Folder, Video, Audio, Image or Other. Use Other for executables and arguments. Turning a kind off keeps its path but excludes it from opening and path checks.

Select the edition and, when more than one assignment is enabled, the target in its details panel. Changing the rating or bookmark preserves the selected target as long as it still exists. **Open** follows the chosen target. The folder icon opens the assigned folder or the containing directory. Configure an external application or the Windows default, image gallery or manga reader in the type settings.

Double-click a record for the preferred action. Explicit files take precedence. For a folder, SCM looks at the top level for a unique executable, then a video, images or an archive. If more than one candidate of the preferred kind exists, assign the intended file directly. Check the destination and arguments before approving a program launch.

The reader supports image files and supported unencrypted ZIP/CBZ, RAR/CBR and 7z/CB7 archives. Use the arrow keys or Page Up and Page Down to navigate. F11 toggles fullscreen. Escape leaves fullscreen. For a long strip, choose Continuous in the fit menu.

## Browse and change several records

**Ctrl+K** focuses search. Use the sidebar or **Filters** to narrow results. Multiple checked values within one category match any selected value. Different categories must all match. Sort and group work with typed custom fields. Separate type labels distinguish fields that happen to have different definitions.

- **Saved views → +** captures the search, filters, grouping, sorting and view mode. If an entry disappears, review the warning before opening a view with missing filters.
- **Search libraries** searches active records across your libraries. Use at least two characters. All words must match. Open a result to switch to its library. Refine the query if the results reach 100 per library. A warning identifies libraries that could not be read.
- **Bulk edit** starts with the filtered results. Choose a field and select individual rows or all eligible records. Changing to an incompatible field disables Apply until the selection matches. Check the selected count and confirm. Use **Ctrl+Z** to undo the batch and **Ctrl+Y** to redo it.

## Customize the library

Open **Settings** with **Ctrl+,**. Use **Find settings** to locate a section. Unchanged settings show **Close**. After editing you can move between tabs and use **Apply** to commit the draft or **Discard** to abandon it. Finish the draft before starting an independent action such as restoring a backup.

1. In **General**, edit the two collection names. In **Templates**, customize the starting settings for future libraries. Duplicate a built-in template to create one you can rename or delete. Restoring a built-in template only affects future libraries.
2. Open the type tab, named **Items**, **Games** or your chosen plural. Select a type. Starter and custom fields can be hidden, retyped or removed. Use the pencil to change the displayed caption while preserving the field key. Hidden fields keep their values and validation rules. Removing a field detaches its definition and preserves existing values.
3. Choose **Caption** for names, **Text** for notes, **Value** for numbers with optional units, or Date, Checkbox, Image or Link. Duration accepts seconds or a time such as `01:20:30`. Progress takes 0–100. List controls support single and multiple choices.
4. To link profiles, open **Custom Lists** and create a list such as Studios. Add entries and profile fields. Entry profiles cannot contain nested custom lists. In the type editor, add a Custom List field, choose Studios and apply. A simple list supplies local choices without profiles.
5. Enable **Show in sidebar** for the list. Click an entry name to open its profile or click the count to filter the catalogue. Rename entries through Settings to update linked records together. Clear references, including those in recycled records, before deleting a linked entry.
6. The accent pencil in the sidebar opens a compact sidebar editor. **Layout** controls card width, fields, cover shape, continuous scrolling and presets. **Appearance** controls the theme. **Shortcuts** changes or disables default shortcuts. Hover over controls with help for about two seconds.

## Troubleshooting

| Symptom | Action |
| --- | --- |
| A record seems missing | Check the active library, reset filters, then check the recycle bin. |
| A field cannot be retyped | Review existing values, including recycled records. A date field must contain a supported date or be empty. |
| A file will not open | Verify the edition, enabled target and collection folder. Run **Catalogue → Check assigned paths**. |
| A saved library cannot be searched | Reconnect storage, open the library directly and follow [recovery instructions](DATA.md). |
| Window placement is wrong | Use the window reset in Layout and apply. |

See [Storage, exchange and recovery](DATA.md) before moving data or restoring a backup.
