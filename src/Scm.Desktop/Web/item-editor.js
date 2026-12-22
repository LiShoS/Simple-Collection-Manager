'use strict';
async function openEditor(source, copy = false, initialType = '', sectionId = '') {
  if (quickEdit?.dirty()) {toast('Save or cancel the pending edit first.',true);return;}
  if (state?.nativePopups && !$('modal').open)
    return launchPopup('editor', { id: source?.Id || '', copy, initialType, section: sectionId });
  const draft = clone(source || (await rpc('newWork')));
  draft.Custom = Object.assign(Object.create(null), draft.Custom);
  draft.PrimaryTitle = source ? title(source) : '';
  if (copy) {
    draft.Id = (await rpc('newWork')).Id;
    draft.PrimaryTitle = 'Copy of ' + draft.PrimaryTitle;
  }
  let suggestedTags;
  let tab = sectionId === 'files' ? 'Files & editions' : 'Details';
  let dateText = displayDate(draft.Date);
  const draftGenres = new Map();
  if (!source) {
    if (!state.choices.Type.length) draft.Type = '';
    const requested = state.choices.Type.find((t) => same(t, initialType));
    if (requested) draft.Type = requested;
    else if (state.choices.Type.length && !state.choices.Type.includes(draft.Type))
      draft.Type = state.choices.Type[0];
  }
  const body = modal(
    copy ? 'Create copy' : source ? 'Edit ' + unit() : newItemLabel(initialType),
    'Catalogue metadata and local file assignments',
    'tall'
  );
  const tabs = E('div', { class: 'tabs' }),
    content = E('div');
  body.append(tabs, content);
  const set = (key, v) => {
    draft[key] = v;
    modalDirty = true;
  };
  function std(key, label = nameFor[key] || key, kind = 'text') {
    label = fieldLabel(typeConfig(),key,label,true);
    const override = typeConfig()?.BuiltIns?.[key];
    if (override) return typedControl(override,label,key==='Genre'?draft.Genres[0]||'':draft[key]||'',v=>{
      if (key==='Date') dateText=v;
      if (key==='Genre') set('Genres',v?[v]:[]);
      else set(key,v);
    });
    if (key === 'Date') {
      const d = input(
        dateText,
        (v) => {
          dateText = v;
          modalDirty = true;
          validate();
        },
        { 'aria-label': label, placeholder: 'DD/MM/YYYY', maxlength: 10, autocomplete: 'off' }
      );
      const picker = E('input', {
        type: 'date',
        'aria-label': 'Choose release date',
        class: 'calendar-input',
        value: isoDate(draft.Date) || '',
        on: {
          change: (e) => {
            dateText = displayDate(e.target.value);
            d.value = dateText;
            modalDirty = true;
            validate();
          },
        },
      });
      const cal = E('div', { class: 'calendar-button', title: 'Choose date' }, pictogram('calendar'), picker);
      const error = E('span', {
        class: 'date-error',
        hidden: true,
        text: 'Enter DD/MM/YYYY, MM/YYYY or YYYY.',
      });
      function validate() {
        const parsed = parseEuropeanDate(dateText);
        const invalid = parsed === null;
        d.setAttribute('aria-invalid', String(invalid));
        error.hidden = !invalid;
        if (!invalid) {
          draft.Date = parsed;
          picker.value = isoDate(parsed) || '';
        }
        return !invalid;
      }
      validate();
      const f = E(
        'div',
        { class: 'field' },
        txt(label, 'field-label'),
        E('div', { class: 'type-row date-row' }, d, cal),
        error
      );
      return f;
    }
    if (key === 'Genre') return genreControl(draft, set, render, label);
    const options = ['Creator', 'Developer', 'Circle', 'Type'].includes(key) ? state.choices[key] : null;
    let i;
    if (options) {
      const id = 'list-' + key;
      const dl = E(
        'datalist',
        { id },
        options.map((x) => E('option', { value: x }))
      );
      i = input(
        draft[key] || '',
        dirty((v) => (draft[key] = v)),
        { list: id }
      );
      const f = field(label, i);
      f.append(dl);
      return f;
    }
    if (kind === 'area')
      return field(
        label,
        area(
          draft[key] || '',
          dirty((v) => (draft[key] = v))
        )
      );
    return field(
      label,
      input(
        draft[key] || '',
        dirty((v) => (draft[key] = v))
      )
    );
  }
  function changeDraftType(v) {
    if (same(v, draft.Type)) return;
    const before = genreList(draft);
    draftGenres.set(draft.Type, before);
    const next = draftGenres.get(v) ?? before.filter((x) => genreOptions(v).some((g) => same(g, x)));
    set('Type', v);
    set('Genres', next);
    if (!source) {
      const caption = newItemLabel(v);
      $('modalTitle').textContent = caption;
      if (state?.popup) safe(() => rpc('popupTitle', { title: caption }));
    }
    render();
  }
  function typeConfig() {
    const cfg =
      state.typeConfig[draft.Type] ||
      Object.entries(state.typeConfig).find(([k]) => same(k, draft.Type))?.[1];
    if (!draft.Type) return emptyEditor();
    return cfg?.editor || { VisibleFields: state.optionalFields.map((f) => f.key), ExtraFields: [] };
  }
  function previewEditor() {
    return dropZone(
      section(
        'Preview images',
        E('p', {
          class: 'muted',
          text: 'Drop preview images here. Newly assigned images appear in the library after saving.',
        }),
        E(
          'div',
          { class: 'preview-editor-list' },
          draft.Previews.map((path, i) => {
            const savedIndex = source?.Previews?.indexOf(path) ?? -1;
            return E(
              'div',
              { class: 'preview-tile' },
              savedIndex >= 0
                ? E('img', {
                    src: `media/${encodeURIComponent(source.Id)}/${savedIndex}/thumb`,
                    alt: '',
                    on: { error: (e) => (e.target.hidden = true) },
                  })
                : null,
              txt(`${i + 1}.`, 'muted'),
              txt(path, 'path'),
              iconButton(
                'up',
                'Move preview up',
                () => {
                  [draft.Previews[i - 1], draft.Previews[i]] = [draft.Previews[i], draft.Previews[i - 1]];
                  modalDirty = true;
                  render();
                },
                { disabled: i === 0 }
              ),
              iconButton(
                'down',
                'Move preview down',
                () => {
                  [draft.Previews[i + 1], draft.Previews[i]] = [draft.Previews[i], draft.Previews[i + 1]];
                  modalDirty = true;
                  render();
                },
                { disabled: i === draft.Previews.length - 1 }
              ),
              iconButton('remove', 'Remove preview ' + (i + 1), () => {
                draft.Previews.splice(i, 1);
                modalDirty = true;
                render();
              })
            );
          })
        ),
        btn('Add images…', async () => {
          const a = await rpc('choosePath', { kind: 'images' });
          if (a) {
            draft.Previews = unique([...draft.Previews, ...a]);
            modalDirty = true;
            render();
          }
        })
      ),
      'images',
      (paths) => {
        draft.Previews = unique([...draft.Previews, ...paths.map((x) => x.path)]);
        modalDirty = true;
        render();
      }
    );
  }
  function render() {
    clear(
      tabs,
      ['Details', 'Organization & IDs', 'Files & editions', 'Personal', 'Custom fields'].map((t) =>
        btn(
          t,
          () => {
            tab = t;
            render();
          },
          t === tab ? 'active' : '',
          { 'aria-pressed': t === tab }
        )
      )
    );
    clear(content);
    const cfg = typeConfig(),
      visible = (k) => cfg.VisibleFields.includes(k);
    if (tab === 'Details') {
      const types = state.choices.Type.includes(draft.Type)
        ? state.choices.Type
        : [draft.Type, ...state.choices.Type].filter(Boolean);
      const t = select(
        types.length?types:[{value:'',label:'Create your first type →'}],
        draft.Type,
        (v) => {
          changeDraftType(v);
        },
        { 'aria-label': 'Type' }
      );
      const newType = btn('New type…', async () => {
        const name = await inlineName('New type');
        if (!name) return;
        await mutation('choice', { field: 'Type', op: 'add', name });
        changeDraftType(name);
      });
      content.append(
        section('Type', E('div', { class: 'type-row' }, t, newType)),
        section(
          'Details',
          E(
            'div',
            { class: 'grid-2 title-grid' },
            std('PrimaryTitle', 'Title'),
            field(
              'Collection status',
              select(
                unique([draft.Status, 'Owned', 'Missing', 'Incomplete', 'Upcoming', 'Unknown']),
                draft.Status,
                (v) => set('Status', v)
              )
            )
          ),
          alternativeTitleEditor(draft.AlternativeTitles, () => suggestedTags ??= titleTagSuggestions(works)),
          E(
            'div',
            { class: 'grid-3 editor-main' },
            ...['Creator', 'Developer', 'Circle', 'Date', 'Genre', 'Engine']
              .filter(visible)
              .map((k) => std(k))
          )
        ),
        visibleExtras(cfg).length
          ? section(
              'Additional details',
              E(
                'div',
                { class: 'grid-2' },
                visibleExtras(cfg).map((k) => customControl(cfg, draft, k))
              )
            )
          : null,
        section(
          'Cover',
          pathField(
            'Cover image',
            draft.Cover,
            'image',
            dirty((v) => (draft.Cover = v)),
            false,
            draft.Cover ? 'Change cover' : 'Add cover'
          ),
          draft.Cover
            ? iconButton('remove', 'Clear cover', () => {
                set('Cover', '');
                render();
              })
            : null
        ),
        previewEditor()
      );
    } else if (tab === 'Personal') {
      content.append(
        section(
          'Personal library',
          E(
            'div',
            { class: 'personal-grid personal-grid-fixed' },
            E(
              'div',
              { class: 'check-card' },
              check('Favorite', draft.Favorite, (v) => set('Favorite', v))
            ),
            E(
              'div',
              { class: 'check-card' },
              check('Bookmark', draft.Bookmark, (v) => set('Bookmark', v))
            ),
            E(
              'div',
              { class: 'field' },
              txt('Personal rating', 'field-label'),
              ratingControl(draft.Rating, (score) => set('Rating', score))
            )
          ),
          field(
            'Tags (comma separated)',
            input(
              draft.Tags.join(', '),
              dirty((v) => (draft.Tags = tokens(v)))
            )
          )
        )
      );
    } else if (tab === 'Organization & IDs') {
      content.append(
        section(
          'Organization and identifiers',
          E(
            'div',
            { class: 'grid-2' },
            ['Collection', 'Franchise', 'RJ', 'RE'].filter(visible).map((k) => std(k))
          ),
          visible('Notes') ? std('Notes', 'Notes', 'area') : null
        )
      );
      if (!['Collection', 'Franchise', 'RJ', 'RE', 'Notes'].some(visible))
        content.append(E('p', { class: 'muted', text: `No optional fields enabled for this ${unit()} type.` }));
    } else if (tab === 'Files & editions') {
      const editions = section(
        'Editions and translations',
        E('p', {
          class: 'muted',
          text: 'Drop files or folders here to create editions, or assign paths below.',
        }),
        draft.Editions.map((e, i) =>
          E(
            'div',
            { class: 'edit-row' },
            row(
              E('h3', { text: `Edition ${i + 1}` }),
              E('div', { class: 'spacer' }),
              btn(
                'Remove',
                () => {
                  draft.Editions.splice(i, 1);
                  modalDirty = true;
                  render();
                },
                'danger'
              )
            ),
            E(
              'div',
              { class: 'grid-3' },
              ...['Name', 'Language', 'Version'].map((k) =>
                field(
                  k,
                  input(
                    e[k],
                    dirty((v) => (e[k] = v))
                  )
                )
              )
            ),
            editionFields(e),
            field(
              'Edition notes',
              area(
                e.Notes,
                dirty((v) => (e.Notes = v))
              )
            )
          )
        ),
        btn('Add edition', () => {
          draft.Editions.push(createEdition(draft.Type));
          modalDirty = true;
          render();
        })
      );
      content.append(
        dropZone(editions, 'editions', (paths) => {
          for (const { path, folder } of paths) {
            const e = createEdition(draft.Type, path, folder);
            e.Name = path.split(/[\\/]/).filter(Boolean).pop() || 'Original';
            if (
              draft.Editions.length === 1 &&
              !draft.Editions[0].Media.Video && !draft.Editions[0].Media.Audio && !draft.Editions[0].Media.Image &&
              !draft.Editions[0].Path &&
              !draft.Editions[0].Folder &&
              draft.Editions[0].Name === 'Original' &&
              !draft.Editions[0].Notes &&
              !draft.Editions[0].Version &&
              !draft.Editions[0].Language &&
              !draft.Editions[0].Arguments
            )
              draft.Editions[0] = e;
            else draft.Editions.push(e);
          }
          modalDirty = true;
          render();
        })
      );
    } else {
      const configured = k => cfg.ExtraFields.some(x=>same(x,k)) || cfg.RemovedFields?.some(x=>same(x,'@'+k));
      const fields = Object.entries(draft.Custom).filter(([k]) => !configured(k));
      content.append(
        section(
          'Additional metadata',
          E('p', {
            class: 'muted',
            text: `Existing values stay stored when a field is hidden by the ${unit()} type.`,
          }),
          fields.map(([k, v]) =>
            E(
              'div',
              { class: 'edit-row' },
              E(
                'div',
                { class: 'grid-2' },
                field(
                  'Field name',
                  input(k, () => {}, { readonly: true })
                ),
                ruleFor(cfg, k)
                  ? customControl(cfg, draft, k)
                  : field(
                      'Value',
                      input(
                        v,
                        dirty((x) => (draft.Custom[k] = x))
                      )
                    )
              ),
              row(
                btn('Rename', async () => {
                  const n = await inlineName('Rename field', k);
                  if (n && n !== k) {
                    if (configured(n) || Object.keys(draft.Custom).some((x) => x !== k && same(x, n)))
                      throw new Error('Field already exists.');
                    draft.Custom[n] = draft.Custom[k];
                    delete draft.Custom[k];
                    modalDirty = true;
                    render();
                  }
                }),
                btn(
                  'Remove',
                  () => {
                    delete draft.Custom[k];
                    modalDirty = true;
                    render();
                  },
                  'danger'
                )
              )
            )
          ),
          btn('Add custom field', async () => {
            const k = await inlineName('Custom field name');
            if (k) {
              if (configured(k) || Object.keys(draft.Custom).some((x) => same(x, k))) throw new Error('Field already exists.');
              draft.Custom[k] = '';
              modalDirty = true;
              render();
            }
          })
        )
      );
    }
  }
  render();
  if (sectionId === 'previews' || sectionId === 'cover') {
    const target = sectionId === 'previews'
      ? content.querySelector('.preview-editor-list')?.closest('section')
      : content.querySelector('input[aria-label="Cover image"]')?.closest('section');
    requestAnimationFrame(() => {
      if (!target?.isConnected) return;
      target.scrollIntoView({ block: 'center' });
      target.querySelector('button')?.focus({ preventScroll: true });
    });
  }
  footer(
    source && !copy ? btn('Delete', async () => {
      const confirmed = await confirmAction(
        'Delete ' + unit() + '?',
        '“' + title(source) + '” will be moved to the recycle bin. Original files will not be deleted.' +
          (modalDirty ? ' Unsaved changes will be discarded.' : ''),
        'Delete'
      );
      if (!confirmed) return;
      if (await mutation('delete', { id: source.Id })) {
        closeNow();
        if (!state?.popup) toast(singularLabel() + ' moved to recycle bin');
      }
    }, 'danger editor-delete') : null,
    btn('Cancel', requestClose),
    btn(
      'Save ' + unit(),
      async () => {
        $('modalNotice').hidden = true;
        if (!draft.Type) throw new Error('Choose New type… to create your first type.');
        validateDraftNumbers(typeConfig(), draft);
        if (!draft.PrimaryTitle.trim()) throw new Error('Enter a title.');
        if (!typeConfig().RemovedFields?.includes('Date') && !typeConfig().BuiltIns?.Date && parseEuropeanDate(dateText) === null)
          throw new Error('Enter a valid release date (DD/MM/YYYY, MM/YYYY or YYYY), or clear it.');
        draft.PrimaryTitle = draft.PrimaryTitle.trim();
        const invalid = draft.AlternativeTitles.findIndex(t => !t.Text.trim() && t.Tags.length);
        if (invalid !== -1) {
          if (tab !== 'Details') { tab = 'Details'; render(); }
          reportMissingTitle(content.querySelectorAll('.alt-title-input')[invalid], invalid + 1);
          return;
        }
        const alternatives = draft.AlternativeTitles.filter(t => t.Text.trim())
          .map(t => ({ Text: t.Text.trim(), Tags: t.Tags }));
        if (draft.Editions.some((e) => !e.Name.trim())) throw new Error('Every edition needs a name.');
        if (await mutation('saveWork', { work: { ...draft, AlternativeTitles: alternatives }, copyFrom: copy ? source.Id : '' })) {
          selected = draft.Id;
          if (state?.popup) {
            const visible = rowsForView().some((w) => w.Id === draft.Id);
            await rpc('popupNavigate', {
              id: draft.Id,
              nav: visible ? nav : {},
              personal: visible ? personal : '',
              query: visible ? query : '',
            });
            closeNow();
            return;
          }
          if (!rowsForView().some((w) => w.Id === selected)) {
            nav = {};
            personal = '';
            query = '';
            $('search').value = '';
          }
          const i = grouped(rowsForView())
            .flatMap((x) => x[1])
            .findIndex((w) => w.Id === selected);
          page = Math.max(0, Math.floor(i / (state.preferences.Gallery ? PAGE : TABLE_PAGE)));
          detailsOpen = true;
          edition = 0;
          renderAll();
          closeNow();
          revealItem(selected);
          toast(singularLabel() + ' saved');
        }
      },
      'primary'
    )
  );
}
function inlineName(title, initial = '') {
  return new Promise((resolve) => {
    const d = $('confirm');
    resetPopup(d);
    $('confirmTitle').textContent = title;
    const i = input(initial, () => {}, { 'aria-label': title });
    i.style.width = '100%';
    clear($('confirmText'), i);
    $('confirmYes').textContent = 'Save';
    const done = (v) => {
      d.close();
      clear($('confirmText'));
      $('confirmNo').onclick = null;
      $('confirmYes').onclick = null;
      d.oncancel = null;
      resolve(v);
    };
    $('confirmNo').onclick = () => done(null);
    $('confirmYes').onclick = () => {
      const v = i.value.trim();
      if (v) done(v);
    };
    d.oncancel = (e) => {
      e.preventDefault();
      done(null);
    };
    i.addEventListener('keydown', (e) => {
      if (e.key === 'Enter' && i.value.trim()) done(i.value.trim());
    });
    d.showModal();
    i.focus();
    i.select();
  });
}

// New editions, drops and bulk creation share one explicit media contract.
function createEdition(type, path = '', folder = false) {
  const defaults = {Music:'Audio', Photos:'Image', Movies:'Video', 'TV shows':'Video'};
  let kind = type === 'Audiobook' ? 'Audio' : defaults[state.preferences.CollectionTemplateName] || 'Other';
  if (folder) kind = 'Folder';
  else if (path) {
    kind = [
      ['Image', /\.(png|jpe?g|bmp|gif|tiff?|webp|avif|ico)$/i],
      ['Audio', /\.(mp3|wav|flac|m4a|ogg|opus|aac|wma|aiff)$/i],
      ['Video', /\.(mp4|m4v|mkv|webm|avi|wmv|mov|mpg|mpeg|flv|ts|m2ts)$/i],
    ].find(([,pattern]) => pattern.test(path))?.[0] || 'Other';
  }
  const media = {Kinds:[kind], Video:'', Audio:'', Image:''};
  if (kind !== 'Folder' && kind !== 'Other') media[kind] = path;
  return {
    Name:'Original', Language:'', Version:'', Arguments:'', Notes:'',
    Path:kind === 'Other' ? path : '', Folder:folder ? path : '', Media:media,
  };
}

function editionFields(e) {
  const kinds = ['Folder','Video','Audio','Image','Other'];
  const media = e.Media;
  const paths = E('div',{class:'edition-paths'});
  function show() {
    clear(paths,kinds.filter(k=>media.Kinds.includes(k)).map(k=>{
      const obj = ['Folder','Other'].includes(k) ? e : media;
      const prop = k === 'Other' ? 'Path' : k;
      const label = k === 'Other' ? 'File / executable' : k === 'Folder' ? k : k + ' file';
      return pathField(label,obj[prop] || '',k === 'Other' ? 'file' : k.toLowerCase(),dirty(v=>obj[prop]=v));
    }),media.Kinds.includes('Other') ? field('Arguments',input(e.Arguments,dirty(v=>e.Arguments=v))) : null);
  }
  show();
  return E('div',{class:'edition-media'},
    E('div',{class:'media-kinds',role:'group','aria-label':'Edition media'},
      kinds.map(k=>check(k,media.Kinds.includes(k),dirty(on=>{
        media.Kinds = on ? [...media.Kinds,k] : media.Kinds.filter(v=>v!==k);
        show();
      })))),paths);
}
