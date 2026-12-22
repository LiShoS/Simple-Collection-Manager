'use strict';
async function storageReview() {
  const info = await rpc('storageStats'),
    h = info.history,
    a = info.artwork,
    db = info.database;
  const b = modal('Storage maintenance', state.profile);
  const mb = (n) => (n / 1048576).toLocaleString(undefined, { maximumFractionDigits: 1 }) + ' MiB';
  const keep = E('input', {
    type: 'number',
    min: 0,
    max: 1000000,
    value: 500,
    'aria-label': 'Recent applied operations to retain',
  });
  const abandoned = E('input', { type: 'checkbox' });
  b.append(
    section(
      'Metadata history',
      E('p', { text: `${h.Applied} applied · ${h.Undone} available for redo · ${h.Abandoned} abandoned` }),
      E('label', { class: 'muted', text: 'Keep recent applied operations' }),
      keep,
      E('label', {}, abandoned, ' Remove abandoned branches'),
      E('p', {
        class: 'muted',
        text: 'All redo entries are preserved. A verified database safety copy is created before trimming; existing data and artwork are unchanged. SQLite can reuse freed pages.',
      }),
      btn('Trim history…', async () => {
        const n = Number(keep.value);
        if (!keep.value.trim() || !Number.isInteger(n) || n < 0 || n > 1000000)
          throw new Error('Enter a whole number between 0 and 1,000,000.');
        if (
          !(await confirmAction(
            'Trim metadata history?',
            `Keep the latest ${n} applied operations and every redo entry. Older history will no longer be undoable without restoring the safety backup.`,
            'Trim history'
          ))
        )
          return;
        const result = await rpc('trimHistory', { keep: n, removeAbandoned: abandoned.checked });
        if (result.Removed)
          await confirmAction(
            'History trimmed',
            `${result.Removed} entries removed. Safety copy: ${result.BackupPath}`,
            'OK'
          );
        else toast('No history entries need trimming.');
        await storageReview();
      })
    ),
    section(
      'Database size',
      E('p', { text: mb(db.Bytes) + ' total · ' + mb(db.ReusableBytes) + ' reusable pages' }),
      E('p', {
        class: 'muted',
        text: `Compacting returns free pages to disk. It preserves your ${units()}, history, artwork and safety copies.`,
      }),
      btn(
        'Compact database…',
        async () => {
          if (
            !(await confirmAction(
              'Compact the database?',
              'Allow up to ' +
                mb(db.Bytes * 2) +
                ' of temporary free disk space. Keep the application open until this finishes.',
              'Compact'
            ))
          )
            return;
          const after = await rpc('compactDatabase');
          await storageReview();
          toast('Database size changed from ' + mb(db.Bytes) + ' to ' + mb(after.Bytes) + '.');
        },
        '',
        { disabled: db.ReusableBytes === 0 }
      )
    ),
    section(
      'Managed artwork',
      E('p', { text: `${a.Files} images · ${mb(a.Bytes)}` }),
      E('p', { text: `${a.UnreferencedFiles} potential unused images · ${mb(a.UnreferencedBytes)}` }),
      E('p', {
        class: 'muted',
        text: `Checked ${a.Databases} local catalogues and database backups, including history, recycle bins and custom list entries. External backups may still reference unused images. Nothing is deleted or moved.`,
      })
    )
  );
  const issues = [
    ...(a.Missing || []).map((ref) => ['Missing', ref]),
    ...(a.Damaged || []).map((ref) => ['Corrupt', ref]),
  ];
  if (issues.length) {
    const picker = select(
      issues.map(([label, ref]) => ({ label: label + ' · ' + ref.slice(12), value: ref })),
      issues[0][1],
      () => {},
      { 'aria-label': 'Managed image to repair' }
    );
    b.append(
      section(
        'Repair managed artwork',
        E('p', {
          text:
            issues.length +
            ' image(s) need attention. Choose the exact original file to repair all references to that image.',
        }),
        picker,
        btn('Repair from original…', async () => {
          if (await rpc('repairArtwork', { reference: picker.value })) {
            await storageReview();
            toast('Image restored');
          }
        })
      )
    );
  } else
    b.append(E('p', { class: 'muted', text: 'All managed artwork references and file hashes verified.' }));
  footer(
    btn('Back to settings', () => openSettings('Catalogue')),
    btn('Close', requestClose)
  );
}
function visibleProfileValues(fields,profile) {
  return visibleExtras(fields).flatMap(name=>{
    const stored=Object.entries(profile.Custom||{}).find(([key])=>same(key,name));
    return stored && stored[1] ? [[name,stored[1]]] : [];
  });
}
function partyPage(role, name) {
  if (state?.nativePopups && !$('modal').open) return launchPopup('party', { role, name });
  const p = partyProfile(role, name),
    items = works.filter(w=>listFacet(w,role).some(v=>same(v,name)));
  const list=state.preferences.CustomLists[role];
  const b = modal(name, `${nameFor[role] || list.Name} profile · ${counted(items.length, 'associated ')}`);
  b.append(
    section(
      'Profile information',
      creditArtwork(role, name, p),
      !visibleExtras(list.Fields).length ? txt('Add profile fields in Settings → Custom Lists.','muted') : null,
      E(
        'dl',
        {},
        visibleProfileValues(list.Fields,p).map(([k,v])=>[
          E('dt',{text:fieldLabel(list.Fields,k,human(k))}), E('dd',{},typedDetails(ruleFor(list.Fields,k),v,k)||txt(v))
        ])
      ),
      btn('Edit profile', () => editParty(role, name, () => partyPage(role, name)), 'primary')
    ),
    section(
      'Associated '+units(),
      toolTable(
        ['Title', 'Release', 'Type', 'Status'],
        items.map((w) => [title(w), displayDate(w.Date), w.Type, w.Status]),
        (i) => {
          if (state?.popup) {
            safe(async () => {
              await rpc('popupNavigate', { id: items[i].Id, nav: {} });
              closeNow();
            });
            return;
          }
          closeNow();
          nav = {};
          personal = '';
          query = '';
          $('search').value = '';
          page = 0;
          selected = items[i].Id;
          detailsOpen = true;
          renderAll();
          const idx = grouped(viewRows)
            .flatMap((x) => x[1])
            .findIndex((w) => w.Id === selected);
          page = Math.max(0, Math.floor(idx / (state.preferences.Gallery ? PAGE : TABLE_PAGE)));
          renderAll();
        }
      )
    )
  );
  footer(
    btn('Close', closeNow),
    btn(
      `Show ${units()} in library`,
      async () => {
        if (state?.popup) {
          await rpc('popupNavigate', { nav: { [role]: name } });
          closeNow();
          return;
        }
        closeNow();
        nav = { [role]: name };
        personal = '';
        query = '';
        $('search').value = '';
        page = 0;
        renderAll();
      },
      'primary'
    )
  );
}
function editParty(role, name, back) {
  const p = clone(partyProfile(role, name));
  const b = modal('Edit ' + (nameFor[role]?.toLowerCase() || state.preferences.CustomLists[role].Name) + ' profile', name);
  const fields = state.preferences.CustomLists?.[role]?.Fields;
  b.append(
    creditArtworkEditor(role, name, p),
    E('div',{class:'grid-2 entry-values'},visibleExtras(fields).map(k=>customControl(fields,p,k)))
  );
  footer(
    btn('Cancel', async () => {
      if (
        !modalDirty ||
        (await confirmAction('Discard changes?', 'The profile has unsaved edits.', 'Discard'))
      )
        back();
    }),
    btn(
      'Save profile',
      async () => {
        if (await mutation('party', { role, name, profile: p })) {
          modalDirty = false;
          back();
          toast('Profile saved');
        }
      },
      'primary'
    )
  );
}
const TOOL_PAGE = 100;
function toolTable(headers, rows, onChoose, checks, onCheck) {
  const widget = E('div', { class: 'stack tool-paged' }),
    container = E('div', { class: 'tool-table' }),
    pager = E('div', { class: 'row tool-pager' });
  let pg = 0;
  const max = Math.max(1, Math.ceil(rows.length / TOOL_PAGE));
  function draw() {
    const table = E(
        'table',
        {},
        E(
          'thead',
          {},
          E(
            'tr',
            {},
            checks ? E('th', { text: 'Select' }) : null,
            headers.map((x) => E('th', { text: x }))
          )
        )
      ),
      body = E('tbody');
    rows.slice(pg * TOOL_PAGE, (pg + 1) * TOOL_PAGE).forEach((cols, offset) => {
      const i = pg * TOOL_PAGE + offset;
      const tr = E(
        'tr',
        onChoose
          ? {
              class: 'work-row',
              tabindex: '0',
              on: {
                click: () => safe(() => onChoose(i)),
                keydown: (e) => {
                  if (e.key === 'Enter') safe(() => onChoose(i));
                },
              },
            }
          : {}
      );
      if (checks)
        tr.append(
          E(
            'td',
            {},
            E('input', {
              type: 'checkbox',
              checked: checks.has(i),
              'aria-label': `Select ${cols[0]}`,
              on: {
                change: (e) => {
                  e.target.checked ? checks.add(i) : checks.delete(i);
                  onCheck?.();
                },
              },
            })
          )
        );
      for (const col of cols) tr.append(E('td', { text: col ?? '' }));
      body.append(tr);
    });
    table.append(body);
    clear(container, table);
    clear(
      pager,
      btn(
        'Previous',
        () => {
          pg--;
          draw();
        },
        '',
        { disabled: pg === 0 }
      ),
      txt(`Page ${pg + 1} / ${max} · ${rows.length} rows`, 'muted'),
      btn(
        'Next',
        () => {
          pg++;
          draw();
        },
        '',
        { disabled: pg >= max - 1 }
      )
    );
    pager.hidden = max < 2;
  }
  widget.append(container, pager);
  draw();
  return widget;
}
async function switchProfile(name) {
  if (name === state.profile) return;
  if (quickEdit?.dirty()) {toast('Save or cancel the pending edit before switching libraries.',true);return;}
  try {
    if (await mutation('switchProfile', { name, create: false })) {
      closeNow();
      detailsOpen = true;
      toast('Opened ' + name);
    }
  } finally {
    // Failed opens must not leave the selector pointing to a different catalogue.
    $('profileSelect').value = state.profile;
  }
}
function termFields(one, many, changed = () => {}) {
  const preview = E('div', { class: 'muted term-preview', 'aria-live': 'polite' });
  const singular = input(one, update, { maxlength: 40, required: true });
  const plural = input(many, update, { maxlength: 40, required: true });
  const element = E('div', { class: 'library-form' },
    E('div', { class: 'term-fields' }, field('Plural', plural), field('Singular', singular)), preview);
  function values() {
    return { singular: singular.value.trim(), plural: plural.value.trim() };
  }
  function update() {
    const v = values();
    preview.textContent = v.singular && v.plural
      ? 'New ' + noun(v.singular) + '  ·  All ' + noun(v.plural)
      : 'Enter both names. They can be the same.';
    changed(v);
  }
  function set(t) {
    singular.value = t.Singular;
    plural.value = t.Plural;
    update();
  }
  return { element, values, set, update, singular };
}
function createProfile() {
  if (state?.nativePopups && !$('modal').open) return launchPopup('newProfile');
  const templates = state.templates;
  let chosen = templates[0];
  const body = modal('New library', 'Choose a starting template. You can edit names and types later.', 'library-dialog');
  const name = input('', mark, { maxlength: 60, required: true, placeholder: 'Library name' });
  const terms = termFields(chosen.Singular, chosen.Plural, mark);
  const types = E('div', { class: 'muted' });
  const picker = select(templates.map((t) => t.Name), chosen.Name, (value) => {
    chosen = templates.find((t) => t.Name === value);
    showTemplate();
  }, { 'aria-label': 'Collection template' });
  function mark() {
    modalDirty = !!name.value.trim() || chosen !== templates[0] ||
      terms.values().singular !== chosen.Singular || terms.values().plural !== chosen.Plural;
  }
  function showTemplate() {
    terms.set(chosen);
    types.textContent = chosen.Types.length ? 'Starting types · ' + chosen.Types.join(', ') : 'No starting types or optional fields. Add your own after creation.';
  }
  async function submit() {
    if (!name.value.trim()) throw new Error('Enter a library name.');
    const values = terms.values();
    if (!values.singular || !values.plural) throw new Error('Enter both names.');
    const data = { name: name.value.trim(), create: true, template: chosen.Name, ...values };
    if (await mutation('switchProfile', data)) {
      modalDirty = false;
      closeNow();
      toast('Created ' + data.name);
    }
  }
  body.append(E('div', { class: 'library-form' }, field('Library name', name),
    field('Collection template', picker), terms.element, types));
  footer(btn('Cancel', requestClose), btn('Create library', submit, 'primary'));
  showTemplate();
  name.focus();
}
function bulk() {
  if (state?.nativePopups && !$('modal').open) return launchPopup('bulk');
  const items = viewRows.slice(),
    checked = new Set();
  const b = modal('Bulk metadata editing', counted(items.length) + ' in the current view');
  const types = unique(items.map(w => w.Type));
  const fields = [];
  const definitions = new Map();
  function add(id, label, options = {}) {
    fields.push({value:id, label});
    definitions.set(id, {field:id, label, ...options});
  }
  for (const {key, label} of state.optionalFields) {
    const visible = types.filter(type => {
      const cfg = editorFor(type);
      return cfg?.VisibleFields.includes(key) && !cfg.RemovedFields?.includes(key);
    });
    const native = visible.filter(type => !editorFor(type).BuiltIns?.[key]);
    if (native.length && !['RJ','RE','Notes'].includes(key)) {
      const names = unique(native.map(type => fieldLabel(editorFor(type), key, label, true)));
      const title = names.length === 1 ? names[0] : label;
      const scope = {types:native.map(choiceKey)};
      if (key === 'Genre') {
        add('GenreAdd', 'Genres — add', scope);
        add('GenreRemove', 'Genres — remove', scope);
        add('Genre', 'Genres — replace all', scope);
      } else add(key, title, scope);
    }
    for (const type of visible) {
      const cfg = editorFor(type);
      const rule = cfg.BuiltIns?.[key];
      if (!rule || rule.Kind === 'Image') continue;
      add('@builtin:' + key + '~' + type, fieldLabel(cfg, key, label, true) + ' (' + type + ')',
        {field:'@builtin:' + key, rule, types:[choiceKey(type)]});
    }
  }
  for (const [id,label] of [
    ['Type','Type'], ['Status','Status'], ['Rating','Rating'], ['Favorite','Favorite'],
    ['Bookmark','Bookmark'], ['TagsAdd','Tags — add'], ['TagsRemove','Tags — remove'], ['TagsReplace','Tags — replace'],
  ]) add(id,label);
  for (const f of catalogueFields.values()) {
    if (f.kind === 'Image' || !types.some(type => f.types.includes(choiceKey(type)))) continue;
    add(f.key, f.label, {
      field:'@custom:' + f.storageKey, types:f.types,
      rule:ruleFor(editorFor(f.types[0]), f.storageKey) || {Kind:'Caption'},
    });
  }
  let key = fields[0].value, value = '';
  const count = txt('', 'muted');
  const apply = btn('Apply to selected', commitBulk, 'primary');
  function eligible(w) {
    const scope = definitions.get(key).types;
    return !scope || scope.includes(choiceKey(w.Type));
  }
  function refreshSelection() {
    const incompatible = [...checked].filter(i => !eligible(items[i])).length;
    count.textContent = counted(checked.size, 'selected ') +
      (incompatible ? ' · ' + incompatible + ' unavailable for this field. Select matching types only.' : '');
    apply.disabled = !checked.size || !!incompatible;
  }
  const holder = E('div'),
    valueField = E('div', { class: 'field' }, txt('New value', 'field-label'));
  function drawValue() {
    refreshSelection();
    const definition = definitions.get(key);
    if (definition.rule) {
      clear(valueField, typedControl(definition.rule, definition.label, value, v => value = v));
      return;
    }
    if (key === 'Favorite' || key === 'Bookmark') {
      clear(valueField, txt('New value','field-label'), select([
        {value:'',label:'Choose a value'}, {value:'true',label:'Yes'}, {value:'false',label:'No'},
      ], value, v => value = v, {'aria-label':'New value'}));
      return;
    }
    if (key === 'Rating') {
      clear(valueField, txt('New rating', 'field-label'),
        ratingControl(Number(value), (score) => (value = String(score)), value === ''));
      return;
    }
    let options = null;
    if (key === 'Type') options = state.choices.Type;
    else if (key.startsWith('Genre')) {
      const types = unique([...checked].map((i) => items[i].Type));
      options = types.length
        ? genreOptions(types[0]).filter((g) => types.every((t) => genreOptions(t).some((x) => same(x, g))))
        : [];
    }
    if (options) {
      if (value && !options.some((v) => same(v, value))) value = '';
      clear(
        valueField,
        txt('New value', 'field-label'),
        select(
          [
            {
              value: '',
              label: key === 'Genre' ? 'Clear all genres' : key === 'Type' ? 'Choose type' : 'Choose genre',
            },
            ...options,
          ],
          value,
          (v) => (value = v),
          { 'aria-label': 'New value' }
        )
      );
    } else
      clear(
        valueField,
        txt('New value', 'field-label'),
        input(value, (v) => (value = v), { 'aria-label': 'New value' })
      );
  }
  const draw = () => {
    clear(
      holder,
      toolTable(
        ['Title', 'Type', 'Artist', 'Status'],
        items.map((w) => [title(w), w.Type, w.Creator, w.Status]),
        null,
        checked,
        () => {
          refreshSelection();
          if (key.startsWith('Genre')) drawValue();
        }
      )
    );
    drawValue();
  };
  draw();
  b.append(
    E(
      'div',
      { class: 'grid-2' },
      field(
        'Field',
        select(
          fields,
          key,
          (v) => {
            key = v;
            value = '';
            drawValue();
          },
          { 'aria-label': 'Field' }
        )
      ),
      valueField
    ),
    E('p', {
      class: 'muted',
      text: 'Dates accept DD/MM/YYYY, MM/YYYY or YYYY. Separate tags with commas. You can undo the entire edit in one step.',
    }),
    row(
      btn('Select all', () => {
        checked.clear();
        items.forEach((w, i) => { if (eligible(w)) checked.add(i); });
        draw();
      }),
      btn('Clear selection', () => {
        checked.clear();
        draw();
      })
    ),
    holder
  );
  b.insertBefore(count, holder);
  footer(btn('Cancel', closeNow), apply);
  async function commitBulk() {
    if (!checked.size || [...checked].some(i => !eligible(items[i]))) throw new Error('Select matching records.');
    if (['GenreAdd','GenreRemove'].includes(key) && !value) throw new Error('Choose a genre.');
    if (key === 'Rating' && value === '') throw new Error('Choose a rating or clear the rating.');
    if (key === 'Type' && !value) throw new Error('Choose a type.');
    if (['Favorite','Bookmark'].includes(key) && !value) throw new Error('Choose Yes or No.');
    const definition = definitions.get(key);
    const prepared = key === 'Date' || definition.rule?.Kind === 'Date' ? parseEuropeanDate(value) : value;
    if (prepared === null) throw new Error('Enter DD/MM/YYYY, MM/YYYY or YYYY.');
    const verb = prepared === '' ? 'Clear' : 'Update';
    if (!(await confirmAction('Apply bulk edit?', verb + ' “' + definition.label + '” for ' + counted(checked.size, 'selected ') + '?', 'Apply'))) return;
    if (await mutation('bulk', {
      ids:[...checked].map(i => items[i].Id), field:definition.field, value:prepared,
    })) {
      closeNow();
      toast('Bulk edit saved');
    }
  }
}
async function duplicates() {
  const data = await rpc('duplicates'),
    list = data.flatMap((g) => g.Works.map((w) => ({ w, reason: g.Reason })));
  const b = modal('Possible duplicates', `${data.length} matching keys · suggestions only`);
  b.append(
    E('p', {
      class: 'muted',
      text: 'Exact normalized titles or identifiers. No automatic merging or deletion.',
    }),
    list.length
      ? toolTable(
          ['Reason', 'Title', 'Date', 'Type'],
          list.map((r) => [r.reason, title(r.w), displayDate(r.w.Date), r.w.Type]),
          (i) => openEditor(list[i].w)
        )
      : E('p', { text: 'No matching duplicate keys.' })
  );
  footer(
    btn('Back to Settings', () => openSettings('Catalogue')),
    btn('Check again', duplicates)
  );
}
async function paths() {
  const items = await rpc('paths');
  const b = modal('Assigned file paths', `${items.length} missing or inaccessible assignments`);
  b.append(
    E('p', {
      class: 'muted',
      text: 'Only manually assigned paths are checked. No directory scanning or media modification.',
    }),
    items.length
      ? toolTable(
          [singularLabel(), 'Field', 'Path', 'Reason'],
          items.map((r) => [title(r.Work), r.Field, r.Path, r.Reason]),
          (i) => openEditor(items[i].Work)
        )
      : E('p', { text: 'No broken assigned paths found.' })
  );
  footer(
    btn('Back to Settings', () => openSettings('Catalogue')),
    btn('Check again', paths)
  );
}
async function trash() {
  const items = await rpc('trash'),
    checked = new Set();
  const b = modal('Recycle bin', `${items.length} deleted catalogue records`);
  b.append(
    E('p', {
      class: 'muted',
      text: 'Original media files are unaffected. Restore selected catalogue records.',
    }),
    items.length
      ? toolTable(
          ['Title', 'Type', 'Release'],
          items.map((w) => [title(w), w.Type, displayDate(w.Date)]),
          null,
          checked
        )
      : E('p', { text: 'The recycle bin is empty.' })
  );
  footer(
    btn('Back to Settings', () => openSettings('Catalogue')),
    btn(
      'Restore selected',
      async () => {
        if (!checked.size) throw new Error('Select records to restore.');
        await mutation('recover', { ids: [...checked].map((i) => items[i].Id) });
        await trash();
      },
      'primary',
      { disabled: !items.length }
    )
  );
}
async function replayHistory(redo) {
  return mutation(redo ? 'redo' : 'undo', {}, (next) =>
    toast(
      next?.operationApplied === false
        ? redo
          ? 'Nothing to redo.'
          : 'Nothing to undo.'
        : redo
          ? 'Redo completed'
          : 'Undo completed'
    )
  );
}
async function history(workId = '', before = 0) {
  if (state?.nativePopups && !$('modal').open) return launchPopup('history', { workId });
  const entries = await rpc('history', { workId, before }),
    older = entries.length > 100,
    items = entries.slice(0, 100);
  const b = modal(
    'Metadata change history',
    items.length + ' transactions on this page' + (older ? ' · more available' : '')
  );
  const desc = E('pre', { class: 'history-detail', text: 'Select an operation to see changed values.' });
  const controls = E('div', { class: 'row tool-pager', hidden: true });
  let loading = false;
  async function showDetails(entry, offset = 0) {
    if (loading) return;
    loading = true;
    try {
      const detail = await rpc('historyDetail', { entry: entry.Id, workId, offset });
      if (!desc.isConnected) return;
      desc.textContent = historyText(detail);
      desc.scrollTop = 0;
      controls.hidden = !offset && !detail.HasMore;
      clear(
        controls,
        btn('Previous changes', () => showDetails(entry, Math.max(0, offset - 50)), '', {
          disabled: !offset,
        }),
        txt(offset + 1 + '–' + (offset + detail.Changes.length) + ' of ' + entry.Count, 'muted'),
        btn('Next changes', () => showDetails(entry, offset + detail.Changes.length), '', {
          disabled: !detail.HasMore,
        })
      );
    } finally {
      loading = false;
    }
  }
  b.append(
    items.length
      ? toolTable(
          ['Time (UTC)', 'Operation', 'State', 'Records'],
          items.map((e) => [e.Time, historyLabel(e.Label), e.State, e.Count]),
          (i) => showDetails(items[i])
        )
      : E('p', { text: 'No recorded changes.' }),
    controls,
    desc
  );
  footer(
    btn('Newest', () => history(workId), '', { disabled: !before }),
    btn('Older', () => history(workId, items.at(-1).Id), '', { disabled: !older }),
    btn('Close', closeNow),
    workId
      ? null
      : btn('Undo last catalogue change', async () => {
          await replayHistory(false);
          await history();
        }),
    workId
      ? null
      : btn('Redo catalogue change', async () => {
          await replayHistory(true);
          await history();
        })
  );
}
function historyLabel(label) {
  if (label === 'Add item') return 'Add ' + unit();
  if (label === 'Import items') return 'Import ' + units();
  return label;
}
function historyText(entry) {
  const out = [];
  if (entry.CatalogueBefore && entry.CatalogueAfter) {
    const a = JSON.parse(entry.CatalogueBefore),
      v = JSON.parse(entry.CatalogueAfter);
    out.push('Catalogue settings');
    for (const k of unique([...Object.keys(a), ...Object.keys(v)]))
      if (JSON.stringify(a[k]) !== JSON.stringify(v[k]))
        out.push(human(k) + ': ' + JSON.stringify(a[k]) + ' → ' + JSON.stringify(v[k]));
    out.push('');
  }
  const display = (v) => (v == null ? '—' : typeof v === 'string' ? v : JSON.stringify(v));
  for (const c of entry.Changes) {
    const old = c.Before.Payload ? JSON.parse(c.Before.Payload) : null,
      now = c.After.Payload ? JSON.parse(c.After.Payload) : null;
    out.push(title(now || old || {}));
    if (c.Before.Deleted !== c.After.Deleted)
      out.push(c.After.Deleted ? 'Moved to recycle bin' : 'Restored from recycle bin');
    for (const k of unique([...Object.keys(old || {}), ...Object.keys(now || {})])) {
      if (['Id', 'Year'].includes(k)) continue;
      const a = old?.[k],
        v = now?.[k];
      if (JSON.stringify(a) !== JSON.stringify(v))
        out.push(human(k) + ': ' + display(a) + ' → ' + display(v));
    }
    out.push('');
  }
  return out.join('\n');
}

async function importPreview() {
  const p = await rpc('importPreview');
  if (!p) return;
  if (!p.count) {
    toast('No records found');
    return;
  }
  const b = modal('Import catalogue', `${p.count} valid records ready to import`);
  modalCloseHook = () => rpc('importCancel');
  b.append(
    E('p', {
      class: 'muted',
      text: 'Review the first 100 rows. Import creates new records in one transaction; existing records are not overwritten. Duplicate detection is available afterwards.',
    }),
    toolTable(
      ['Title', 'Release', 'Type', 'Artist'],
      p.rows.map((w) => [title(w), displayDate(w.Date), w.Type, w.Creator])
    )
  );
  footer(
    btn('Cancel', closeNow),
    btn(
      `Import ${counted(p.count)}`,
      async () => {
        if (await mutation('importCommit')) {
          modalCloseHook = null;
          closeNow();
          toast(`${counted(p.count)} imported`);
        }
      },
      'primary'
    )
  );
}
function statistics() {
  const b = modal('Collection statistics', state.profile);
  const summary = E(
    'div',
    { class: 'stats' },
    [
      ['All ' + units(), works.length],
      ['Owned', works.filter((w) => same(w.Status, 'Owned')).length],
      ['Favorites', works.filter((w) => w.Favorite).length],
      ['Missing', works.filter((w) => same(w.Status, 'Missing')).length],
    ].map(([k, v]) => E('div', { class: 'stat' }, E('strong', { text: v }), txt(k)))
  );
  const breakdown = (key) => toolTable([nameFor[key] || key, typeLabel()], statisticsRows(works, key));
  b.append(
    summary,
    section(`By ${unit()} type`, breakdown('Type')),
    section('By collection status', breakdown('Status'))
  );
  footer(btn('Back to Settings', () => openSettings('Catalogue')));
}


async function batchAdd() {
  if (quickEdit?.dirty()) { toast('Save or cancel the pending edit first.', true); return; }
  if (!state.choices.Type.length) { toast('Create a type first.', true); return; }
  const body = modal('Add selected files or folders', 'Each selected path creates one ' + unit() + '. Review the titles before creating them.', 'tall');
  const records = [];
  let type = state.choices.Type[0];
  const list = E('div', {class:'batch-list'});
  const summary = txt('', 'muted');
  const create = btn('Create records', async () => {
    if (!records.length) throw new Error('Choose at least one path.');
    if (records.some(r => !r.title.trim())) throw new Error('Enter all titles.');
    const items = records.map(r => ({
      PrimaryTitle:r.title.trim(), Type:type, Status:'Owned',
      Editions:[createEdition(type, r.path, r.folder)],
    }));
    if (await mutation('batchCreate', {items})) {
      closeNow();
      toast(counted(items.length) + ' created');
    }
  }, 'primary');
  function draw() {
    modalDirty = records.length > 0;
    create.disabled = !records.length;
    summary.textContent = records.length ? records.length + ' of 500 selected' : 'Choose files or folders to begin.';
    clear(list, ...records.map((r, i) => E('div', {class:'batch-row'},
      input(r.title, v => r.title = v, {'aria-label':'Title ' + (i + 1)}),
      E('span', {class:'muted', text:r.path, title:r.path}),
      iconButton('remove', 'Remove ' + r.title, () => { records.splice(i, 1); draw(); })
    )));
  }
  async function pick(kind) {
    const paths = await rpc('choosePath', {kind, absolute:false});
    if (!Array.isArray(paths)) return;
    const seen = new Set(records.map(r => r.path.toLowerCase()));
    const additions = [];
    for (const path of paths) {
      const key = path.toLowerCase();
      if (seen.has(key)) continue;
      seen.add(key);
      const name = path.split(/[\\/]/).filter(Boolean).at(-1) || path;
      const folder = kind === 'folders';
      additions.push({path, folder, title:folder ? name : name.replace(/\.[^.]+$/, '') || name});
    }
    if (records.length + additions.length > 500) throw new Error('Add at most 500 records in one operation.');
    records.push(...additions);
    draw();
    if (paths.length > additions.length) toast('Skipped paths already selected.');
  }
  body.append(field('Type', select(state.choices.Type, type, v => type = v)),
    row(btn('Choose files…', () => pick('files')), btn('Choose folders…', () => pick('folders'))), summary, list);
  draw();
  footer(btn('Cancel', requestClose), create);
}

async function searchLibraries() {
  if (quickEdit?.dirty()) { toast('Save or cancel the pending edit first.', true); return; }
  const body = modal('Search libraries', 'Find titles, people, tags and other metadata across your libraries.');
  const result = E('div', {class:'stack', 'aria-live':'polite'});
  const term = input(query, () => {}, {placeholder:'Search titles, people, tags…', 'aria-label':'Search all libraries'});
  const submit = btn('Search', search, 'primary');
  function resultButton(r) {
    const button = btn('', () => openResult(r), 'library-result');
    button.append(E('strong', { text: r.PrimaryTitle, dir: 'auto' }));
    if (r.MatchedTitle) button.append(txt(titleDescription(r.MatchedTitle), 'result-alternative'));
    button.append(txt(r.Library + ' · ' + r.Type, 'muted'));
    return button;
  }
  async function openResult(r) {
    if (r.Library !== state.profile) await switchProfile(r.Library);
    if (r.Library !== state.profile) return;
    if (!byId.has(r.Id)) throw new Error('This record is no longer available.');
    if ($('modal').open) closeNow();
    reset();
    selected = r.Id;
    detailsOpen = true;
    edition = 0;
    const idx = grouped(rowsForView()).flatMap(x => x[1]).findIndex(w => w.Id === r.Id);
    if (idx >= 0) page = Math.floor(idx / (state.preferences.Gallery ? PAGE : TABLE_PAGE));
    renderAll();
    revealItem(r.Id, true);
  }
  async function search() {
    if (submit.disabled) return;
    const requested = term.value.trim();
    if (requested.length < 2) throw new Error('Enter at least two characters.');
    submit.disabled = true;
    $('modalNotice').hidden = true;
    clear(result, txt('Searching…', 'muted'));
    try {
      const {Matches, Unavailable, Limited} = await rpc('searchLibraries', {query:requested});
      if (!result.isConnected || term.value.trim() !== requested) { clear(result); return; }
      const summary = Matches.length === 0 ? 'No matches. Try a different title, name or tag.'
        : Matches.length === 1 ? '1 match' : Matches.length + ' matches';
      clear(result, txt(summary, 'muted'),
        Limited ? txt('Showing the first 100 matches per library. Refine the search to see more.', 'muted') : null,
        Unavailable.length ? txt('Could not search these libraries — ' + Unavailable.join(', '), 'field-note') : null,
        ...Matches.map(resultButton));
    } catch (error) {
      clear(result);
      throw error;
    } finally { submit.disabled = false; }
  }
  body.append(E('div', { class: 'library-search-bar' }, term, submit), result);
  term.onkeydown = e => {
    if (e.key === 'Enter' && !e.isComposing) { e.preventDefault(); safe(search); }
  };
  term.focus();
  footer(btn('Close', closeNow));
}
