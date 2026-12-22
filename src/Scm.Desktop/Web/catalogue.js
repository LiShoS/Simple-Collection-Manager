'use strict';
function searchableFileName(path) {
  const v = String(path ?? '');
  return v.startsWith('scm-artwork:')
    ? ''
    : v
        .replace(/[\\/]+$/, '')
        .split(/[\\/]/)
        .pop() || '';
}
function searchEntry(w) {
  return [
    ...[
      'PrimaryTitle',
      'Creator',
      'Circle',
      'Developer',
      'Collection',
      'Franchise',
      'Date',
      'Type',
      'Engine',
      'Status',
      'RJ',
      'RE',
      'Notes',
    ].map((k) => w[k] || ''),
    w.Date?.startsWith('scm-artwork:')?'':displayDate(w.Date),
    searchableFileName(w.Cover),
    ...(w.AlternativeTitles || []).flatMap(t => [t.Text, ...t.Tags]),
    ...(w.Genres || []),
    ...w.Tags,
    ...Object.entries(w.Custom).flat(),
    ...Array.from(listBindings.get(choiceKey(w.Type))?.keys()||[],key=>listFacet(w,key)).flat(),
    ...w.Editions.flatMap((x) => [
      x.Name,
      x.Language,
      x.Version,
      ...editionTargets(x).map(([,path])=>searchableFileName(path)),
      x.Notes,
      x.Arguments,
    ]),
  ]
    .filter(v=>!String(v).startsWith('scm-artwork:'))
    .join(' ')
    .toLocaleLowerCase();
}
// Canonical keys are independent of labels and cannot shadow CatalogueItem properties.
let catalogueFields = new Map(), schemaSignature = '';
function offered(key) {
  const prop = {Artist:'Creator',Publisher:'Circle',Year:'Date'}[key] || key;
  return !state?.unavailable?.has(prop);
}
// Several fields on one item may point to the same entry.
let listBindings = new Map(), entryNames = new Map();
function entryName(source, id) {
  return entryNames.get(source)?.get(id) || '';
}
function multiDisplay(rule,value) {
  const values=multiValues(value);
  return rule?.Kind==='MultiCustomList'?values.map(v=>entryName(rule.Source,v)).filter(Boolean):values;
}
function durationSeconds(value){
  const v=String(value||'').trim();if(!v)return null;
  if(/^\d+(?:\.\d+)?$/.test(v))return Number(v);
  const a=v.split(':');if(![2,3].includes(a.length)||a.some(x=>!/^\d+$/.test(x))||Number(a.at(-1))>=60||a.length===3&&Number(a[1])>=60)return null;
  return a.reduce((n,x)=>n*60+Number(x),0);
}
function formatDuration(value){
  const n=durationSeconds(value);if(n===null)return value;
  if (!Number.isInteger(n)) return String(value);
  return Math.floor(n/3600)+':'+String(Math.floor(n/60)%60).padStart(2,'0')+':'+String(Math.floor(n)%60).padStart(2,'0');
}
function listFacet(w,key) {
  const sources=listBindings.get(choiceKey(w.Type))?.get(key);
  if (!sources) return starterSources.includes(key) ? [w[key] || ''] : [];
  const values=[];
  for (const source of sources) {
    const value=source.custom
      ? w.Custom?.[source.name] ?? Object.entries(w.Custom||{}).find(([name])=>same(name,source.name))?.[1]
      : source.name==='Genre' ? w.Genres?.[0] : w[source.name];
    if (value) values.push(...(source.multi?multiValues(value).map(v=>entryName(key,v)).filter(Boolean):[value]));
  }
  return values;
}
function listOptions(options,lists) {
  const names=new Set(Object.values(lists||{}).map(l=>choiceKey(l.Name)));
  const base=options.filter(c=>!c.listId).map(c=>{
    if (lists?.[c.key]) return {...c,label:lists[c.key].Name};
    if (c.key.startsWith('@field:') && names.has(choiceKey(c.label))) return {...c,label:c.label+' (field)'};
    return c;
  });
  const added=Object.entries(lists||{}).filter(([id])=>!starterSources.includes(id))
    .map(([key,l])=>({key,label:l.Name,listId:key}));
  return [...base,...added];
}
// Escape the delimiter as well as '%' to keep "field~type" distinct from a literal field name.
function extraKey(name) {
  return '@field:' + choiceKey(name).replaceAll('%', '%25').replaceAll('~', '%7E');
}
function indexFields(config,lists) {
  listBindings = new Map();
  entryNames = new Map();
  for (const [source, list] of Object.entries(lists || {})) {
    const names = new Map();
    for (const [name, id] of Object.entries(list.EntryIds || {})) names.set(id, name);
    entryNames.set(source, names);
  }
  const fields = new Map(), definitions=new Map();
  for (const [type,cfg] of Object.entries(config||{}))
    for (const name of visibleExtras(cfg.editor)) {
      const rule=ruleFor(cfg.editor,name);
      const key=extraKey(name), signature=JSON.stringify([fieldLabel(cfg.editor,name),rule?.Kind||'Caption',rule?.Source||'',rule?.Unit||'',rule?.Options||[]]);
      if(!definitions.has(key)) definitions.set(key,new Set());
      definitions.get(key).add(signature);
    }
  for (const [type, cfg] of Object.entries(config || {})) {
    const bindings=new Map(starterSources.map(id=>[id,[]]));
    listBindings.set(choiceKey(type),bindings);
    function bind(id,name,custom=false,multi=false) {
      if (!bindings.has(id)) bindings.set(id,[]);
      bindings.get(id).push({name,custom,multi});
    }
    const overrides=cfg.editor?.BuiltIns||{};
    for (const id of starterSources) if (!overrides[id] && !cfg.editor?.RemovedFields?.includes(id)) bind(id,id);
    for (const [key,r] of Object.entries(overrides)) if (['CustomList','MultiCustomList'].includes(r.Kind)) bind(r.Source,key,false,r.Kind==='MultiCustomList');
    for (const r of cfg.editor?.Rules||[]) if (['CustomList','MultiCustomList'].includes(r.Kind)) bind(r.Source,r.Name,true,r.Kind==='MultiCustomList');
    for (const name of visibleExtras(cfg.editor)) {
      const baseKey = extraKey(name);
      const key = definitions.get(baseKey).size>1 ? baseKey+'~'+encodeURIComponent(choiceKey(type)) : baseKey;
      const kind = ruleFor(cfg.editor,name)?.Kind || 'Caption';
      if (!fields.has(key)) fields.set(key,{key,label:fieldLabel(cfg.editor,name)+(definitions.get(baseKey).size>1 ? " ("+type+")" : ""),storageKey:name,kind,source:ruleFor(cfg.editor,name)?.Source||"",types:[]});
      const field = fields.get(key);

      field.types.push(choiceKey(type));
    }
  }
  const signature = JSON.stringify([[...fields.values()],Object.entries(lists||{}).map(([k,l])=>[k,l.EntryIds||{}]),[...listBindings].map(([t,m])=>[t,[...m]]),Object.entries(config||{}).map(([t,c])=>[t,c.editor?.BuiltIns||{}])]);
  const changed = signature !== schemaSignature;
  catalogueFields = fields;
  schemaSignature = signature;
  return changed;
}
function rawExtra(w,key) {
  const f = catalogueFields.get(key);
  if (!f?.types.includes(choiceKey(w.Type))) return '';
  const prop = Object.keys(w.Custom || {}).find(k => same(k,f.storageKey ?? f.label));
  const value = prop ? String(w.Custom[prop] ?? '').trim() : '';
  return value;
}
function extraValue(w,key) {
  const value = rawExtra(w,key);
  const f = catalogueFields.get(key);
  if (!value) return '';
  if (f.kind === 'Image') return 'Image';
  if (f.kind === 'Duration') return formatDuration(value);
  if (f.kind === 'Progress') return value+'%';
  if (['MultiList','MultiCustomList'].includes(f.kind)) return multiDisplay({Kind:f.kind,Source:f.source},value).join(', ');
  if (f.kind === 'Date') return displayDate(value);
  if (f.kind === 'Checkbox') return same(value,'true') ? 'Yes' : 'No';
  return value;
}
function extraSort(w,key) {
  const kind = catalogueFields.get(key)?.kind;
  const value = kind === 'Duration' ? rawExtra(w,key) : extraValue(w,key);
  if (!value) return '';
  if (kind === 'Date') return parseEuropeanDate(value) || '';
  if (kind === 'Duration') return durationSeconds(value);
  if (kind === 'Progress') return Number(value.replace('%',''));
  if (kind === 'Number') return Number(value);
  return value;
}
function extraCompare(key,a,b,desc) {
  if (a === '' || b === '') return a === b ? 0 : a === '' ? 1 : -1;
  return (desc ? -1 : 1) * (['Number','Duration','Progress'].includes(catalogueFields.get(key)?.kind) ? a-b : cmp(a,b));
}
function extraFacet(w,key){
  const f=catalogueFields.get(key);
  if(!f?.types.includes(choiceKey(w.Type)))return [];
  if(!['MultiList','MultiCustomList'].includes(f.kind))return [extraValue(w,key)];
  const raw=Object.entries(w.Custom||{}).find(([k])=>same(k,f.storageKey))?.[1]||'';
  return multiDisplay({Kind:f.kind,Source:f.source},raw);
}
function extraChoices(key) {
  const choices = [];
  for (const [normalized,ids] of projection.facets.get(key)) {
    if (!normalized) continue;
    const w=projection.records.get(ids.values().next().value);
    const value=extraFacet(w,key).find(v=>choiceKey(v)===normalized);
    if(value!=null)choices.push(value);
  }
  const kind = catalogueFields.get(key).kind;
  if (kind === 'Duration') return choices.sort((a,b) => durationSeconds(a) - durationSeconds(b));
  if (kind === 'Progress') return choices.sort((a,b) => parseFloat(a) - parseFloat(b));
  return choices.sort(kind === 'Date' ? compareDate : kind === 'Number' ? (a,b)=>Number(a)-Number(b) : cmp);
}
function editionTargets(e) {
  if (!e) return [];
  const paths = {Other:e.Path, Video:e.Media.Video, Audio:e.Media.Audio, Image:e.Media.Image, Folder:e.Folder};
  return Object.entries(paths).filter(([k,v])=>v?.trim() && e.Media.Kinds.includes(k));
}
const libraryViews=new Map();
function updateState(next) {
  if (isOldSnapshot(next)) return;
  if (hasSnapshotGap(next)) throw new Error('Catalogue snapshot gap; refresh required.');
  if(state&&state.profile!==next.profile)libraryViews.set(state.profile,{nav:clone(nav),personal,query,selected,page,detailsOpen});
  if (next.profiles) {
    for (const name of libraryViews.keys()) if (!next.profiles.includes(name)) libraryViews.delete(name);
  }
  const switched = state && state.profile !== next.profile,
    incremental = !!next.delta && !switched && !!state;
  if (next.reuseChoices) {
    if (!incremental || next.baseSyncId == null || next.baseSyncId !== state.syncId)
      throw new Error('Refresh required before reusing filter options.');
    next = { ...next, choices: state.choices, typeConfig: state.typeConfig };
  }
  if (!next.originalTemplates && incremental) next.originalTemplates = state.originalTemplates;
  if (!next.templates && incremental) next.templates = state.templates;
  const changed = !next.reuseChoices && indexFields(next.typeConfig,next.preferences.CustomLists);
  const baseOptions = listOptions(next.sidebarOptions.filter(c=>!c.key.startsWith('@field:')),next.preferences.CustomLists);
  const keys = [...baseOptions.map(c=>c.key), ...catalogueFields.keys()];
  if (incremental) projection.apply(next.delta, keys, changed);
  else {
    if (!Array.isArray(next.works)) throw new Error('Catalogue synchronization requires a full snapshot.');
    projection.replace(next.works, keys);
  }
  works = projection.rows;
  byId = projection.records;
  navCounts = projection.counts;
  for (const key of state?.preferences.SidebarCategories||[]) {
    if (next.preferences.CustomLists?.[key] && !next.preferences.SidebarCategories.includes(key)) delete nav[key];
  }
  state = { ...next, works, sidebarOptions:[...baseOptions,...catalogueFields.values()] };
  const profiles = Object.values(next.typeConfig || {}).map(t=>t.editor).filter(Boolean);
  state.unavailable = new Set((next.optionalFields || []).filter(f=>profiles.length &&
    profiles.every(e=>!e.VisibleFields.includes(f.key))).map(f=>f.key));
  if (!next.reuseChoices) {
    state.choices = {...next.choices};
    for (const c of baseOptions) if (c.listId) state.choices[c.key]=state.preferences.CustomLists[c.key].Entries;
    for (const key of catalogueFields.keys()) state.choices[key] = extraChoices(key);
  }
  const p = state.preferences;
  if (!offered(sortFields[p.SortIndex])) p.SortIndex = 2;
  for (const prop of ['GroupBy','TableSortProperty']) {
    if (!offered(p[prop]) || (p[prop]?.startsWith('@field:') && !catalogueFields.has(p[prop]))) p[prop] = prop === 'GroupBy' ? 'None' : '';
  }
  if (p.CustomSort && !catalogueFields.has(p.CustomSort.slice(1))) p.CustomSort = '';
  state.sidebarOptions = state.sidebarOptions.map((c) =>
    c.key === 'Type' ? { ...c, label: typeLabel() } :
      p.CustomLists?.[c.key] ? {...c,label:p.CustomLists[c.key].Name} : c
  );
  if (switched) {
    detailsOpen = true;
    navCursors.clear();
    visibleCards.clear();
    const last=libraryViews.get(next.profile);
    nav=last?.nav||{};personal=last?.personal||'';query=last?.query||'';
    $('search').value=query;selected=last?.selected||null;page=last?.page||0;detailsOpen=last?.detailsOpen??true;
    edition = 0;
  }
  pruneNav();
  if (selected && !byId.has(selected)) {
    selected = null;
    edition = 0;
  }
  applyAppearance(state.preferences);
  setWidth('--scm-card-width', state.preferences.CardWidth, 110, 320, 156);
  setWidth('--sidebar-width', state.preferences.SidebarWidth, 160, 340, 222);
  setWidth('--details-width', state.preferences.DetailsWidth, 240, 520, 318);
}
function setWidth(key, value, min, max, fallback) {
  const n = Number(value);
  document.documentElement.style.setProperty(
    key,
    `${Number.isFinite(n) ? Math.min(max, Math.max(min, n)) : fallback}px`
  );
}
function pref(p) {
  return mutation('preferences', p);
}
function typeLabel() {
  return state?.preferences.ItemTypeLabel || 'Items';
}
function singularLabel() {
  return state?.preferences.ItemSingular || 'Item';
}
// Sentence case for ordinary nouns. Preserve acronyms such as DVDs and RPGs.
function noun(label) {
  return label.replace(/^\p{Lu}(?=\p{Ll})/u, (c) => c.toLowerCase());
}
function unit() {
  return noun(singularLabel());
}
function units() {
  return noun(typeLabel());
}
function counted(count, adjective = '') {
  return count + ' ' + adjective + (count === 1 ? unit() : units());
}
function newItemType() {
  // A selected record or the last group must not determine a new item's type.
  return state?.choices.Type.find((v) => same(v, nav.Type)) || '';
}
function newItemLabel(type = newItemType()) {
  // A Games library creates a game, even when the selected type is RPG.
  const generic = singularLabel() === 'Item' && typeLabel() === 'Items' &&
    (state?.preferences.CollectionTemplateName || 'General') === 'General';
  return 'New ' + (generic && type ? type : unit());
}
function openNewItem() {
  return openEditor(undefined, false, newItemType());
}
function newItemCard() {
  const b = btn('', openNewItem, 'gallery-add-card');
  b.append(pictogram('plus'), txt(newItemLabel()));
  return b;
}
function title(w) {
  return w.PrimaryTitle?.trim() ? w.PrimaryTitle : '(Untitled)';
}
function val(w, k) {
  if (typeof w[k]==='string' && w[k].startsWith('scm-artwork:')) return 'Image';
  if (k?.startsWith('@field:')) return extraValue(w,k);
  return k === 'Genre'
    ? genreList(w).join(', ')
    : k === 'Tag'
      ? w.Tags
      : k === 'Title'
        ? title(w)
        : k === 'TagsText'
          ? w.Tags.join(', ')
          : (w[k] ?? '');
}
function match(w, k, v) {
  return k === 'Genre'
    ? genreList(w).some((g) => same(g, v))
    : k === 'Tag'
      ? w.Tags.some((t) => same(t, v))
      : same(val(w, k), v);
}
function countFor(k, v) {
  return navCounts.get(k)?.get(choiceKey(v)) || 0;
}
function navActive(k,v){return Array.isArray(nav[k])?nav[k].some(x=>same(x,v)):same(nav[k],v);}
function toggleNav(k, v) {
  if(Array.isArray(nav[k])){nav[k]=navActive(k,v)?nav[k].filter(x=>!same(x,v)):[...nav[k],v];if(!nav[k].length)delete nav[k];}
  else if (same(nav[k], v)) delete nav[k];
  else nav[k] = v;
  page = 0;
  renderAll();
}
function togglePersonal(k) {
  personal = personal === k ? '' : k;
  page = 0;
  renderAll();
}
function reset() {
  lastResultsViewKey = null;
  navCursors.clear();
  lastNavState = null;
  nav = {};
  personal = '';
  query = '';
  $('search').value = '';
  page = 0;
  renderAll();
}
function rowsForView() {
  const terms = query.trim().toLocaleLowerCase().split(/\s+/).filter(Boolean),
    p = state.preferences;
  const field = !p.Gallery && p.TableSortProperty ? p.TableSortProperty : p.CustomSort?.slice(1) || sortFields[p.SortIndex] || 'Date',
    desc = !p.Gallery && p.TableSortProperty ? p.TableSortDescending : p.CustomSort ? p.CustomSort.startsWith('-') : [1,11].includes(p.SortIndex);
  return projection.query({ field, desc, filters: nav, personal, terms });
}
function groupKey() {
  if (catalogueFields.has(state.preferences.GroupBy)) return state.preferences.GroupBy;
  return { Year: 'Year', Artist: 'Creator', Developer: 'Developer', Publisher: 'Circle', Type: 'Type', Rating:'Rating', Status:'Status' }[
    state.preferences.GroupBy
  ];
}
function grouped(rows) {
  const key = groupKey();
  if (!key) return [['', rows]];
  const map = new Map();
  for (const w of rows) {
    const v = key==='Rating'?ratingText(w.Rating)||'Unrated':String(val(w,key) ?? '').trim(),
      k = choiceKey(v);
    if (!map.has(k)) map.set(k, [v || '(Not assigned)', [], k]);
    map.get(k)[1].push(w);
  }
  return [...map.values()];
}
function cover(w, showType = true) {
  const c = E('div', { class: 'cover' }, showType ? txt(w.Type || singularLabel(), 'type-mark') : null);
  if (w.Cover) {
    const img = E('img', {
      src: `media/${encodeURIComponent(w.Id)}/cover`,
      alt: '',
      loading: 'lazy',
      decoding: 'async',
      on: {
        load: () => c.classList.add('has-image'),
        error: (e) => {
          e.target.classList.add('broken');
          c.classList.remove('has-image');
        },
      },
    });
    c.append(img);
  }
  return c;
}
function previewThumb(w, i) {
  const b = btn('', () => previews(w, i), 'preview-thumb', {
    'aria-label': 'Open preview ' + (i + 1),
    title: 'Preview ' + (i + 1),
  });
  const img = E('img', {
    src: `media/${encodeURIComponent(w.Id)}/${i}/thumb`,
    alt: 'Preview ' + (i + 1),
    loading: 'lazy',
    decoding: 'async',
    on: { error: () => clear(b, txt('Image unavailable', 'image-fallback')) },
  });
  b.append(img);
  return b;
}
function previewStrip(w) {
  return E(
    'section',
    { class: 'detail-previews' },
    E(
      'div',
      { class: 'row preview-heading' },
      E('h3', { text: 'Preview images' }),
      btn(
        w.Previews.length ? 'View all' : 'Add',
        () => (w.Previews.length ? previews(w) : openEditor(w, false, '', 'previews')),
        'text-btn'
      )
    ),
    w.Previews.length
      ? E(
          'div',
          { class: 'preview-strip' },
          w.Previews.slice(0, 12).map((_, i) => previewThumb(w, i))
        )
      : E('p', { class: 'muted', text: 'No preview images assigned.' }),
    w.Previews.length > 12 ? txt(`${w.Previews.length - 12} more images`, 'muted') : null
  );
}
function chooseWork(w, focus = false) {
  const id = w?.Id ?? null;
  if (selected !== id) edition = 0;
  selected = id;
  detailsOpen = true;
  renderDetails();
  for (const n of document.querySelectorAll('[data-work]')) {
    const active = n.dataset.work === selected;
    if (n.matches('button')) n.setAttribute('aria-pressed', String(active));
    else {
      n.classList.toggle('selected', active);
      n.setAttribute('aria-selected', String(active));
    }
  }
  if (focus) $('detailBody').scrollTop = 0;
}
async function openPreferred(w, targetEdition = selected === w.Id ? edition : 0) {
  if (!w.Editions.length || !editionTargets(w.Editions[targetEdition]).length) {
    toast('Assign a file or folder to an edition first.', true);
    return;
  }
  const response = await rpc('open', { id: w.Id, edition: targetEdition, mode: 'preferred' });
  if (response?.reader) openReader(response.reader, title(w));
  return response;
}
function card(w, alternative) {
  const b = btn('', () => chooseWork(w, true), 'gallery-card', {
    'aria-pressed': w.Id === selected,
    'data-work': w.Id,
    'aria-label': title(w),
    title: title(w),
  });
  b.append(cover(w, (state.preferences.CardFields ?? defaultCardFields).includes('Type')), cardInfo(w, alternative));
  b.addEventListener('dblclick', () => safe(() => openPreferred(w)));
  return b;
}
function orderedCols() {
  const p = state.preferences;
  const cols = [...columns,...Array.from(catalogueFields.values(),f=>[f.label,f.key,140])];
  return cols.filter(c=>offered(c[1]))
    .sort(
      (a, b) => (p.ColumnOrder[a[1]] ?? cols.indexOf(a)) - (p.ColumnOrder[b[1]] ?? cols.indexOf(b))
    );
}
// Quick edits use exactly the same typed controls and save transaction as the full editor.
let quickEdit = null;
function quickField(w,key) {
  const cfg=editorFor(w.Type);
  if (key.startsWith('@field:')) {
    const f=catalogueFields.get(key);
    if (!f?.types.includes(choiceKey(w.Type))) return null;
    const storage=f.storageKey||f.label, rule=ruleFor(cfg,storage);
    if (rule?.Kind==='Image') return null;
    const prop=Object.keys(w.Custom||{}).find(k=>same(k,storage))||storage;
    return {label:fieldLabel(cfg,storage),rule,value:w.Custom[prop]||'',write:(d,v)=>{d.Custom[prop]=v;}};
  }
  if (key==='Title') return {label:'Title',value:title(w),write:(d,v)=>{d.PrimaryTitle=v;}};
  if (!cfg?.VisibleFields?.includes(key)) return null;
  let rule=cfg.BuiltIns?.[key];
  if (rule?.Kind==='Image' || (!rule && key==='Genre')) return null;
  if (!rule && starterSources.includes(key)) rule={Kind:'CustomList',Source:key};
  const label=fieldLabel(cfg,key,nameFor[key]||key,true);
  return {label,rule,value:key==='Genre'?w.Genres[0]||'':w[key]||'',write:(d,v)=>{
    if (key==='Date' && (!rule || rule.Kind==='Date')) {
      v=parseEuropeanDate(v);
      if (v===null) throw new Error('Enter a valid release date.');
    }
    if (key==='Genre') d.Genres=v?[v]:[];
    else d[key]=v;
  }};
}
function startQuickEdit(w,key,td,fieldSpec) {
  if (quickEdit?.dirty()) {toast("Save or cancel the pending edit first.",true);return;}
  if (quickEdit) quickEdit.cancel();
  chooseWork(w,true);
  const original=Array.from(td.childNodes), schema=JSON.stringify(editorFor(w.Type));
  let value=fieldSpec.value, saving=false;
  const cancel=()=>{
    if (td.isConnected) {clear(td,...original);td.classList.remove('editing');}
    document.getElementById('pendingQuickEdit')?.remove();
    quickEdit=null;
  };
  const save=async()=>{
    if (JSON.stringify(byId.get(w.Id))!==JSON.stringify(w) || JSON.stringify(editorFor(w.Type))!==schema)
      throw new Error('The record or its field settings changed. Cancel and reopen this edit.');
    if (value===fieldSpec.value) {cancel();return;}
    const draft=clone(w);
    fieldSpec.write(draft,value);
    validateDraftNumbers(editorFor(w.Type),draft);
    saving=true;
    try {if (await mutation('saveWork',{work:draft})) {cancel();toast('Metadata saved');}} finally {saving=false;}
  };
  const control=typedControl(fieldSpec.rule || (key==='Date'?{Kind:'Date'}:null),fieldSpec.label,value,v=>{value=v;});
  const editor=E('div',{class:'inline-metadata',on:{
    click:e=>e.stopPropagation(),dblclick:e=>e.stopPropagation(),
    keydown:e=>{
      e.stopPropagation();
      if(e.key==='Escape'){e.preventDefault();cancel();}
      else if(e.key==='Enter'&&e.target.tagName!=='TEXTAREA'&&e.target.tagName!=='BUTTON'){e.preventDefault();safe(save);}
    }
  }},control,row(btn('Save',save,'primary'),btn('Cancel',cancel)));
  td.classList.add('editing');
  clear(td,editor);
  quickEdit={cancel,dirty:()=>!saving&&value!==fieldSpec.value,preserve:()=>{
    if (!document.getElementById("pendingQuickEdit")) document.body.append(E("div",{id:"pendingQuickEdit",class:"pending-quick-edit",role:"region","aria-label":"Pending metadata edit"},txt("Unsaved edit · "+title(w),"pending-edit-heading"),editor));
  }};
  editor.querySelector('input,textarea,select')?.focus();
}
function renderTable(rows, counts, continuation) {
  const cols = orderedCols();
  const table = E('table', { class: 'work-table', 'aria-label': 'Catalogue table' });
  const head = E('tr');
  for (const [label, key, def] of cols) {
    const th = E('th', { draggable: true, scope: 'col' });
    th.style.width = `${Math.max(80, Math.min(1500, state.preferences.ColumnWidths[key] || def))}px`;
    th.style.minWidth = th.style.width;
    const sort =
      state.preferences.TableSortProperty === key
        ? state.preferences.TableSortDescending
          ? ' ↓'
          : ' ↑'
        : '';
    th.append(
      btn(label + sort, () =>
        pref({
          TableSortProperty: key,
          TableSortDescending:
            state.preferences.TableSortProperty === key ? !state.preferences.TableSortDescending : false,
        })
      )
    );
    th.addEventListener('dragstart', (e) => {
      dragCol = key;
      e.dataTransfer.setData('text/plain', key);
    });
    th.addEventListener('dragend', () => { dragCol = null; });
    th.addEventListener('dragover', (e) => e.preventDefault());
    th.addEventListener('drop', (e) => {
      e.preventDefault();
      if (!dragCol || dragCol === key) return;
      const names = orderedCols().map((c) => c[1]),
        from = names.indexOf(dragCol),
        to = names.indexOf(key);
      if (from < 0 || to < 0) return;
      names.splice(from, 1);
      names.splice(to, 0, dragCol);
      safe(() => pref({ ColumnOrder: Object.fromEntries(names.map((x, i) => [x, i])) }));
      dragCol = null;
    });
    const handle = E('span', { class: 'col-resize', title: 'Resize column' });
    handle.addEventListener('pointerdown', (e) => {
      if (e.button !== 0 || !e.isPrimary) return;
      e.preventDefault();
      e.stopPropagation();
      const start = e.clientX,
        width = th.offsetWidth;
      const original = th.style.width;
      trackResize(
        handle, e,
        (ev) => {
          const v = Math.max(80, Math.min(1500, width + ev.clientX - start));
          th.style.width = th.style.minWidth = v + 'px';
        },
        () => pref({ ColumnWidths: { ...state.preferences.ColumnWidths, [key]: th.offsetWidth } }),
        () => { th.style.width = th.style.minWidth = original; }
      );
    });
    th.append(handle);
    head.append(th);
  }
  table.append(E('thead', {}, head));
  const body = E('tbody');
  for (const [g, items] of grouped(rows)) {
    if (g && choiceKey(g) !== continuation)
      body.append(
        E(
          'tr',
          { class: 'group-row' },
          E('td', { colspan: cols.length, text: g + '  ·  ' + (counts?.get(choiceKey(g)) ?? items.length) })
        )
      );
    for (const w of items) {
      const tr = E('tr', {
        class: 'work-row' + (selected === w.Id ? ' selected' : ''),
        'data-work': w.Id,
        tabindex: '0',
        'aria-selected': selected === w.Id,
        on: {
          click: () => chooseWork(w, true),
          dblclick: () => safe(() => openPreferred(w)),
          keydown: (e) => {
            if (e.key === ' ') {
              e.preventDefault();
              chooseWork(w, true);
            }
          },
        },
      });
      for (const [, k] of cols) {
        const v = k === 'Rating' ? ratingText(w.Rating) : k === 'Date' && !editorFor(w.Type)?.BuiltIns?.Date ? displayDate(w.Date) : val(w, k);
        const td=E('td', { text: v, title: String(v) });
        if (k === 'Title') {
          const alternative = matchingTitle(w, query);
          if (alternative) {
            td.append(txt(alternative, 'matching-title'));
            td.title += '\n' + alternative;
          }
        }
        const spec=quickField(w,k);
        if (spec) {
          td.classList.add('quick-editable');
          const button=iconButton('edit','Edit '+spec.label,e=>startQuickEdit(w,k,td,spec),{class:'quick-edit square-btn pictogram'});
          button.addEventListener('click',e=>e.stopPropagation());
          button.addEventListener('dblclick',e=>e.stopPropagation());
          button.addEventListener('keydown',e=>e.stopPropagation());
          td.append(button);
        }
        tr.append(td);
      }
      body.append(tr);
    }
  }
  table.append(body);
  return table;
}
function renderResults(anchor = null) {
  if (quickEdit?.dirty()) quickEdit.preserve();
  else if (quickEdit) quickEdit.cancel();
  masonryObserver?.disconnect();
  catalogueObserver?.disconnect();
  catalogueObserver = null;
  viewRows = rowsForView();
  const p = state.preferences;
  const n = $('results');
  const groups = grouped(viewRows),
    ordered = groups.length === 1 ? groups[0][1] : groups.flatMap((g) => g[1]);
  const pageSize = p.Gallery ? PAGE : TABLE_PAGE;
  const max = Math.max(1, Math.ceil(ordered.length / pageSize));
  page = Math.min(max - 1, Math.max(0, page));
  const virtual = p.ContinuousScroll && ordered.length > pageSize * 3;
  n.classList.toggle('virtual-catalogue', virtual);
  const start = p.ContinuousScroll ? 0 : page * pageSize;
  const end = p.ContinuousScroll ? ordered.length : (page + 1) * pageSize;
  if (
    !selected ||
    !(p.ContinuousScroll ? ordered : ordered.slice(start, end)).some((w) => w.Id === selected)
  ) {
    selected = ordered[start]?.Id ?? null;
    edition = 0;
    if (!selected) detailsOpen = false;
  }
  const list = virtual ? ordered : ordered.slice(start, end);
  resultOrder = list;
  clear(n);
  if (!p.Gallery || !list.length) visibleCards.clear();
  if (!list.length) {
    n.append(
      E(
        'div',
        { class: p.Gallery ? 'empty gallery-empty' : 'empty' },
        E('h2', { text: works.length ? 'No matching ' + units() : 'Your library is empty' }),
        E('p', {
          text: works.length
            ? 'Change the search or clear the current filters.'
            : `Add your first ${unit()} manually, or import an existing catalogue in Settings.`,
        }),
        works.length ? btn('Clear filters', reset, 'primary') :
          p.Gallery ? null : btn(newItemLabel(), openNewItem, 'primary')
      )
    );
    if (p.Gallery) {
      const grid = E('div', { class: 'gallery' }, newItemCard());
      n.append(grid);
    }
  } else if (virtual) windowCatalogue(n, groups, ordered, pageSize, p.Gallery, anchor);
  else if (p.Gallery) renderGallery(n, groups, list, false, undefined, undefined, end >= ordered.length);
  else n.append(renderTable(list));
  $('pager').hidden = !!p.ContinuousScroll || max < 2;
  $('pageLabel').textContent = `${page + 1} / ${max}`;
  $('previous').disabled = page === 0;
  $('next').disabled = page >= max - 1;
  const owned = viewRows.reduce((n, w) => n + Number(same(w.Status, 'Owned')), 0);
  $('count').textContent = `${viewRows.length} of ${counted(works.length)} · ${owned} owned`;
  $('sectionTitle').textContent =
    [
      personal === 'Favorite'
        ? 'Favorites'
        : personal === 'Bookmark'
          ? 'Bookmarks'
          : personal === 'Missing'
            ? 'Missing ' + units()
            : '',
      ...Object.values(nav),
    ]
      .filter(Boolean)
      .join(' / ') || 'All ' + units();
  $('bulkEdit').disabled = !viewRows.length;
  $('clearFilters').disabled = !personal && !query && !Object.keys(nav).length;
  renderDetails();
}
let lastResultsViewKey = null;
function resultsViewKey() {
  const p = state.preferences;
  return JSON.stringify([
    state.profile,
    p.Gallery,
    !!p.ContinuousScroll,
    p.FitCoverHeight !== false,
    p.GalleryShape,
    p.GroupBy,
    p.SortIndex,
    p.CustomSort,
    p.TableSortProperty,
    p.TableSortDescending,
    p.ContinuousScroll ? 0 : page,
    query,
    personal,
    Object.entries(nav).sort(),
  ]);
}
function renderAll() {
  if (!state) return;
  const results = $('results'),
    details = $('detailBody'),
    key = resultsViewKey(),
    sameView = key === lastResultsViewKey;
  const offset = sameView ? results.scrollTop : 0,
    detailOffset = details.scrollTop,
    old = selected;
  const anchor = sameView && state.preferences.ContinuousScroll ? catalogueAnchor(results) : null;
  renderNav();
  renderToolbar();
  renderResults(anchor);
  if (!anchor || !restoreCatalogueAnchor(results, anchor)) results.scrollTop = offset;
  lastResultsViewKey = resultsViewKey();
  if (old === selected) details.scrollTop = detailOffset;
}
// Keep the target when a rating or bookmark redraws this edition.
let lastTarget = null;
function renderDetails() {
  const w = byId.get(selected),
    body = $('detailBody'),
    foot = $('detailActions');
  $('shell').classList.toggle('no-details', !detailsOpen);
  clear(body);
  clear(foot);
  if (!w) {
    body.append(
      E(
        'div',
        { class: 'empty' },
        E('h3', { text: `No ${unit()} selected` }),
        E('p', { text: 'Choose a catalogue entry to see its details.' })
      )
    );
    return;
  }
  if (w.Cover) body.append(cover(w));
  body.append(E('h2', { class: 'detail-title', text: title(w), dir: 'auto' }));
  const alternatives = alternativeTitleDetails(w);
  if (alternatives) body.append(alternatives);
  body.append(
    E(
      'div',
      { class: 'detail-row' },
      typeIcon(w.Type),
      txt(w.Type, 'detail-badge'),
      txt(w.Status, 'detail-badge' + (same(w.Status, 'Owned') ? ' owned' : ''))
    ),
    ratingControl(w.Rating, (score) =>
      mutation('bulk', { ids: [w.Id], field: 'Rating', value: String(score) })
    ),
    E(
      'div',
      { class: 'detail-row detail-tools' },
      btn(
        w.Favorite ? '★ Favorite' : '☆ Favorite',
        () => mutation('flag', { id: w.Id, field: 'Favorite' }),
        '',
        { 'aria-pressed': w.Favorite }
      ),
      btn(
        w.Bookmark ? 'Bookmarked' : 'Bookmark',
        () => mutation('flag', { id: w.Id, field: 'Bookmark' }),
        '',
        { 'aria-pressed': w.Bookmark }
      ),
      btn('History', () => history(w.Id)),
      btn('Create copy', () => openEditor(w, true))
    )
  );
  const dl = E('dl');
  const add = (label, value, node) => {
    if (value !== '' && value != null) dl.append(E('dt', { text: label }), E('dd', {}, node || txt(value)));
  };
  function addTyped(label,value,rule) {
    if (!value) return;
    add(label,rule?.Kind==='Date'?displayDate(value):rule?.Kind==='Checkbox'?(same(value,'true')?'Yes':'No'):value,
      typedDetails(rule,value,label));
  }
  const profile = editorFor(w.Type);
  for (const [defaultLabel, key] of [
    ['Release date', 'Date'],
    ['Artist', 'Creator'],
    ['Developer', 'Developer'],
    ['Publisher', 'Circle'],
    ['Genre', 'Genre'],
    ['Engine', 'Engine'],
    ['Collection', 'Collection'],
    ['Franchise', 'Franchise'],
    ['RJ', 'RJ'],
    ['RE', 'RE'],
  ]) {
    if (profile && !profile.VisibleFields.includes(key)) continue;
    const label=fieldLabel(profile,key,defaultLabel,true);
    if (profile?.BuiltIns?.[key]) {
      addTyped(label,key==='Genre'?w.Genres[0]:w[key],profile.BuiltIns[key]);
      continue;
    }
    add(
      label,
      key === 'Date' ? displayDate(w.Date) : val(w, key),
      ['Creator', 'Developer', 'Circle'].includes(key) && w[key]
        ? btn(w[key], () => partyPage(key, w[key]), 'text-btn')
        : null
    );
  }
  add('Tags', w.Tags.join(', '));
  for (const [k, v] of Object.entries(w.Custom)) {
    if (profile?.HiddenFields?.some(x=>same(x,k)) || profile?.RemovedFields?.some(x=>same(x,'@'+k))) continue;
    addTyped(fieldLabel(profile,k),v,ruleFor(profile,k));
  }
  if (profile?.VisibleFields.includes('Notes') && profile.BuiltIns?.Notes) addTyped(fieldLabel(profile,'Notes','Notes',true),w.Notes,profile.BuiltIns.Notes);
  if (!w.Cover) body.append(btn('Choose cover…', () => openEditor(w, false, '', 'cover'), 'text-btn add-cover-link'));
  body.append(previewStrip(w), dl);
  if (w.Notes && !profile?.BuiltIns?.Notes && (!profile || profile.VisibleFields.includes("Notes"))) body.append(E('p', { class: 'detail-notes', text: w.Notes }));
  renderEditionActions(foot, w);
}

function renderEditionActions(foot, w) {
  const edit = btn('Edit ' + unit(), () => openEditor(w));
  const assign = () => openEditor(w, false, '', 'files');
  if (!w.Editions.length) {
    lastTarget = null;
    edition = 0;
    foot.append(btn('Assign files & editions', assign, '', { title: 'Assign a file or folder to this ' + unit() }),
      edit);
    edit.classList.add('primary');
    return;
  }
  if (!w.Editions[edition]) edition = 0;
  const current = w.Editions[edition];
  const options = w.Editions.map((e, i) => ({
    value: String(i),
    label: [e.Name, e.Language, e.Version].filter(Boolean).join(' · '),
  }));
  foot.append(field('Edition', select(options, edition, value => {
    edition = Number(value);
    renderDetails();
  }, { 'aria-label': 'Selected edition' })));
  const targets = editionTargets(current);
  if (!targets.length) {
    lastTarget = null;
    foot.append(btn('Assign a file or folder', assign, 'text-btn'), edit);
    return;
  }
  const key = JSON.stringify([state.profile, w.Id, edition, current.Name]);
  const previous = lastTarget?.key === key && targets.find(([k, v]) =>
    k === lastTarget.kind && v === lastTarget.path);
  const path = E('div', { class: 'path', dir: 'auto' });
  let kind;
  function pick(value) {
    kind = value;
    path.textContent = targets.find(([k]) => k === kind)[1];
    path.title = path.textContent;
    lastTarget = { key, kind, path: path.textContent };
  }
  pick((previous || targets[0])[0]);
  if (targets.length > 1)
    foot.append(select(targets.map(([k]) => k), kind, pick, { 'aria-label': 'Edition file' }));
  const open = async (mode) => {
    const response = await rpc('open', { id: w.Id, edition, mode: kind === 'Folder' ? 'folder' : mode, kind });
    if (response?.reader) openReader(response.reader, title(w));
  };
  foot.append(path,
    E('div', { class: 'open-actions' },
      btn('Open', () => open('open'), 'primary'),
      iconButton('folder', 'Open folder', () => open('folder'))),
    edit);
}

function typedDetails(rule,value,label) {
  if (rule?.Kind==='Image' || value?.startsWith('scm-artwork:')) return fieldImage(value,label);
  if (rule?.Kind==='Text') return txt(value,'detail-notes');
  if (rule?.Kind==='Link' && /^https?:[/][/]/i.test(value)) return btn(value,()=>rpc('openLink',{link:value}),'text-btn');
  if (rule?.Kind==='CustomList') return btn(value,()=>partyPage(rule.Source,value),'text-btn');
  if(rule?.Kind==='MultiCustomList')return E('div',{class:'multi-links'},multiDisplay(rule,value).map(n=>btn(n,()=>partyPage(rule.Source,n),'text-btn')));
  if(rule?.Kind==='MultiList')return txt(multiValues(value).join(', '));
  if(rule?.Kind==='Duration')return txt(formatDuration(value));
  if(rule?.Kind==='Progress')return txt(value+'%');
  if(rule?.Kind==='Number'&&rule.Unit)return txt(value+' '+rule.Unit);
  return null;
}
