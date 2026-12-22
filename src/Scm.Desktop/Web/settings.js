'use strict';
let settingsTab = 'General',
  listRole = 'Creator',
  listSelection = {};
let settingsDraft = null;
const starterSources = ['Creator','Developer','Circle'];
const profileKey = (role,name) => role + ':' + name.trim();
function existingProfileKey(role,name) {
  const key=profileKey(role,name), profiles=state.preferences.Profiles;
  if (Object.hasOwn(profiles,key)) return key;
  const matches=Object.keys(profiles).filter(k=>same(k,key));
  return matches.length===1 ? matches[0] : key;
}
const listValues = id => starterSources.includes(id) ? state.choices[id] : state.preferences.CustomLists?.[id]?.Entries || [];
function beginSettings() {
  if (settingsDraft?.view === state) return;
  const base = state;
  state = { ...base };
  for (const key of ['preferences','choices','typeConfig','templates']) state[key] = clone(base[key] ?? {});
  state.preferences.Profiles ??= {};
  settingsDraft = {base, view:state, ops:[], layout:{}, changed:false, resetWindows:false, resets:new Set(),search:''};
}
function emptyEditor() {
  return {ExtraFields:[],HiddenFields:[],RemovedFields:[],VisibleFields:[],Rules:[],BuiltIns:{},Icon:''};
}
function endSettings() {
  if (settingsDraft?.view === state) state = settingsDraft.base;
  settingsDraft = null;
}
function settingsFooter() {
  modalDirty = settingsDraft.changed;
  footer(...(modalDirty ? [
    btn('Discard',closeNow,'',{'data-help':'Close and discard all changes across Settings.'}),
    btn('Apply',applySettings,'primary',{'data-help':'Apply changes from every tab and keep Settings open.'})
  ] : [btn('Close',requestClose,'primary')]));
}
function markSettings() {
  if (!settingsDraft || settingsDraft.changed) return;
  settingsDraft.changed = true;
  settingsFooter();
}
function stageLayout(patch) {
  Object.assign(state.preferences,patch);
  Object.assign(settingsDraft.layout,patch);
  markSettings();
}
function stageChoice(field, {type='',op,old,name,delta=0}) {
  if (field==='Type' && op==='remove' && state.choices.Type.length===1 && state.preferences.CollectionTemplateName!=='Empty')
    throw new Error('Keep at least one collection type.');
  const values = field === 'Genre' ? genreOptions(type) : field === 'Type' ? state.choices.Type : listValues(field);
  const at = values.indexOf(old);
  if (op === 'add' || op === 'rename') {
    if (!name || name in Object.prototype || values.some((v,i)=>same(v,name) && (op==='add'||i!==at)))
      throw new Error('Choose a unique, non-empty name.');
    if (op === 'rename' && old === name) return false;
  }
  if (op !== 'add' && at < 0) throw new Error('Select an entry.');
  if (op === 'move') {
    values.splice(at,1);
    values.splice(at+delta,0,old);
  } else if (op === 'add') values.push(name);
  else if (op === 'rename') values[at] = name;
  else values.splice(at,1);
  if (field === 'Type') {
    const cfg = state.typeConfig;
    if (op === 'add') {
      const editor = clone(cfg[old]?.defaults || emptyEditor());
      cfg[name] = {editor,defaults:clone(editor),genres:[],action:cfg[old]?.action||'Windows default',external:''};
    }
    if (op === 'rename') cfg[name] = cfg[old];
    if (op === 'rename' || op === 'remove') delete cfg[old];
  } else if (field !== 'Genre' && (op==='rename'||op==='remove')) {
    const p = state.preferences.Profiles, prev = existingProfileKey(field,old), value = p[prev];
    delete p[prev];
    if (value && op==='rename') p[profileKey(field,name)] = value;
  }
  settingsDraft.ops.push({field,type,op,old,name,delta});
  markSettings();
  return true;
}
async function applySettings() {
  const {base,view,ops,layout,resetWindows,resets} = settingsDraft;
  if ('ItemSingular' in layout && (!layout.ItemSingular || !layout.ItemTypeLabel)) throw new Error('Enter both names in General.');
  if (view !== state || staleDraft) throw new Error('The library changed. Reopen Settings to review it.');
  if ('Root' in layout && layout.Root !== base.preferences.Root && works.length &&
      !await confirmAction('Change collection folder?', 'Relative paths will use the new folder. Original files stay in place.', 'Continue')) return;
  const differs = (a,b) => JSON.stringify(a)!==JSON.stringify(b);
  const types = Object.fromEntries(Object.entries(state.typeConfig).filter(([k,c]) => differs(c,base.typeConfig[k])));
  const {CustomLists:lists,Profiles:profiles} = state.preferences;
  const templates = [];
  for (const t of state.templates) {
    const original = base.templates.find(v=>v.Name===t.Name);
    if (!differs(t,original) && !resets.has(t.Name)) continue;
    const template = clone(t);
    const sources = Object.values(t.Editors).flatMap(e=>[...(e.Rules||[]), ...Object.values(e.BuiltIns||{})])
      .filter(r=>['CustomList','MultiCustomList'].includes(r.Kind)).map(r=>r.Source);
    template.CustomLists = Object.fromEntries([...new Set([...starterSources,...sources])].map(id=>{
      const list = lists[id] || t.CustomLists?.[id];
      if (!list) throw new Error('Select an available custom list in ' + t.Name + '.');
      return [id,{...list,Entries:[],EntryIds:{}}];
    }));
    templates.push({source:original?.Name || '',template,reset:resets.has(t.Name) &&
      !differs(t,state.originalTemplates?.find(v=>v.Name===t.Name))});
  }
  for (const t of base.templates) if (!state.templates.some(v=>v.Name===t.Name)) templates.push({source:t.Name,reset:true});
  if (await mutation('applySettings',{layout,resetWindows,templates,batch:{ops,types,lists,profiles}})) {
    endSettings();
    openSettings(settingsTab);
  }
}
function changeSettings(tab, action = () => {}) {
  action();
  openSettings(tab);
}
const palettes = [
  ['Default', ''],
  ['Teal', '#42a89b'],
  ['Blue', '#648eaa'],
  ['Violet', '#9277c7'],
  ['Amber', '#bf9254'],
  ['Rose', '#bd6979'],
  ['Slate', '#828282'],
];
function rgbHex(v) {
  return /^#[0-9a-f]{6}$/i.test(v) ? v.toLowerCase() : '';
}
function lum(v) {
  const c = [1, 3, 5]
    .map((i) => parseInt(v.slice(i, i + 2), 16) / 255)
    .map((x) => (x <= 0.04045 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4));
  return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
}
function contrast(a, b) {
  const x = lum(a),
    y = lum(b);
  return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05);
}
function mix(a, b, t) {
  return (
    '#' +
    [1, 3, 5]
      .map((i) =>
        Math.round(parseInt(a.slice(i, i + 2), 16) * (1 - t) + parseInt(b.slice(i, i + 2), 16) * t)
          .toString(16)
          .padStart(2, '0'),
      )
      .join('')
  );
}
function appearanceTokens(p) {
  const dark = p.Dark !== false,
    raw = rgbHex(p.AccentColor || ''),
    radius = Math.max(0, Math.min(16, Number.isFinite(p.CornerRadius) ? p.CornerRadius : 8)),
    density = ['Compact', 'Comfortable', 'Spacious'].includes(p.Density) ? p.Density : 'Comfortable';
  let tokens = {
    '--radius': radius + 'px',
    '--radius-lg': radius + 4 + 'px',
    '--space': { Compact: 8, Comfortable: 12, Spacious: 18 }[density] + 'px',
    '--control-height': { Compact: 32, Comfortable: 36, Spacious: 42 }[density] + 'px',
    '--control-gap': { Compact: 6, Comfortable: 8, Spacious: 12 }[density] + 'px',
    '--compact-height': { Compact: 26, Comfortable: 30, Spacious: 36 }[density] + 'px',
  };
  if (!raw) tokens['--brand-logo-color'] = '#df720c';
  if (raw) {
    const bg = dark ? '#191d24' : '#ffffff',
      goal = dark ? '#ffffff' : '#000000';
    let accent = raw,
      selected;
    for (let i = 0; i < 30; i++) {
      selected = mix(bg, accent, dark ? 0.17 : 0.12);
      if (contrast(accent, selected) >= 4.5 && contrast(accent, dark ? '#20252d' : '#edf1f4') >= 4.5) break;
      accent = mix(accent, goal, 0.09);
    }
    tokens = {
      ...tokens,
      '--accent': accent,
      '--selected': selected,
      '--accent-ink': contrast(accent, '#000000') >= contrast(accent, '#ffffff') ? '#000000' : '#ffffff',
    };
  }
  return tokens;
}
function applyAppearance(p) {
  document.documentElement.dataset.theme = p.Dark ? 'dark' : 'light';
  $('appearanceStyle').textContent =
    '@layer scm-appearance{:root[data-theme="' +
    (p.Dark ? 'dark' : 'light') +
    '"]{' +
    Object.entries(appearanceTokens(p))
      .map(([k, v]) => k + ':' + v)
      .join(';') +
    '}}';
}
function appearanceSettings(content) {
  const p = state.preferences;
  let draft = {
    Dark: p.Dark,
    AccentColor: p.AccentColor || '',
    CornerRadius: p.CornerRadius ?? 8,
    Density: p.Density || 'Comfortable',
  };
  const preview = E('div', { class: 'appearance-preview' }),
    colors = E('div', { class: 'swatches' }),
    radiusLabel = txt(draft.CornerRadius + ' px', 'muted');
  const custom = E('input', {
    type: 'color',
    value: rgbHex(draft.AccentColor) || '#df720c',
    'aria-label': 'Custom accent color',
    on: { input: (e) => change('AccentColor', e.target.value) },
  });
  function change(k, v) {
    draft[k] = v;
    stageLayout({[k]:v});
    paint();
  }
  function paint() {
    preview.dataset.theme = draft.Dark ? 'dark' : 'light';
    preview.style.cssText = Object.entries(appearanceTokens(draft))
      .map(([k, v]) => k + ':' + v)
      .join(';');
    radiusLabel.textContent = draft.CornerRadius + ' px';
    clear(
      colors,
      palettes.map(([label, value]) => {
        const b = btn('', () => change('AccentColor', value), 'swatch', {
          'aria-label': label + ' accent',
          'aria-pressed': same(value, draft.AccentColor),
          title: label,
        });
        b.style.setProperty('--swatch', value || '#df720c');
        return b;
      }),
    );
    custom.value = rgbHex(draft.AccentColor) || '#df720c';
  }
  preview.append(
    E(
      'div',
      { class: 'appearance-preview-header' },
      E('strong', { text: 'Library' }),
      btn(newItemLabel(''), () => {}, 'primary', { tabindex: -1, disabled: true }),
    ),
    E(
      'div',
      { class: 'appearance-preview-body' },
      E(
        'div',
        { class: 'appearance-preview-nav' },
        txt('All ' + units(), 'preview-active'),
        txt('Favorites'),
        txt(typeLabel()),
      ),
      E(
        'div',
        { class: 'appearance-preview-cards' },
        [1, 2].map((n) =>
          E(
            'div',
            { class: 'appearance-preview-card' },
            E('div', { class: 'appearance-preview-cover' }, pictogram('folder')),
            txt(singularLabel() + ' ' + n),
          ),
        ),
      ),
    ),
  );
  content.append(
    section(
      'Color scheme',
      E(
        'div',
        { class: 'grid-2' },
        field(
          'Theme',
          select(['Dark', 'Light'], draft.Dark ? 'Dark' : 'Light', (v) => change('Dark', v === 'Dark'), {
            'aria-label': 'Theme',
          }),
        ),
        field(
          'Density',
          select(['Compact', 'Comfortable', 'Spacious'], draft.Density, (v) => change('Density', v), {
            'aria-label': 'Density',
          }),
        ),
      ),
      E('div', { class: 'field' }, txt('Accent color', 'field-label'), row(colors, custom)),
      E(
        'div',
        { class: 'field' },
        row(txt('Corner radius', 'field-label'), E('div', { class: 'spacer' }), radiusLabel),
        E('input', {
          type: 'range',
          min: 0,
          max: 16,
          step: 1,
          value: draft.CornerRadius,
          'aria-label': 'Corner radius',
          on: { input: (e) => change('CornerRadius', Number(e.target.value)) },
        }),
      ),
      preview,
      E('p', {
        class: 'muted',
        text: 'Accent colors are adjusted for text contrast. Your custom CSS can override these settings.',
      }),
      row(
        btn('Reset appearance', () => {
          draft = { Dark: true, AccentColor: '', CornerRadius: 8, Density: 'Comfortable' };
          stageLayout(draft);
          openSettings('Appearance');
        }),
      ),
    ),
    section(
      'Custom CSS',
      E('p', {
        class: 'muted',
        text: 'Optional overrides: custom.css in your SCM data folder. No recompilation is required.',
      }),
      row(
        btn('Edit custom CSS', () => rpc('cssFile')),
        btn('Reload CSS', () => {
          $('customStyle').href = 'custom.css?' + Date.now();
          toast('Custom stylesheet reloaded');
        }),
      ),
    ),
  );
  paint();
}
let genreType = '',
  genreSelection = '';
function genreSettings(content) {
  const types = state.choices.Type;
  if (!types.length) {
    content.append(E('p', { class: 'muted', text: 'Add a type first.' }));
    return;
  }
  if (!types.includes(genreType)) genreType = types[0];
  const choices = genreOptions(genreType);
  if (!choices.includes(genreSelection)) genreSelection = choices[0] || '';
  let name = genreSelection;
  const i = choices.indexOf(genreSelection);
  const change = async (op, extra = {}) => {
    if (
      op === 'rename' &&
      !(await confirmAction(
        'Rename genre?',
        `Rename “${genreSelection}” to “${name.trim()}” only for ${genreType} ${units()}?`,
        'Rename',
      ))
    )
      return;
    if (
      op === 'remove' &&
      !(await confirmAction(
        'Remove genre?',
        `Remove “${genreSelection}” from ${genreType}? Genres assigned to ${units()} cannot be removed.`,
        'Remove',
      ))
    )
      return;
    if (
      stageChoice('Genre', { type: genreType, op, old: genreSelection, name: name.trim(), ...extra })
    ) {
      if (op === 'add' || op === 'rename') genreSelection = name.trim();
      if (op === 'remove') genreSelection = '';
      openSettings('Genres');
    }
  };
  content.append(
    section(
      `Genres by ${unit()} type`,
      field(
        singularLabel() + ' type',
        select(
          types,
          genreType,
          (v) => {
            genreType = v;
            genreSelection = '';
            openSettings('Genres');
          },
          { 'aria-label': `Genre ${unit()} type` },
        ),
      ),
      E('p', {
        class: 'muted',
        text: `Each ${unit()} type has its own ordered list. Existing genres are included automatically from catalogue records.`,
      }),
      E(
        'div',
        { class: 'listbox', 'aria-label': 'Genre list' },
        choices.map((v) =>
          btn(
            v,
            () => {
              genreSelection = v;
              openSettings('Genres');
            },
            v === genreSelection ? 'active' : '',
            { 'aria-pressed': v === genreSelection },
          ),
        ),
      ),
      field(
        'Genre name',
        input(name, (v) => (name = v), { 'aria-label': 'Genre name' }),
      ),
      orderedListActions(change, i, choices.length),
    ),
  );
}
// Keep ordered-list editing controls together across types, credits and genres.
function orderedListActions(apply, index, count) {
  return E(
    'div',
    { class: 'choice-actions', role: 'group', 'aria-label': 'List actions' },
    btn('Add', () => apply('add')),
    btn('Rename', () => apply('rename'), '', { disabled: index < 0 }),
    btn('Remove', () => apply('remove'), 'danger', { disabled: index < 0 }),
    iconButton('up', 'Move up', () => apply('move', { delta: -1 }), { disabled: index <= 0 }),
    iconButton('down', 'Move down', () => apply('move', { delta: 1 }), {
      disabled: index < 0 || index >= count - 1,
    }),
  );
}
function customListSettings(content) {
  const lists = state.preferences.CustomLists;
  if (!Object.hasOwn(lists,listRole)) listRole = 'Creator';
  const role = listRole, list = lists[role], builtin = starterSources.includes(role);
  const values = listValues(role);
  let name = values.includes(listSelection[role]) ? listSelection[role] : values[0] || '';
  const i = values.indexOf(name);
  const redraw = () => openSettings('Custom Lists');
  async function editList(create) {
    const label = (await inlineName(create?'New list name':'Rename list',create?'':list.Name))?.trim();
    if (!label || (!create && label===list.Name)) return;
    if (Object.entries(lists).some(([id,l])=>(create||id!==role)&&same(l.Name,label)))
      throw new Error('Choose a unique list name.');
    if (create) {
      listRole = Array.from(crypto.getRandomValues(new Uint8Array(16)),b=>b.toString(16).padStart(2,'0')).join('');
      lists[listRole] = {Name:label,Entries:[],Fields:emptyEditor()};
    } else list.Name = label;
    markSettings();
    redraw();
  }
  const header = section('Custom Lists',
    txt('Use one list in several fields. Each entry has a name and its own details.','muted'),
    row(select(Object.entries(lists).map(([value,l])=>({value,label:l.Name})),role,id=>{listRole=id;redraw();},{'aria-label':'Custom list'}),
      btn('New list',()=>editList(true),'primary'),btn('Rename list',()=>editList(false)),
      builtin ? txt('Built-in','field-source') : btn('Delete list',async()=>{
        for (const cfg of Object.values(state.typeConfig)) {
          if ([...(cfg.editor.Rules||[]),...Object.values(cfg.editor.BuiltIns||{})].some(r=>r.Kind==='CustomList'&&r.Source===role))
            throw new Error('Remove the fields using this list first.');
        }
        if (!await confirmAction('Delete list?', 'Remove “'+list.Name+'” and all its entries on Apply?', 'Delete')) return;
        for (const value of values) delete state.preferences.Profiles[existingProfileKey(role,value)];
        delete lists[role];
        stageLayout({SidebarCategories:state.preferences.SidebarCategories.filter(k=>k!==role),
          CollapsedCategories:(state.preferences.CollapsedCategories||[]).filter(k=>k!==role)});
        redraw();
      },'danger')));
  header.append(btn('Configure fields using lists',()=>openSettings('Types'),'text-btn'));
  header.append(check('Show in sidebar',state.preferences.SidebarCategories.includes(role),on=>stageCategory(role,on)));
  const nameInput = input(name,()=>{},{'aria-label':'Entry name',placeholder:'Entry name'});
  async function act(op,extra={}) {
    const value = nameInput.value.trim();
    if (op==='remove' && !await confirmAction('Remove entry?',name,'Remove')) return;
    if (!stageChoice(role,{op,old:name,name:value,...extra})) return;
    listSelection[role] = op==='remove'?'':op==='move'?name:value;
    redraw();
  }
  const left = E('div',{class:'stack'},
    E('div',{class:'listbox','aria-label':'List entries'},values.map(v=>btn(v,()=>{
      listSelection[role]=v;redraw();
    },name===v?'active':'',{'aria-pressed':name===v}))),
    field('Name',nameInput),orderedListActions(act,i,values.length));
  const right = E('div',{class:'stack'});
  function details() {
    clear(right,E('h3',{text:name || 'Add an entry to fill in its details'}));
    if (!name) return;
    const p = partyProfile(role,name);
    const save = () => {
      state.preferences.Profiles[existingProfileKey(role,name)] = p;
      markSettings();
    };
    right.append(E('div',{class:'grid-2 entry-values'},visibleExtras(list.Fields).map(k=>customControl(list.Fields,p,k,save))));
    right.append(creditArtworkEditor(role,name,p,save));
    if (!builtin && !visibleExtras(list.Fields).length) right.append(txt('Add fields below to record more than the name.','muted'));
  }
  details();
  content.append(header,section('List entries',E('div',{class:'split-settings'},left,right)),
    fieldRulesEditor(list.Fields,true,details,lists,builtin ? state.starterEntryFields : []));
}
function stageCategory(key,on) {
  const current=state.preferences.SidebarCategories;
  stageLayout({SidebarCategories:on?[...current,key]:current.filter(k=>k!==key)});
}
function sidebarChoices(selected,change) {
  return E('div',{class:'grid-2 sidebar-choices'},listOptions(state.sidebarOptions,state.preferences.CustomLists).map(c=>
    check(c.label,selected.includes(c.key),on=>change(c.key,on))));
}
function openSidebarEditor() {
  if (state.nativePopups && !$('modal').open) return launchPopup('sidebar');
  const body=modal('Edit sidebar','Choose the filters shown in the sidebar.','sidebar-editor');
  const original=state.preferences.SidebarCategories;
  const selected=new Set(original);
  function drawFooter() {
    modalDirty=selected.size!==original.length || original.some(k=>!selected.has(k));
    if (!modalDirty) return footer(btn('Close',requestClose,'primary'));
    footer(btn('Discard',closeNow),btn('Apply',async()=>{
      const SidebarCategories=state.sidebarOptions.filter(c=>selected.has(c.key)).map(c=>c.key);
      if (await mutation('preferences',{SidebarCategories})) closeNow();
    },'primary'));
  }
  body.append(sidebarChoices(original,(key,on)=>{
    if (on) selected.add(key); else selected.delete(key);
    drawFooter();
  }));
  drawFooter();
}
const settingsKeywords = {General:'library storage folder names data', Templates:'defaults empty collection', Layout:'density size gallery window', Appearance:'theme color typography contrast', Sidebar:'filters navigation', 'Custom Lists':'fields entries profiles creator developer circle', Types:'fields metadata editor opening action', Genres:'categories choices', Catalogue:'backup restore import export history maintenance', Shortcuts:'keyboard search edit undo redo hotkeys'};
function matchesSettingsSection(name, label, query) {
  const haystack = (name + ' ' + label + ' ' + (settingsKeywords[name] || '')).toLowerCase();
  return query.trim().toLowerCase().split(/\s+/).every(word => haystack.includes(word));
}
function openSettings(tab = settingsTab) {
  if (state?.nativePopups && !$('modal').open) return launchPopup('settings', { tab });
  beginSettings();
  settingsTab = tab;
  const body = modal('Settings', `Library: ${state.profile}`, 'tall wide');
  body.classList.add('settings-body');
  const content = E('div', { class: 'settings-content' });
  const names = ['General', 'Templates', 'Layout', 'Appearance', 'Sidebar', 'Custom Lists', 'Types', 'Genres', 'Catalogue', 'Shortcuts'];
  const layout = E(
    'div',
    { class: 'settings-layout' },
    E(
      'nav',
      { class: 'settings-nav', 'aria-label': 'Settings sections' },
      names.map((n) =>
        btn(n === 'Types' ? typeLabel() : n, () => changeSettings(n), n === tab ? 'active' : '', {
          'data-help': ({Templates:'Change the defaults for future libraries.',Types:'Choose fields and opening actions for each type in this library.',
            'Custom Lists':'Manage named entries that can be used in several fields.', Genres:'Set the genre choices available to each collection type.',
            Layout:'Adjust gallery cards, window sizes and layout presets.',Sidebar:'Choose the filters that appear in the sidebar.',
            Catalogue:'Open backup, import, history and maintenance tools.'})[n],
          'aria-pressed': n === tab,
        }),
      ),
    ),
    content,
  );
  const nav = layout.querySelector('nav');
  const links = Array.from(nav.querySelectorAll('button'));
  const search = E('input', {type:'search', placeholder:'Find settings', 'aria-label':'Find settings',value:settingsDraft.search});
  const status = E('div', {class:'muted settings-search-status', role:'status'});
  search.addEventListener('input', () => {
    settingsDraft.search=search.value;
    let count = 0;
    links.forEach((link,i) => { link.hidden = !matchesSettingsSection(names[i],link.textContent,search.value); if (!link.hidden) count++; });
    status.textContent = count ? '' : 'No matching sections';
  });
  nav.prepend(search,status);
  search.dispatchEvent(new Event('input'));
  layout.addEventListener('click',event=>{
    if (!settingsDraft?.changed || !event.target.closest('button')) return;
    if ((tab==='Catalogue' && content.contains(event.target)) || (tab==='General' && content.querySelector('.general-grid > :first-child')?.contains(event.target))) {
      event.stopPropagation();
      toast('Apply your pending settings before running this action.',true);
    }
  },true);
  body.append(layout);
  modalCloseHook = endSettings;
  settingsFooter();
  if (tab === 'Custom Lists') return customListSettings(content);
  if (tab === 'Templates') return templateSettings(content);
  if (tab === 'Shortcuts') {
    const current={...shortcutDefaults,...state.preferences.Shortcuts};
    const options=['',...['Ctrl+','Ctrl+Shift+'].flatMap(prefix=>Array.from('ABCDEFGHIJKLMNOPQRSTUVWXYZ,',k=>prefix+k))];
    const labels={Search:'Focus search',New:'New '+unit(),Edit:'Edit selected '+unit(),Undo:'Undo',Redo:'Redo',Settings:'Open settings'};
    const pickers=Object.keys(current).map(key=>field(labels[key],select(options.map(value=>({value,label:value||'Disabled'})),current[key],value=>{
      if (value && Object.keys(current).some(k=>k!==key&&current[k]===value)) {
        toast('This shortcut is already in use.',true); openSettings(tab);return;
      }
      current[key]=value;stageLayout({Shortcuts:{...current}});
    },{'aria-label':labels[key]})));
    content.append(section('Keyboard shortcuts',txt('Shortcuts are inactive in dialogs and typing fields, except Focus search.','muted'),E('div',{class:'grid-2'},pickers),
      btn('Reset shortcuts',()=>{stageLayout({Shortcuts:{...shortcutDefaults}});openSettings(tab);})));
    return;
  }
  if (tab === 'General') {
    const p = state.preferences;
    const root = p.Root;
    const general = E('div', {class:'general-grid'});
    content.append(general);
    profileSettings(general);
    general.append(
      section(
        'Collection names · ' + state.profile,
        termFields(p.ItemSingular,p.ItemTypeLabel,v=>stageLayout({ItemSingular:v.singular,ItemTypeLabel:v.plural})).element,
      ),
      section(
        'Collection storage',
        pathField('Collection folder (relative paths)', root, 'root', (v) => stageLayout({Root:v}), true),
        E('p', {
          class: 'muted',
          text: 'Used for relative file paths. SCM leaves your files in place.',
        }),
        btn('Clear folder',()=>{stageLayout({Root:''});openSettings('General');}),
      ),
      section(
        'Application data',
        field(
          'Data folder',
          E('div', {
            class: 'muted',
            text: state.dataDir || '',
            style: 'overflow-wrap:anywhere',
            'aria-label': 'Application data folder',
          }),
        ),
        E('p', {
          class: 'muted',
          text: 'SCM keeps your catalogue, settings and artwork here.',
        }),
      ),
    );
  } else if (tab === 'Layout') {
    layoutSettings(content);
  } else if (tab === 'Appearance') {
    appearanceSettings(content);
  } else if (tab === 'Sidebar') {
    content.append(
      section(
        'Filter categories',
        E('p', {
          class: 'muted',
          text: 'Show or hide filter groups in the sidebar. Hidden active filters are cleared.',
        }),
        sidebarChoices(state.preferences.SidebarCategories,stageCategory),
      ),
    );
  } else if (tab === 'Genres') {
    genreSettings(content);
  } else if (tab === 'Types') {
    content.append(row(btn('Manage custom lists',()=>openSettings('Custom Lists'),'text-btn'),btn('Manage genres',()=>openSettings('Genres'),'text-btn')));
    const role = 'Type';
    const label = nameFor[role];
    const values = state.choices[role] || [];
    let chosen = listSelection[role];
    if (!values.includes(chosen)) chosen = values[0] || '';
    listSelection[role] = chosen;
    let newName = chosen;
    const i = values.indexOf(chosen);
    const starterTypes = state.originalTemplates?.find(t=>t.Name===state.preferences.CollectionTemplateName)?.Types||[];
    const list = E(
      'div',
      { class: 'listbox', 'aria-label': label + ' list' },
      values.map((v) =>
        btn(
          v,
          () =>
            changeSettings(tab, () => {
              listSelection[role] = v;
            }),
          v === chosen ? 'active' : '',
          { 'aria-pressed': v === chosen, 'aria-label': v, 'data-builtin':starterTypes.includes(v)?'true':null },
        ),
      ),
    );
    const n = input(newName, (v) => (newName = v), { 'aria-label': label + ' name' });
    const ops = async (op, extra = {}) => {
      if (op === 'rename' && (!newName.trim() || newName.trim() === chosen)) return;
      if (
        op === 'rename' &&
        !(await confirmAction(
          'Rename ' + label + '?',
          `Rename “${chosen}” to “${newName.trim()}” in associated catalogue records?`,
          'Rename',
        ))
      )
        return;
      if (
        op === 'remove' &&
        !(await confirmAction(
          'Remove list value?',
          `Remove “${chosen}” and its settings/profile? Values used by ${units()} cannot be removed.`,
          'Remove',
        ))
      )
        return;
      if (stageChoice(role, { op, old: chosen, name: newName.trim(), ...extra })) {
        listSelection[role] =
          op === 'add' || op === 'rename' ? newName.trim() : op === 'remove' ? '' : chosen;
        openSettings(tab);
      }
    };
    const left = E(
      'div',
      { class: 'stack' },
      E('h3', { text: label + ' list' }),
      E('p', {
        class: 'muted',
        text: 'Select a value to edit or reorder it. List order is used throughout the library.',
      }),
      list,
      field('Name', n),
      orderedListActions(ops, i, values.length),
    );
    {
      if (!chosen) {
        content.append(left);
        return;
      }
      const cfg = state.typeConfig[chosen];
      let editor = cfg.editor,
        mode = cfg.action,
        external = cfg.external;
      const config = E('div', { class: 'stack' });
      function configRender() {
        const typed = fieldRulesEditor(editor,false,()=>{},state.preferences.CustomLists,cfg.defaults?.ExtraFields);
        clear(
          config,
          E('h3', { text: chosen + ' settings' }),
          typed,
          E('h3',{text:'Icon and opening action'}),
          pathField(
            singularLabel() + ' type icon',
            editor.Icon || '',
            'image',
            dirty((v) => (editor.Icon = v)),
          ),
          editor.Icon
            ? row(
                editor.Icon === cfg.editor.Icon ? typeIcon(chosen) : null,
                btn(
                  'Remove icon',
                  () => {
                    editor.Icon = '';
                    markSettings();
                    configRender();
                  },
                  'text-btn',
                ),
              )
            : null,
          field(
            'Open using',
            select(['Windows default', 'Manga reader', 'Image gallery'], mode, (v) => {
              mode = cfg.action = v;
              markSettings();
            }),
          ),
          pathField(
            'External application (optional)',
            external,
            'exe',
            (v) => {
              external = cfg.external = v;
              markSettings();
            },
            true,
          ),
          btn(
            'Clear external app',
            () => {
              external = cfg.external = '';
              markSettings();
              configRender();
            },
            'text-btn',
          ),
        );
        config.append(btn('Reset field defaults', () => {
          editor = cfg.editor = { ...clone(cfg.defaults), Icon: editor.Icon };
          markSettings();
          configRender();
        }));
      }
      configRender();
      content.append(E('div', { class: 'split-settings' }, left, config));
    }
  } else {
    const tools = E(
      'div',
      { class: 'stack' },
      section('Storage maintenance', btn('Review storage…', storageReview)),
      section(
        'Catalogue exchange',
        row(
          btn('Import Excel / CSV…', importPreview),
          btn('Export Excel / CSV…', async () => {
            if (await rpc('export')) toast('Catalogue exported');
          }),
        ),
      ),
      section(
        'Backup and recovery',
        E('p', {
          class: 'muted',
          text: 'Database backups include catalogue records, catalogue settings, history and recycle bin. Full backups also include all current profiles, valid stored artwork and layout settings. Damaged unused artwork may be omitted with a warning.',
        }),
        row(
          btn('Full backup…', async () => {
            const result = await rpc('fullBackup');
            if (result)
              toast(
                result.skippedDamagedArtwork
                  ? `Backup verified. Omitted ${result.skippedDamagedArtwork} damaged unused image(s); originals unchanged.`
                  : 'Full backup saved and verified',
              );
          }),
          btn('Create backup…', async () => {
            if (await rpc('backup')) toast('Backup saved');
          }),
          btn('Restore backup…', async () => {
            await mutation('restore');
            openSettings('Catalogue');
          }),
        ),
        btn('Extract full backup…', async () => {
          const destination = await rpc('extractBackup');
          if (destination)
            await confirmAction(
              'Verified backup extracted',
              `Restored copy: ${destination}\n\nClose SCM before replacing the active data folder with the extracted folder. Keep your original SCM folder as a safety copy.`,
              'OK',
            );
        }),
      ),
      section(
        'Review and recovery',
        row(
          btn('Find duplicates', duplicates),
          btn('Check assigned paths', paths),
          btn('Recycle bin', trash),
        ),
        row(
          btn('Metadata history', () => history()),
          btn('Undo', () => replayHistory(false)),
          btn('Redo', () => replayHistory(true)),
        ),
      ),
      section('Collection statistics', btn('View statistics', statistics)),
      section(
        'Remove records',
        E('p', {
          class: 'muted',
          text: 'Removal sends catalogue records to the recycle bin. Original files are never deleted.',
        }),
        btn(
          'Remove selected ' + unit(),
          async () => {
            const w = byId.get(selected);
            if (w && (await confirmAction(`Move ${unit()} to recycle bin?`, title(w), 'Remove'))) {
              await mutation('delete', { id: w.Id });
              openSettings('Catalogue');
            }
          },
          'danger',
          { disabled: !selected },
        ),
      ),
    );
    content.append(tools);
  }
}
function human(s) {
  return s.replace(/([a-z])([A-Z])/g, '$1 $2');
}
const creditSlots = (role) =>
  !['Developer','Circle'].includes(role)
    ? [['Portrait', starterSources.includes(role)?'Portrait':'Profile image']]
    : [
        ['SmallLogo', 'Small logo'],
        ['FullLogo', 'Full logo'],
      ];
function creditImage(role, name, key, cls = '') {
  return E('img', {
    class: cls,
    src: `party-media/${role}/${key}?name=${encodeURIComponent(name)}`,
    alt: key === 'Portrait' ? 'Portrait' : 'Logo',
    loading: 'lazy',
    decoding: 'async',
    on: {
      error: (e) => {
        e.target.hidden = true;
      },
    },
  });
}
function creditArtwork(role, name, p) {
  const entries = creditSlots(role).filter(([k]) => p[k]);
  return entries.length
    ? E(
        'div',
        { class: 'credit-media' },
        entries.map(([key, label]) =>
          E(
            'figure',
            {},
            creditImage(
              role,
              name,
              key,
              key === 'SmallLogo' ? 'small-logo' : key === 'Portrait' ? 'portrait' : 'full-logo',
            ),
            E('figcaption', { text: label }),
          ),
        ),
      )
    : null;
}
function creditArtworkEditor(role, name, p, touched = () => {modalDirty = true;}) {
  const saved = partyProfile(role, name);
  return section(
    'Profile images',
    E('p', {
      class: 'muted',
      text: 'Choose local image files. Changes appear in the sidebar and profile after saving.',
    }),
    creditSlots(role).map(([k, label]) => {
      const f = pathField(
        label,
        p[k] || '',
        'image',
        (v) => {p[k] = v; touched();},
      );
      const img = saved[k]
        ? creditImage(
            role,
            name,
            k,
            k === 'SmallLogo' ? 'small-logo' : k === 'Portrait' ? 'portrait' : 'full-logo',
          )
        : null;
      return E(
        'div',
        { class: 'credit-edit-media' },
        img ? E('div', { class: 'credit-media' }, E('figure', {}, img)) : null,
        f,
        btn(
          'Clear ' + label.toLowerCase(),
          () => {
            p[k] = '';
            f.querySelector('input').value = '';
            if (img) img.hidden = true;
            touched();
          },
          'text-btn',
        ),
      );
    }),
  );
}
function partyProfile(role, name) {
  return (
    state.preferences.Profiles[existingProfileKey(role,name)] || {
      SmallLogo: '',
      FullLogo: '',
      Portrait: '',
      Custom: {},
    }
  );
}

let selectedTemplate = '';
function templateSettings(content) {
  const presets = state.templates || [];
  const source = presets.find(t => t.Name === selectedTemplate) || presets[0];
  if (!source?.Editors) return;
  const draft = source;
  const terms = termFields(draft.Singular, draft.Plural, dirty(v => {
    draft.Singular = v.singular;
    draft.Plural = v.plural;
  }));
  let type = draft.Types[0];
  const types = E('div',{class:'stack'});
  terms.element.querySelector('.term-preview').remove();
  const choose = select(presets.map(t=>t.Name),source.Name,async name=>{
    choose.value = source.Name;
    await changeSettings('Templates',()=>selectedTemplate=name);
  },{'aria-label':'Edit template'});
  async function renameTemplate() {
    const name = (await inlineName('Rename template', source.Name))?.trim();
    if (!name || name === source.Name) return;
    if (name.length > 80 || name in Object.prototype || presets.some(t => t !== source && same(t.Name,name)))
      throw new Error('Choose a unique template name up to 80 characters.');
    selectedTemplate = source.Name = name;
    markSettings();
    openSettings('Templates');
  }
  async function save(copy=false, reset=false) {
    if (reset && !await confirmAction(source.BuiltIn ? 'Restore original template?' : 'Delete template?',
      'Existing libraries will keep their types and fields.',source.BuiltIn ? 'Restore' : 'Delete')) return;
    const name = copy ? await inlineName('New template name') : source.Name;
    if (!name) return;
    if (copy && presets.some(t=>same(t.Name,name))) throw new Error('Choose a unique template name.');
    if (copy) {
      presets.push({...clone(draft),Name:name.trim(),BuiltIn:false});
      selectedTemplate = name.trim();
    } else if (source.BuiltIn) {
      const original = state.originalTemplates?.find(t=>t.Name===source.Name);
      if (!original) throw new Error('Original template unavailable.');
      presets[presets.indexOf(source)] = clone(original);
      settingsDraft.resets.add(source.Name);
    } else presets.splice(presets.indexOf(source),1);
    markSettings();
    openSettings('Templates');
  }
  function draw() {
    const i = draft.Types.indexOf(type);
    const change = () => {markSettings(); draw();};
    function move(step) {
      draft.Types.splice(i,1);
      draft.Types.splice(i+step,0,type);
      change();
    }
    async function edit(add) {
      const name = (await inlineName(add ? 'New type name' : 'Rename type',add ? '' : type))?.trim();
      if (!name || (!add && name === type)) return;
      if (name.length > 80 || name in Object.prototype || draft.Types.some(t => (add || t !== type) && same(t,name)))
        throw new Error('Choose a unique type name up to 80 characters.');
      draft.Editors[name] = type ? clone(draft.Editors[type]) : emptyEditor();
      draft.Actions[name] = type ? draft.Actions[type] : 'Windows default';
      if (draft.Genres?.[type]) draft.Genres[name] = [...draft.Genres[type]];
      if (add) draft.Types.push(name);
      else {
        draft.Types[i] = name;
        delete draft.Editors[type];
        delete draft.Actions[type];
        if (draft.Genres) delete draft.Genres[type];
      }
      type = name;
      change();
    }
    if (!draft.Types.length) {
      clear(types,txt('No starting types or optional fields.','muted'),row(btn('Add type',()=>edit(true),'primary')));
      return;
    }
    clear(types,
      row(select(draft.Types,type,v=>{type=v;draw();},{'aria-label':'Template type'}),
        iconButton('up','Move type up',()=>move(-1),{disabled:i===0}),
        iconButton('down','Move type down',()=>move(1),{disabled:i===draft.Types.length-1}),
        btn('Add type',()=>edit(true),'',{title:'Start with the selected type’s fields'}),
        btn('Rename',()=>edit(false)),
        btn('Delete',()=>{
          delete draft.Editors[type];
          delete draft.Actions[type];
          if (draft.Genres) delete draft.Genres[type];
          draft.Types.splice(i,1);
          type = draft.Types[Math.min(i,draft.Types.length-1)];
          change();
        },'danger',{disabled:draft.Types.length===1 && draft.Name!=='Empty' && draft.BuiltIn})),
      field('Open using',select(['Windows default','Manga reader','Image gallery'],draft.Actions[type],
        dirty(v=>draft.Actions[type]=v))),
      fieldRulesEditor(draft.Editors[type],false,()=>{},{...draft.CustomLists,...state.preferences.CustomLists},state.originalTemplates?.find(t=>t.Name===draft.Name)?.Editors?.[type]?.ExtraFields));
  }
  draw();
  content.append(section('Library templates',
      txt('These defaults apply to new libraries only.','muted'),
      E('div',{class:'template-terms'},field('Template',choose),terms.element)),
    section('Gallery defaults',field('Cover shape',select(['Portrait','Square','Landscape'],draft.GalleryShape||'Portrait',dirty(v=>draft.GalleryShape=v))),check('Fit cover height',draft.FitCoverHeight!==false,dirty(v=>draft.FitCoverHeight=v))),
    section('Types and fields',types));
  content.firstChild.append(row(btn('Duplicate template',()=>save(true)),
    source.BuiltIn ? null : btn('Rename template',renameTemplate),
    btn(source.BuiltIn ? 'Restore original' : 'Delete template',()=>save(false,true),'danger')));
}
