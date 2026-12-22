'use strict';
// The main view keeps just the visible gallery page and a cursor per sidebar section.
const NAV_PAGE = 50;
const navCursors = new Map();
let visibleCards = new Map();
let lastNavState = null,
  lastNavKey = '',
  lastToolbarState = null,
  lastToolbarKey = '';

function navButton(label, count, active, fn) {
  const b = btn('', fn, 'nav-item' + (active ? ' active' : ''), { 'aria-pressed': active, title: label });
  b.append(txt(label, 'nav-name'), txt(count, 'nav-count'));
  return b;
}

function categoryButton(c, v) {
  const b = navButton(v, countFor(c.key, v), navActive(c.key,v), () => toggleNav(c.key, v));
  if (c.key === 'Type') {
    const icon = typeIcon(v);
    if (icon) b.prepend(icon);
  }
  if (['Creator', 'Developer', 'Circle'].includes(c.key)) {
    const key = c.key === 'Creator' ? 'Portrait' : 'SmallLogo';
    if (partyProfile(c.key, v)[key]) b.prepend(creditImage(c.key, v, key, 'nav-credit-image'));
  }
  if (c.listId) {
    const entry=btn(v,()=>partyPage(c.key,v),'nav-item',{'aria-label':'Open profile for '+v});
    const picture=partyProfile(c.key,v).Portrait
      ? creditImage(c.key,v,'Portrait','nav-credit-image') : pictogram('profile');
    clear(entry,picture,txt(v,'nav-name'));
    const filter=btn(String(countFor(c.key,v)),()=>toggleNav(c.key,v),'entry-filter',{
      'aria-label':'Filter by '+v,'aria-pressed':navActive(c.key,v),'data-help':'Filter the catalogue by '+v});
    return E('div',{class:'list-nav-row'},entry,filter);
  }
  if (starterSources.includes(c.key)) {
    const profile=iconButton('profile','Open profile for '+v,()=>partyPage(c.key,v));
    profile.classList.add('nav-profile');
    return E('div',{class:'list-nav-row'},b,profile);
  }
  return b;
}

function categoryList(group, c) {
  const values = state.choices[c.key] || [];
  if (values.length <= NAV_PAGE) {
    navCursors.delete(c.key);
    group.append(...values.map((v) => categoryButton(c, v)));
    return;
  }
  const cursor = navCursors.get(c.key) || { term: '', page: 0 };
  navCursors.set(c.key, cursor);
  const field = input(
    cursor.term,
    (value) => {
      cursor.term = value;
      cursor.page = 0;
      refresh();
    },
    { type: 'search', class: 'nav-search', placeholder: 'Find in list', 'aria-label': 'Find in ' + c.label }
  );
  const list = E('div', { class: 'nav-options' });
  const status = E('span', { 'aria-live': 'polite', class: 'muted' });
  const prev = iconButton('left', 'Previous ' + c.label, () => {
    cursor.page--;
    refresh();
  });
  const next = iconButton('right', 'Next ' + c.label, () => {
    cursor.page++;
    refresh();
  });
  function refresh() {
    const term = choiceKey(cursor.term);
    const matches = term ? values.filter((v) => choiceKey(v).includes(term)) : values;
    const pages = Math.ceil(matches.length / NAV_PAGE);
    cursor.page = Math.max(0, Math.min(cursor.page, pages - 1));
    prev.disabled = cursor.page === 0;
    next.disabled = cursor.page + 1 >= pages;
    status.textContent = pages ? cursor.page + 1 + ' / ' + pages : 'No matches';
    const start = cursor.page * NAV_PAGE;
    clear(
      list,
      matches.slice(start, start + NAV_PAGE).map((v) => categoryButton(c, v))
    );
  }
  group.append(field, E('div', { class: 'nav-pager' }, prev, status, next), list);
  refresh();
}

async function saveCurrentView(){
  const name=(await inlineName('Saved view name'))?.trim();if(!name)return;
  if(name.length>80||name in Object.prototype)throw new Error('Choose a valid view name.');
  const p=state.preferences,saved=p.SavedViews||{};
  if(Object.hasOwn(saved,name)&&!await confirmAction('Replace saved view?',name,'Replace'))return;
  await pref({SavedViews:{...saved,[name]:{query,personal,nav:clone(nav),layout:{Gallery:p.Gallery,SortIndex:p.SortIndex,CustomSort:p.CustomSort||'',GroupBy:p.GroupBy,TableSortProperty:p.TableSortProperty||'',TableSortDescending:!!p.TableSortDescending}}}});
}
async function openSavedView(v){
  if(quickEdit?.dirty()){toast('Save or cancel the pending edit first.',true);return;}
  const missing = Object.entries(v.nav || {}).some(([key, values]) =>
    !availableFilter(key) || [values].flat().some(value => !state.choices[key]?.some(x => same(x,value))));
  if (missing && !await confirmAction('Some filters are unavailable',
    'Opening this view without the missing filters may show more records. Review the results before using Bulk edit.',
    'Open view')) return;
  if(v.layout&&!await pref(v.layout))return;
  nav=clone(v.nav||{});query=String(v.query||'');personal=v.personal||'';page=0;$('search').value=query;pruneNav();renderAll();
}
function renderNav() {
  const navKey = JSON.stringify([personal, nav]);
  if (lastNavState === state && lastNavKey === navKey) return;
  lastNavState = state;
  lastNavKey = navKey;
  const n = $('navigation'),
    offset = n.scrollTop,
    p = state.preferences;
  clear(
    n,
    navButton('All ' + units(), works.length, !personal && !Object.keys(nav).length, reset),
    navButton('Favorites', works.filter((w) => w.Favorite).length, personal === 'Favorite', () =>
      togglePersonal('Favorite')
    ),
    navButton('Bookmarks', works.filter((w) => w.Bookmark).length, personal === 'Bookmark', () =>
      togglePersonal('Bookmark')
    ),
    navButton(
      'Missing ' + units(),
      works.filter((w) => same(w.Status, 'Missing')).length,
      personal === 'Missing',
      () => togglePersonal('Missing')
    )
  );
  const saved = p.SavedViews || {};
  n.append(E('div',{class:'nav-section'},E('div',{class:'nav-heading saved-view-heading'},txt('Saved views'),iconButton('plus','Save current view',saveCurrentView)),
    ...Object.entries(saved).map(([name,v])=>E('div',{class:'list-nav-row'},btn(name,()=>openSavedView(v),'nav-item'),iconButton('remove','Delete saved view '+name,async()=>{
      if(await confirmAction('Delete saved view?',name,'Delete')){const next={...saved};delete next[name];await pref({SavedViews:next});}
    })))));
  const pencil = iconButton('edit','Edit sidebar',openSidebarEditor,{
    id:'editSidebar','data-help':'Show or hide filter groups in the sidebar.'
  });
  pencil.classList.add('primary');
  n.append(E('div',{class:'sidebar-divider'},pencil));
  for (const c of state.sidebarOptions.filter((c) => p.SidebarCategories.includes(c.key))) {
    const collapsed = p.CollapsedCategories.includes(c.key);
    const group = E('div', { class: 'nav-section' });
    const header = btn(
      '',
      () =>
        pref({
          CollapsedCategories: collapsed
            ? p.CollapsedCategories.filter((x) => x !== c.key)
            : [...p.CollapsedCategories, c.key],
        }),
      'nav-heading',
      { 'aria-expanded': !collapsed }
    );
    header.append(txt(c.label), txt(collapsed ? '+' : '−'));
    group.append(header);
    if (!collapsed) categoryList(group, c);
    n.append(group);
  }
  n.scrollTop = offset;
  const profiles = $('profileSelect');
  clear(
    profiles,
    state.profiles.map((x) => E('option', { value: x, text: x }))
  );
  profiles.value = state.profile;
}

function renderGallery(
  container,
  groups,
  list,
  append = false,
  previousKey = undefined,
  sizes = new Map(groups.map(([, items, key]) => [key, items.length])),
  includeNew = false
) {
  const current = append ? visibleCards : new Map();
  function visibleCard(w) {
    const old = visibleCards.get(w.Id);
    const alternative = matchingTitle(w, query);
    const styleKey = JSON.stringify([state.preferences.CardFields, editorFor(w.Type)?.Icon, alternative]);
    const node =
      old?.work === w &&
      old.styleKey === styleKey &&
      old.root === state.preferences.Root &&
      !old.node.querySelector('img.broken')
        ? old.node
        : card(w, alternative);
    node.setAttribute('aria-pressed', String(w.Id === selected));
    current.set(w.Id, { work: w, styleKey, root: state.preferences.Root, node });
    return node;
  }
  const parts = grouped(list);
  for (const [i, [label, items, key]] of parts.entries()) {
    if (label && key !== previousKey)
      container.append(
        E('div', { class: 'group-heading' }, txt(label), E('small', { text: counted(sizes.get(key)) }))
      );
    const masonry = state.preferences.FitCoverHeight !== false;
    const grid = E('div', { class: masonry ? 'gallery masonry' : 'gallery', style: '--gallery-aspect:'+({Square:'1 / 1',Landscape:'4 / 3',Portrait:'3 / 4'}[state.preferences.GalleryShape]||'3 / 4') }, items.map(visibleCard));
    if (includeNew && i === parts.length - 1) grid.append(newItemCard());
    container.append(grid);
    if (masonry) observeMasonry(grid);
  }
  visibleCards = current;
}

function renderToolbar() {
  const navKey = JSON.stringify(nav);
  if (lastToolbarState === state && lastToolbarKey === navKey) return;
  lastToolbarState = state;
  lastToolbarKey = navKey;
  const p = state.preferences;
  const add = $('addWork');
  const hint=$('search').parentElement.querySelector('kbd');
  if(hint){const chord=p.Shortcuts?.Search??shortcutDefaults.Search;hint.textContent=chord.replaceAll('+',' ');hint.hidden=!chord;}
  add.textContent = add.title = newItemLabel();
  add.setAttribute('aria-label', add.textContent);
  $('sort').setAttribute('aria-label', 'Sort ' + units());
  $('group').setAttribute('aria-label', 'Group ' + units());
  $('results').setAttribute('aria-label', typeLabel());
  $('details').setAttribute('aria-label', 'Selected ' + unit());
  $('detailHeading').textContent = singularLabel() + ' details';
  const closeDetails = 'Close ' + unit() + ' details';
  $('detailToggle').title = closeDetails;
  $('detailToggle').setAttribute('aria-label', closeDetails);
  $('galleryMode').setAttribute('aria-pressed', p.Gallery);
  $('tableMode').setAttribute('aria-pressed', !p.Gallery);
  $('filterToggle').setAttribute('aria-expanded', p.AdvancedFilters);
  $('filterToggle').textContent = p.AdvancedFilters ? 'Hide filters' : 'Filters';
  const sort = $('sort'),
    group = $('group'),
    filters = $('advanced');
  clear(
    sort,
    sortNames.map((x, i) => offered(sortFields[i]) ? E('option', { value: i, text: x }) : null),
    Array.from(catalogueFields.values(),f=>[E('option',{value:'+'+f.key,text:f.label+' ↑'}),E('option',{value:'-'+f.key,text:f.label+' ↓'})])
  );
  sort.value = p.CustomSort || String(p.SortIndex);
  clear(
    group,
    ['None', 'Year', 'Artist', 'Developer', 'Publisher', 'Type','Rating','Status'].filter(offered).map((x) =>
      E('option', { value: x, text: x })
    ),Array.from(catalogueFields.values(),f=>E('option',{value:f.key,text:f.label}))
  );
  group.value = p.GroupBy;
  filters.hidden = !p.AdvancedFilters;
  clear(filters);
  if (p.AdvancedFilters) {
    for (const c of state.sidebarOptions.filter((c) => catalogueFields.has(c.key) || p.SidebarCategories.includes(c.key) || ['Rating','Status'].includes(c.key))) {
      if(['MultiList','MultiCustomList'].includes(catalogueFields.get(c.key)?.kind)){
        const chosen=Array.isArray(nav[c.key])?nav[c.key]:nav[c.key]?[nav[c.key]]:[];
        const detail=E('details',{class:'multi-field'},E('summary',{text:c.label+(chosen.length?' ('+chosen.length+')':'')}),E('div',{class:'multi-field-options'},(state.choices[c.key]||[]).map(v=>check(v,chosen.some(x=>same(x,v)),on=>{const values=on?[...chosen,v]:chosen.filter(x=>!same(x,v)); if(values.length)nav[c.key]=values;else delete nav[c.key];page=0;renderAll(); document.querySelector('[data-facet='+JSON.stringify(c.key)+']')?.setAttribute('open','');}))));
        detail.dataset.facet=c.key;filters.append(detail);continue;
      }
      filters.append(
        select(
          [{ value: '', label: 'All ' + noun(c.label) }, ...(state.choices[c.key] || [])],
          nav[c.key] || '',
          (v) => {
            if (v) nav[c.key] = v;
            else delete nav[c.key];
            page = 0;
            renderAll();
          },
          { 'aria-label': c.label }
        )
      );
    }
  }
  const chips = $('activeFilters');
  clear(
    chips,
    Object.entries(nav).map(([k, v]) =>
      btn((catalogueFields.get(k)?.label || nameFor[k] || state.preferences.CustomLists?.[k]?.Name || k) + ': ' + v + ' ×', () => {delete nav[k];page=0;renderAll();}, 'chip')
    )
  );
  chips.hidden = !chips.childElementCount;
}

function statisticsRows(rows, key) {
  const counts = new Map();
  for (const row of rows) {
    const label = String(row[key] ?? '').trim(),
      id = choiceKey(label);
    if (!counts.has(id)) counts.set(id, [label || '(Not assigned)', 0]);
    counts.get(id)[1]++;
  }
  return [...counts.values()].sort((a, b) => b[1] - a[1]);
}
function genreList(w) {
  return unique((w.Genres || []).filter(Boolean));
}
function genreControl(draft, set, render, label) {
  const chosen = genreList(draft),
    options = unique([...genreOptions(draft.Type), ...chosen]);
  function update(values) {
    set('Genres', values);
    render();
  }
  const extra = E(
    'details',
    { class: 'genre-more' },
    E('summary', { text: chosen.length > 1 ? chosen.slice(1).join(', ') : 'More genres' })
  );
  const primary = select(
    [{ value: '', label: 'Not set' }, ...options],
    options.find((g) => same(g, chosen[0])) || '',
    (v) =>
      update(
        v ? unique([v, ...(chosen.some((g) => same(g, v)) ? chosen : chosen.slice(1))]) : chosen.slice(1)
      ),
    { 'aria-label': 'Genre' }
  );
  for (const option of options) {
    if (same(option, chosen[0])) continue;
    extra.append(
      check(
        option,
        chosen.some((g) => same(g, option)),
        (on) => {
          update(on ? [...chosen, option] : chosen.filter((g) => !same(g, option)));
          const panel = $('modal').querySelector('.genre-more');
          if (panel) panel.open = true;
        }
      )
    );
  }
  return E(
    'div',
    { class: 'field' },
    txt(label, 'field-label'),
    E(
      'div',
      { class: 'type-row' },
      primary,
      iconButton('plus', 'Add genre', async () => {
        const name = (await inlineName('New genre'))?.trim();
        if (!name) return;
        const existing = genreOptions(draft.Type).find((g) => same(g, name));
        if (existing || (await mutation('genreChoice', { type: draft.Type, op: 'add', name })))
          update(unique([existing || name, ...chosen]));
      })
    ),
    options.length > 1 ? extra : null
  );
}

function dropZone(node, kind, accept, absolute = false) {
  node.classList.add('drop-target');
  node.addEventListener('dragover', (e) => {
    if (!e.dataTransfer.types.includes('Files')) return;
    e.preventDefault();
    e.stopPropagation();
    e.dataTransfer.dropEffect = 'copy';
    node.classList.add('dragging');
  });
  node.addEventListener('dragleave', (e) => {
    if (!node.contains(e.relatedTarget)) node.classList.remove('dragging');
  });
  node.addEventListener('drop', (e) => {
    e.preventDefault();
    e.stopPropagation();
    node.classList.remove('dragging');
    const files = Array.from(e.dataTransfer.files);
    if (files.length)
      safe(async () => {
        const paths = await rpc('drop', { kind, absolute }, files);
        if (node.isConnected) accept(paths);
      });
  });
  return node;
}
function fieldLabel(editor, key, fallback=key, builtIn=false) {
  const labels=(builtIn?editor?.BuiltInLabels:editor?.Labels)||{};
  const match=Object.keys(labels).find(k=>same(k,key));
  return match ? labels[match] : fallback;
}
function ruleFor(editor, k) {
  return editor?.Rules?.find((r) => same(k, r.Name));
}
function validateDraftNumbers(cfg, draft) {
  for (const [key, value] of Object.entries(draft.Custom)) {
    if (ruleFor(cfg, key)?.Kind !== 'Number' || value === '') continue;
    if (!/^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?$/.test(value.trim()))
      throw new Error('Invalid number value for ' + key + '.');
  }
}
function customControl(cfg, draft, k, touched=()=>{}) {
  const key = Object.keys(draft.Custom).find((n) => same(n, k)) || k;
  const value = draft.Custom[key] || '',
    rule = ruleFor(cfg, k);
  return typedControl(rule,fieldLabel(cfg,k),value,dirty(v=>{draft.Custom[key]=v;touched();}));
}
function fieldImage(value,label) {
  return value?.startsWith('scm-artwork:') ? E('img',{class:'field-image',alt:label,src:'field-media/?ref='+encodeURIComponent(value)}) : null;
}
function multiValues(value) {
  try {const v=JSON.parse(value||'[]');return Array.isArray(v)?v.filter(x=>typeof x==='string'):[];}catch{return [];}
}
function listEntries(rule) {
  const values=listValues(rule.Source)||[], ids=state.preferences.CustomLists?.[rule.Source]?.EntryIds||{};
  return values.map(name=>({label:name,value:rule.Kind==='MultiCustomList'?(Object.entries(ids).find(([n])=>same(n,name))?.[1]||''):name})).filter(v=>v.value);
}
async function addEntryInline(rule,done) {
  const name=(await inlineName('New list entry'))?.trim();if(!name)return;
  if (settingsDraft) {stageChoice(rule.Source,{op:'add',old:'',name});done(name);return;}
  if(await mutation('customListEntry',{list:rule.Source,name}))done(name);
}
function typedControl(rule,k,value,change) {
  switch (rule?.Kind) {
    case 'Text':
      return field(k,area(value,change,{'aria-label':k,rows:4}));
    case 'CustomList': {
      const entries=listValues(rule.Source)||[];
      const picker=select([{value:'',label:'Not set'},...unique([...entries,value].filter(Boolean))],
        entries.find(v=>same(v,value))??value,change,{'aria-label':k,'data-help':'Edit entries in Settings → Custom Lists.'});
      return E('div',{class:'field'},txt(k,'field-label'),row(picker,iconButton('plus','Add '+k+' entry',()=>addEntryInline(rule,name=>{
        picker.append(E('option',{value:name,text:name}));picker.value=name;change(name);
      }))));
    }
    case 'MultiList':
    case 'MultiCustomList': {
      let chosen=multiValues(value);
      const choices=()=>rule.Kind==='MultiCustomList'?listEntries(rule):rule.Options.map(v=>({label:v,value:v}));
      const items=E('div',{class:'multi-field-options'});
      const summary=txt('','multi-summary'), search=input('',()=>draw(),{placeholder:'Find values', 'aria-label':'Find '+k+' values'});
      function draw(){
        const all=choices();summary.textContent=all.filter(o=>chosen.includes(o.value)).map(o=>o.label).join(', ')||'Not set';
        clear(items,...all.filter(o=>!search.value||choiceKey(o.label).includes(choiceKey(search.value))).map(o=>check(o.label,chosen.includes(o.value),on=>{
          chosen=on?[...chosen,o.value]:chosen.filter(x=>x!==o.value);change(JSON.stringify(chosen));draw();
        })));
      }
      const details=E('details',{class:'multi-field'},E('summary',{},summary),search,items,
        rule.Kind==='MultiCustomList'&&!settingsDraft?btn('New entry',()=>addEntryInline(rule,name=>{
          const entry=choices().find(o=>same(o.label,name));if(entry){chosen=[...new Set([...chosen,entry.value])];change(JSON.stringify(chosen));draw();}
        })):null);
      draw();return E('div',{class:'field'},txt(k,'field-label'),details);
    }
    case 'Duration':return field(k,input(value,change,{placeholder:'HH:MM:SS or seconds','aria-label':k}));
    case 'Progress':return field(k,row(input(value,change,{inputmode:'decimal',placeholder:'0–100','aria-label':k}),txt('%','muted')));

    case 'Image': {
      const preview=fieldImage(value,k);
      const path=pathField(k,value,'image',v=>{if(preview) preview.hidden=true;change(v);},true);
      if (preview) {path.querySelector('input').value='';path.querySelector('input').placeholder='Saved in SCM';}
      const clearImage=iconButton('remove','Clear '+k,()=>{
        path.querySelector('input').value='';path.querySelector('input').placeholder='';
        if (preview) preview.hidden=true;
        change('');
      });
      return E('div',{class:'image-value'},path,clearImage,preview);
    }
    case 'List':
      return field(
        k,
        select(
          [{ value: '', label: 'Not set' }, ...unique([...rule.Options, value].filter(Boolean))],
          rule.Options.find((x) => same(x, value)) ?? value,
          change,
          { 'aria-label': k }
        )
      );
    case 'Checkbox':
      return check(k, same(value, 'true'), (on) => change(String(on)));
    case 'Date': {
      const d = input(
        displayDate(value),
        (v) => {
          change(v);
          picker.value = isoDate(parseEuropeanDate(v)) || '';
        },
        {
          'aria-label': k,
          placeholder: 'DD/MM/YYYY',
          maxlength: 10,
        }
      );
      const picker = E('input', {
        type: 'date',
        'aria-label': 'Choose ' + k,
        class: 'calendar-input',
        value: isoDate(parseEuropeanDate(value)) || '',
        on: {
          change: (e) => {
            d.value = displayDate(e.target.value);
            change(d.value);
          },
        },
      });
      return E(
        'div',
        { class: 'field' },
        txt(k, 'field-label'),
        E(
          'div',
          { class: 'type-row date-row' },
          d,
          E('div', { class: 'calendar-button' }, pictogram('calendar'), picker)
        )
      );
    }
    case 'Number':
      // A native number input reports both an incomplete exponent and a clear as ''.
      return field(rule.Unit?k+' ('+rule.Unit+')':k, input(value, change, { inputmode: 'decimal', 'aria-label': k }));
    case 'Link':
      return field(k, input(value, change, { type: 'url', 'aria-label':k, placeholder: 'https://' }));
    default:
      return field(k, input(value, change,{'aria-label':k}));
  }
}
function visibleExtras(editor) {
  return (editor?.ExtraFields || []).filter(name => !(editor.HiddenFields || []).some(x => same(x, name)));
}
const fieldKinds = [
  ['Caption','Caption','One line for a name, title or short label.'],
  ['Text','Text','Multiple lines for notes and descriptions.'],
  ['Date','Date','Enter a date as DD/MM/YYYY or use the calendar.'],
  ['Number','Value','A number that sorts numerically.'],
  ['Image','Image','SCM copies the image into its managed artwork folder.'],
  ['Checkbox','CheckBox','A yes or no value.'],
  ['Link','Link','A website address starting with http:// or https://.'],
  ['List','Simple List','Choose one of the values defined for this field.'],
  ['CustomList','Custom List','Choose a named entry from a reusable list with its own fields.'],
  ['MultiList','Simple List (multiple)','Choose several predefined values.'],
  ['MultiCustomList','Custom List (multiple)','Choose several entries linked by permanent identifiers.'],
  ['Duration','Duration','Time as HH:MM:SS or seconds.'],
  ['Progress','Progress','Percentage from 0 to 100.']
];
function fieldRulesEditor(editor, nested=false, onChange=()=>{}, lists=state.preferences.CustomLists, starterFields=[]) {
  const node = E('div', { class: 'field-manager' });
  editor.Rules ??= [];
  editor.Labels ??= {};
  editor.BuiltInLabels ??= {};
  editor.HiddenFields ??= [];
  editor.RemovedFields ??= [];
  editor.BuiltIns ??= {};
  const builtins = nested ? [] : state.optionalFields;
  const kinds = fieldKinds.filter(([v])=>!nested || !['CustomList','MultiCustomList'].includes(v)).map(([value,label])=>({value,label}));
  const help = kind => fieldKinds.find(([v])=>v===kind)?.[2];
  const kindPicker = (kind,label,fn) => select(kinds,kind,fn,{'aria-label':label,'data-help':help(kind)});
  function redraw() {
    markSettings();
    draw();
    onChange();
  }
  function toggle(key, custom, on) {
    const list = custom ? 'HiddenFields' : 'VisibleFields';
    editor[list] = editor[list].filter(v => !same(v, key));
    if (custom !== on) editor[list].push(key);
    markSettings();
    onChange();
  }
  function makeRule(key,kind) {
    return {Name:key,Kind:kind,Options:[],Source:['CustomList','MultiCustomList'].includes(kind) ? (starterSources.includes(key)?key:Object.keys(lists)[0]) : ''};
  }
  function entry(defaultName, key, custom) {
    const name=fieldLabel(editor,key,defaultName,!custom);
    const active = custom ? visibleExtras(editor).includes(key) : editor.VisibleFields.includes(key);
    const rule = custom ? ruleFor(editor,key) : editor.BuiltIns[key];
    const nativeKind = starterSources.includes(key)?'CustomList':({Date:'Date',Notes:'Text',Genre:'List'}[key]||'Caption');
    const kind = rule?.Kind || (custom?'Caption':nativeKind);
    const drop = () => {
      toggle(key, custom, custom);
      editor.RemovedFields.push(custom ? '@' + key : key);
      if (custom) {
        editor.ExtraFields = editor.ExtraFields.filter(x => !same(x, key));
        editor.Rules = editor.Rules.filter(r => !same(r.Name, key));
        delete editor.Labels[key];
      } else delete editor.BuiltIns[key];
      redraw();
    };
    const label = check(name,active,on=>toggle(key,custom,on));
    const i=editor.ExtraFields.indexOf(key); const move=delta=>{const a=editor.ExtraFields;[a[i],a[i+delta]]=[a[i+delta],a[i]];redraw();};
    const starter = !custom || starterFields.some(f=>same(f,name));
    if (starter || nested) label.querySelector('input').setAttribute('aria-label',nested?'Show '+name:name);
    if (starter) label.append(txt('Built-in','field-source'));
    label.dataset.help = 'Hide this field without deleting saved values.';
    return E('div', {class:'field-entry'},label,
      kindPicker(kind,name + ' field type',next=>{
        const updated = makeRule(key,next);
        if (!custom) {
          if (next===nativeKind) delete editor.BuiltIns[key];
          else editor.BuiltIns[key]=updated;
        } else if (rule) Object.assign(rule,updated);
        else editor.Rules.push(updated);
        redraw();
      }),
      E('div',{class:'field-actions'},
        custom?iconButton('up','Move '+name+' field up',()=>move(-1),{disabled:i===0}):null,
        custom?iconButton('down','Move '+name+' field down',()=>move(1),{disabled:i===editor.ExtraFields.length-1}):null,
        iconButton('edit','Rename '+name+' field',async()=>{
          const caption=(await inlineName('Field caption',name))?.trim();
          if (!caption || same(caption,name) && caption===name) return;
          if (caption.length>80 || (nested && same(caption,'Name')) || editor.ExtraFields.some(k=>(!custom||!same(k,key))&&same(fieldLabel(editor,k),caption)) || builtins.some(f=>(custom||f.key!==key)&&!editor.RemovedFields.includes(f.key)&&same(fieldLabel(editor,f.key,f.label,true),caption))) throw new Error('Choose a unique field caption.');
          (custom?editor.Labels:editor.BuiltInLabels)[key]=caption; redraw();
        }),
        iconButton('remove', 'Delete ' + name + ' field', drop)),
      ['List','MultiList'].includes(rule?.Kind) ? field('Choices, one per line',
        area(rule.Options.join('\n'), dirty(v => rule.Options = v.split(/\r?\n/)))) : null,
      rule?.Kind==='Number' ? field('Unit (optional)',input(rule.Unit||'',dirty(v=>rule.Unit=v))) : null,
      kind==='List' && !custom && !rule ? txt('Edit choices in Genres','field-note muted') : null,
      ['CustomList','MultiCustomList'].includes(kind) ? field('Use list',select(Object.entries(lists).map(([value,l])=>({value,label:l.Name})),
        rule?.Source || key,source=>{
          if (!custom && key===source && kind==='CustomList') delete editor.BuiltIns[key];
          else if (custom) rule.Source=source;
          else editor.BuiltIns[key]={...makeRule(key,kind),Source:source};
          redraw();
        },{'aria-label':name+' custom list'})) : null);
  }
  function draw() {
    const removed = editor.RemovedFields;
    const available = builtins.filter(f => removed.includes(f.key));
    const name = input('', () => {}, {placeholder:'New field name', 'aria-label':'New field name', maxlength:80});
    const kind = kindPicker('Caption','New field type',v=>kind.dataset.help=help(v));
    const add = () => {
      const caption = name.value.trim();
      let key = caption;
      if (!key || key in Object.prototype || key.length>80) throw new Error('Enter a field name.');
      if (editor.ExtraFields.some(x => same(fieldLabel(editor,x),caption)) || builtins.some(f => !removed.includes(f.key)&&same(fieldLabel(editor,f.key,f.label,true),caption)) || (nested && same(caption,'Name')))
        throw new Error('This field already exists.');
      if (editor.ExtraFields.some(x=>same(x,key)) || builtins.some(f=>same(f.key,key))) {
        key = "field-" + crypto.randomUUID();
        editor.Labels[key]=caption;
      }
      editor.ExtraFields.push(key);
      editor.RemovedFields = removed.filter(x => !same(x,'@' + key));
      editor.Rules.push(makeRule(key,kind.value));
      redraw();
      node.querySelector('.field-add input').focus();
    };
    name.onkeydown = e => { if (e.key === 'Enter') {e.preventDefault(); safe(add);} };
    clear(node,
      E('h3',{text:'Visible editor fields'}),
      E('p',{class:'muted',text:nested?'Entry fields are available to every entry in this list.':'Uncheck to hide or use × to remove. Both keep saved values.'}),
      E('div',{class:'field-add'},name,kind,btn('Add field',add)),
      E('div',{class:'field-list'},
        editor.ExtraFields.map(key => entry(key,key,true)),
        builtins.filter(f => !removed.includes(f.key)).map(f => entry(f.label,f.key,false))),
      available.length ? select([{value:'',label:'Restore built-in field…'},...available.map(f=>({value:f.key,label:f.label}))],'',key=>{
        if (!key) return;
        editor.RemovedFields = removed.filter(x=>x!==key);
        toggle(key,false,true);
        redraw();
      },{'aria-label':'Restore built-in field'}) : null);
  }
  draw();
  return node;
}
function editorFor(type) {
  const map = state.typeConfig || {};
  return (map[type] || Object.entries(map).find(([k]) => same(k, type))?.[1])?.editor;
}
function typeIcon(type) {
  const icon = editorFor(type)?.Icon;
  return icon
    ? E('img', {
        class: 'type-icon',
        src: 'type-media/?name=' + encodeURIComponent(type),
        alt: '',
        on: { error: (e) => (e.target.hidden = true) },
      })
    : null;
}
const defaultCardFields = ['Title', 'Type', 'Year', 'Rating', 'Favorite'];
const cardChoices = [
  ...defaultCardFields,
  'Creator',
  'Developer',
  'Circle',
  'Genre',
  'Engine',
  'Status',
  'Collection',
  'Franchise',
  'Date',
  'TagsText',
  'RJ',
  'RE',
];
function cardInfo(w, alternative) {
  const fields = (state.preferences.CardFields ?? defaultCardFields).filter(offered);
  const texts = fields
    .filter((k) => !['Title', 'Favorite', 'Rating'].includes(k))
    .map((k) => (k === 'Date' && !editorFor(w.Type)?.BuiltIns?.Date ? displayDate(w.Date) : k === 'Year' && w.Year === 'Unknown' ? '' : val(w, k)))
    .filter(Boolean);
  const star = fields.includes('Favorite') && w.Favorite ? '♥' : '';
  const rating = fields.includes('Rating') ? ratingText(w.Rating) : '';
  return E(
    'div',
    { class: 'card-meta' },
    fields.includes('Title') ? txt(title(w), 'card-title') : null,
    alternative ? E('span', { class: 'matching-title', text: alternative, title: alternative }) : null,
    texts.length || star || rating
      ? E(
          'div',
          { class: 'card-subtitle' },
          fields.includes('Type') ? typeIcon(w.Type) : null,
          txt(texts.join(' · '), 'card-values'),
          txt([star, rating].filter(Boolean).join(' '), 'star')
        )
      : null
  );
}
function profileSettings(content) {
  let selected = state.profile;
  const actions = E('div', { class: 'stack' });
  const open = btn('Open', () => switchProfile(selected));
  function draw() {
    const last = state.profiles.length === 1;
    open.disabled = selected === state.profile;
    async function manage(op) {
      const name =
        op === 'delete'
          ? ''
          : (
              await inlineName(
                op === 'rename' ? 'Rename library' : 'Duplicate library',
                op === 'rename' ? selected : selected + ' copy'
              )
            )?.trim();
      if (op !== 'delete' && !name) return;
      if (
        op === 'delete' &&
        !(await confirmAction(
          'Delete ' + selected + '?',
          'SCM moves this library to the RemovedProfiles folder. Shared artwork and original files are kept.',
          'Delete'
        ))
      )
        return;
      if (await mutation('manageProfile', { op, name, source: selected })) openSettings('General');
    }
    clear(
      actions,
      row(
        btn('New library…', createProfile, 'primary'),
        btn('Duplicate', () => manage('duplicate')),
        btn('Rename', () => manage('rename')),
        btn('Delete', () => manage('delete'), 'danger', { disabled: last })
      ),
      E('p', {
        class: 'muted',
        text: last ? 'Create another library to enable deletion.' :
          selected === state.profile ? 'Deleting this library opens another available library.' :
          'Removed libraries are kept in the RemovedProfiles folder.',
      })
    );
  }
  draw();
  content.append(
    section(
      'Manage libraries',
      E('div', {class:'library-picker'},
        field('Library', select(state.profiles, selected, (v) => {
          selected = v;
          draw();
        }, { 'aria-label': 'Library to manage' })),
        open
      ),
      actions
    )
  );
}
const layoutKeys = [
  'ContinuousScroll',
  'FitCoverHeight',
  'GalleryShape',
  'CardWidth',
  'CardFields',
  'Gallery',
  'GroupBy',
  'SortIndex',
  'CustomSort',
  'AdvancedFilters',
  'SidebarCategories',
  'CollapsedCategories',
  'SidebarWidth',
  'DetailsWidth',
  'TableSortProperty',
  'TableSortDescending',
  'ColumnOrder',
  'ColumnWidths',
  'Density',
];
function layoutValues(p) {
  return Object.fromEntries(layoutKeys.filter((k) => Object.hasOwn(p, k)).map((k) => [k, clone(p[k])]));
}
function layoutSettings(content) {
  const p = state.preferences,
    layouts = p.LayoutPresets || {};
  const fields = new Set(p.CardFields ?? defaultCardFields);
  let width = p.CardWidth || 156,
    masonry = p.FitCoverHeight !== false,
    shape = p.GalleryShape || 'Portrait',
    continuous = !!p.ContinuousScroll;
  const size = txt(width + ' px');
  const values = () => ({
    ContinuousScroll: continuous,
    FitCoverHeight: masonry,
    GalleryShape: shape,
    CardWidth: width,
    CardFields: [...cardChoices,...catalogueFields.keys()].filter((k) => fields.has(k)),
  });
  function apply(data) {
    stageLayout(data);
    openSettings('Layout');
  }
  const update = fn => value=>{fn(value);stageLayout(values());};
  const names = Object.keys(layouts);
  let chosen = names[0];
  content.append(
    section(
      'Catalogue display',
      check(
        'Continuous scrolling in gallery and table',
        continuous,
        update((on) => (continuous = on))
      ),
      E('h3', { text: 'Gallery cards' }),
      field(
        'Gallery layout',
        select(
          [{ value: 'masonry', label: 'Dynamic — fit cover height' }, { value: 'uniform', label: 'Uniform' }],
          masonry ? 'masonry' : 'uniform',
          update((v) => (masonry = v === 'masonry')),
          { 'aria-label': 'Gallery layout' }
        )
      ),
      field('Uniform cover shape',select(['Portrait','Square','Landscape'],shape,update(v=>shape=v))),
      row(txt('Minimum width'), size),
      E('input', {
        type: 'range',
        min: 110,
        max: 320,
        step: 1,
        value: width,
        'aria-label': 'Card width',
        on: {
          input: update((event) => {
            width = Number(event.target.value);
            size.textContent = width + ' px';
          }),
        },
      }),
      E(
        'div',
        { class: 'grid-3' },
        [...cardChoices,...catalogueFields.keys()].filter(offered).map((k) =>
          check(
            { Creator: 'Artist', Circle: 'Publisher', TagsText: 'Tags' }[k] || catalogueFields.get(k)?.label || k,
            fields.has(k),
            update((on) => (on ? fields.add(k) : fields.delete(k)))
          )
        )
      ),

    ),
    section(
      'Window sizes',
      E('p', {class:'muted',text:'SCM remembers manual sizes for this library. Restore automatic sizing to fit each window to the available screen.'}),
      row(btn('Reset window sizes', async () => {
        settingsDraft.resetWindows=true;markSettings();toast('Windows will resize on Apply');
      }))
    ),
    section(
      'Layout presets',
      E('p', {
        class: 'muted',
        text: 'Save the current view, sorting, grouping, sidebar, panel and table sizes, density and card settings.',
      }),
      btn('Create preset', async () => {
        const name = (await inlineName('Layout name'))?.trim();
        if (!name) return;
        if (Object.hasOwn(layouts, name) && !(await confirmAction('Replace preset?', name))) return;
        const data = values();
        await apply({ ...data, LayoutPresets: { ...layouts, [name]: { ...layoutValues(p), ...data } } });
      }),
      names.length
        ? field(
            'Saved layout',
            select(names, chosen, (v) => (chosen = v), { 'aria-label': 'Saved layout' })
          )
        : null,
      names.length
        ? row(
            btn('Load preset', () => apply(layoutValues(layouts[chosen]))),
            btn(
              'Delete preset',
              async () => {
                if (!(await confirmAction('Delete preset?', chosen, 'Delete'))) return;
                const remaining = { ...layouts };
                delete remaining[chosen];
                apply({LayoutPresets:remaining});
              },
              'danger'
            )
          )
        : null
    )
  );
}

// Retain measured page proportions when releasing images outside the viewport.
function continuousPages(content, names, url, start, track) {
  const stage = E('div', {
    class: 'reader-stage continuous',
    tabindex: '0',
    'aria-label': 'Continuous pages',
  });
  const pages = names.map((name, i) =>
    E('div', { class: 'scroll-page', 'data-page': i, 'aria-label': name })
  );
  stage.append(...pages);
  content.append(stage);
  // The browser can clamp scrollTop while a placeholder shrinks. Preserve the
  // visible page itself and the offset inside it, even during a jump to the end.
  function currentIndex() {
    let lo = 0,
      hi = pages.length - 1;
    while (lo < hi) {
      const mid = Math.ceil((lo + hi) / 2);
      if (pages[mid].offsetTop <= stage.scrollTop + 2) lo = mid;
      else hi = mid - 1;
    }
    return lo;
  }
  let last = start;
  function report() {
    const i = currentIndex();
    if (last !== i) {
      last = i;
      track(i);
    }
  }
  const observer = new IntersectionObserver(
    (entries) => {
      for (const { target, isIntersecting } of entries) {
        if (!isIntersecting) {
          target.replaceChildren();
          continue;
        }
        if (target.childElementCount) continue;
        const i = Number(target.dataset.page);
        const img = E('img', {
          alt: 'Page ' + (i + 1),
          on: {
            load: () => {
              if (img.parentNode !== target || !target.isConnected) return;
              const anchor = pages[currentIndex()];
              const offset = stage.scrollTop - anchor.offsetTop;
              target.style.aspectRatio = img.naturalWidth + ' / ' + img.naturalHeight;
              stage.scrollTop = anchor.offsetTop + offset;
              report();
            },
            error: () => {
              if (img.parentNode === target)
                target.replaceChildren(txt('Cannot display page ' + (i + 1), 'muted'));
            },
          },
        });
        target.append(img);
        img.src = url(i, 'full');
      }
    },
    { root: stage, rootMargin: '100% 0px' }
  );
  const frame = requestAnimationFrame(() => {
    stage.scrollTop = pages[start].offsetTop;
    for (const page of pages) observer.observe(page);
  });
  stage.addEventListener('scroll', report);
  return () => {
    cancelAnimationFrame(frame);
    stage.removeEventListener('scroll', report);
    observer.disconnect();
    stage.replaceChildren();
  };
}

let catalogueObserver = null;
// Divide only on row boundaries. Keep measured placeholders for offscreen batches
// so large scroll jumps work in both directions without retaining card nodes.
function catalogueAnchor(container) {
  const offset = container.scrollTop;
  if (offset <= 1) return null;
  if (container.scrollHeight - container.clientHeight - offset <= 2) return { end: true };
  const viewport = container.getBoundingClientRect();
  const item = Array.from(container.querySelectorAll('[data-work]')).find((node) => {
    const r = node.getBoundingClientRect();
    return r.bottom > viewport.top && r.top < viewport.bottom;
  });
  return item ? { id: item.dataset.work, top: item.getBoundingClientRect().top - viewport.top } : null;
}
function restoreCatalogueAnchor(container, anchor) {
  if (anchor.end) {
    container.scrollTop = container.scrollHeight;
    return true;
  }
  const node = Array.from(container.querySelectorAll('[data-work]')).find(
    (n) => n.dataset.work === anchor.id
  );
  if (!node) return false;
  container.scrollTop +=
    node.getBoundingClientRect().top - container.getBoundingClientRect().top - anchor.top;
  return true;
}
function windowCatalogue(container, groups, ordered, batch, gallery, initialAnchor = null) {
  visibleCards.clear();
  const counts = new Map(
    groups.map(([label, items, key]) => [gallery ? key : choiceKey(label), items.length])
  );
  const table = gallery ? null : renderTable([]);
  const parent = table || container;
  if (table) container.append(table);
  let columns = 1,
    gap = 0,
    rowHeight;
  if (gallery) {
    const sample = E('div', { class: 'gallery' }, card(ordered[0]));
    container.append(sample);
    const css = getComputedStyle(sample);
    columns = Math.max(1, css.gridTemplateColumns.split(' ').length);
    gap = parseFloat(css.rowGap) || 0;
    rowHeight = sample.getBoundingClientRect().height + gap;
    sample.remove();
  } else {
    const sample = renderTable([ordered[0]]).tBodies[0];
    table.tBodies[0].replaceWith(sample);
    rowHeight = sample.querySelector('.work-row').getBoundingClientRect().height;
    sample.remove();
  }
  rowHeight = Math.max(rowHeight, gallery ? 120 : 24);
  const slots = new Map();
  function park(slot, data, height) {
    if (gallery) {
      for (const node of slot.querySelectorAll('[data-work]')) {
        masonryObserver?.unobserve(node);
        visibleCards.delete(node.dataset.work);
      }
      const creation = slot.querySelector('.gallery-add-card');
      if (creation) masonryObserver?.unobserve(creation);
      slot.replaceChildren();
      slot.style.height = height + 'px';
    } else {
      const spacer = E('td', { colspan: table.tHead.rows[0].cells.length });
      spacer.style.cssText = 'padding:0;border:0;height:' + height + 'px';
      slot.replaceChildren(E('tr', { 'aria-hidden': 'true' }, spacer));
    }
    data.live = false;
  }
  function show(slot, data) {
    slot.style.height = '';
    const rows = ordered.slice(data.start, data.end);
    if (gallery) renderGallery(slot, groups, rows, true, data.previous, counts, data.end === ordered.length);
    else slot.replaceChildren(...Array.from(renderTable(rows, counts, data.previous).tBodies[0].children));
    data.live = true;
  }
  const observer = new IntersectionObserver(
    (entries) => {
      if (catalogueObserver !== handle) return;
      const anchor = catalogueAnchor(container);
      let aboveDelta = 0;
      for (const entry of entries) {
        const slot = entry.target,
          data = slots.get(slot),
          before = slot.getBoundingClientRect();
        if (entry.isIntersecting && !data.live) show(slot, data);
        else if (!entry.isIntersecting && data.live) park(slot, data, before.height);
        if (before.bottom <= container.getBoundingClientRect().top)
          aboveDelta += slot.getBoundingClientRect().height - before.height;
      }
      if (!anchor || !restoreCatalogueAnchor(container, anchor)) container.scrollTop += aboveDelta;
    },
    { root: container, rootMargin: '650px 0px' }
  );
  const width = container.clientWidth;
  const resize = new ResizeObserver(() => {
    if (catalogueObserver === handle && gallery && container.clientWidth !== width) renderAll();
  });
  const handle = {
    disconnect() {
      observer.disconnect();
      resize.disconnect();
    },
    mount(index) {
      for (const [slot, data] of slots) {
        if (index < data.start || index >= data.end) continue;
        if (!data.live) show(slot, data);
        break;
      }
    },
  };
  catalogueObserver = handle;
  const anchorIndex = initialAnchor?.id ? ordered.findIndex((w) => w.Id === initialAnchor.id) : -1;
  let start = 0,
    end = 0,
    lines = 0,
    headings = 0,
    previous;
  function flush() {
    const slot = E(gallery ? 'div' : 'tbody');
    if (gallery) {
      slot.style.display = 'flow-root';
      if (end < ordered.length) slot.style.paddingBottom = gap + 'px';
    }
    const data = { start, end, previous };
    slots.set(slot, data);
    park(slot, data, Math.max(1, (lines + (gallery && end === ordered.length ? 1 : 0)) * rowHeight + headings * 46));
    parent.append(slot);
    if (anchorIndex >= start && anchorIndex < end) show(slot, data);
    observer.observe(slot);
    start = end;
    lines = headings = 0;
    previous = undefined;
  }
  for (const [label, items, key] of groups) {
    if (label) headings++;
    for (let i = 0; i < items.length; i += columns) {
      if (start === end && i > 0) previous = gallery ? key : choiceKey(label);
      lines++;
      end += Math.min(columns, items.length - i);
      if (end - start >= batch || end === ordered.length) flush();
    }
  }
  if (gallery) resize.observe(container);
}

// Both keyboard navigation and a completed popup save refer to the full sorted
// result set. Mount only the target batch, then reveal it inside the list.
function revealItem(id, focus = false) {
  const n = $('results');
  const index = resultOrder.findIndex((w) => w.Id === id);
  if (index < 0) return;
  catalogueObserver?.mount(index);
  const target = Array.from(n.querySelectorAll('[data-work]')).find((el) => el.dataset.work === id);
  if (!target) return;
  const box = n.getBoundingClientRect(),
    r = target.getBoundingClientRect();
  const top = box.top + (n.querySelector('thead')?.offsetHeight || 0);
  if (r.top < top || r.height > box.bottom - top) n.scrollTop += r.top - top;
  else if (r.bottom > box.bottom) n.scrollTop += r.bottom - box.bottom;
  if (focus) target.focus({ preventScroll: true });
}
let resultOrder = [];
function navigateResults(e) {
  if (
    e.target.closest?.('thead') ||
    $('modal').open ||
    ['INPUT', 'SELECT', 'TEXTAREA'].includes(e.target.tagName)
  )
    return;
  const current = e.target.closest?.('[data-work]');
  if (!current) return;
  const i = resultOrder.findIndex((w) => w.Id === current.dataset.work);
  if (i < 0) return;
  if (e.key === 'Enter') {
    e.preventDefault();
    safe(() => openPreferred(resultOrder[i]));
    return;
  }
  const index = {
    Home: 0,
    End: resultOrder.length - 1,
    ArrowRight: i + 1,
    ArrowDown: i + 1,
    ArrowLeft: i - 1,
    ArrowUp: i - 1,
  }[e.key];
  if (!Number.isInteger(index)) return;
  e.preventDefault();
  const next = resultOrder[Math.max(0, Math.min(resultOrder.length - 1, index))];
  chooseWork(next);
  revealItem(next.Id, true);
}

function ratingText(points) {
  return points ? points + ' ★' : '';
}

function ratingControl(points, save, needsChoice = false) {
  const group = E('div', { class: 'rating-control', role: 'group', 'aria-label': 'Personal rating' });
  const reset = btn('☆', () => commit(0), 'rating-star unrated', {
    'aria-label': 'Unrated', title: 'Unrated (clear rating)',
  });
  group.append(reset);
  const stars = [];
  let value = points || 0, hasSelection = false;
  async function commit(next) {
    const keyboardFocus = group.contains(document.activeElement);
    await save(next);
    if (keyboardFocus && !group.isConnected) {
      const current = $('detailBody').querySelectorAll('.rating-star');
      current[next]?.focus({ preventScroll: true });
    }
    value = next;
    hasSelection = true;
    paint();
  }
  for (let i = 1; i <= 5; i++) {
    const label = i + (i === 1 ? ' star' : ' stars');
    const button = btn('★', () => commit(i), 'rating-star', {
      'aria-label': label,
      title: label,
    });
    stars.push(button);
    group.append(button);
  }
  function paint() {
    group.setAttribute('aria-label', 'Personal rating, ' + (value ? value + ' of 5' :
      needsChoice && !hasSelection ? 'choose a rating' : 'unrated'));
    stars.forEach((star, i) => {
      star.classList.toggle('filled', value >= i + 1);
      star.setAttribute('aria-pressed', String(value === i + 1));
    });
    const unrated = value === 0 && (!needsChoice || hasSelection);
    reset.classList.toggle('cleared', unrated);
    reset.setAttribute('aria-pressed', String(unrated));
  }
  paint();
  return group;
}

// Keep DOM order for keyboard traversal. CSS provides the same column count as
// the uniform gallery. Pack each new card into the shortest available column.
let masonryObserver;
function layoutMasonry(grid) {
  const css = getComputedStyle(grid);
  const columns = Math.max(1, css.gridTemplateColumns.split(' ').length);
  const heights = new Array(columns).fill(0);
  const gap = parseFloat(css.rowGap) || 0;
  const cards = Array.from(grid.children);
  const sizes = cards.map((node) => node.getBoundingClientRect().height);
  cards.forEach((node, i) => {
    const column = heights.indexOf(Math.min(...heights));
    node.style.setProperty('--masonry-column', column + 1);
    node.style.setProperty('--masonry-top', heights[column] + 'px');
    heights[column] += sizes[i] + gap;
  });
  grid.style.height = Math.max(0, Math.max(...heights) - gap) + 'px';
}
function observeMasonry(grid) {
  if (!masonryObserver) {
    masonryObserver = new ResizeObserver((entries) => {
      const grids = new Set();
      for (const { target } of entries) {
        const owner = target.parentElement;
        if (owner?.isConnected && owner.classList.contains('masonry')) grids.add(owner);
      }
      if (!grids.size) return;
      const results = $('results');
      const anchor = catalogueAnchor(results);
      for (const owner of grids) layoutMasonry(owner);
      if (anchor) restoreCatalogueAnchor(results, anchor);
    });
  }
  layoutMasonry(grid);
  for (const node of grid.children) masonryObserver.observe(node);
}
