'use strict';
const $ = (id) => document.getElementById(id);
const E = (tag, attrs = {}, ...children) => {
  const n = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs)) {
    if (v == null) continue;
    if (k === 'class') n.className = v;
    else if (k === 'text') n.textContent = v;
    else if (k === 'on') Object.entries(v).forEach(([ev, fn]) => n.addEventListener(ev, fn));
    else if (k === 'checked' || k === 'disabled' || k === 'hidden') n[k] = !!v;
    else if (k === 'value') n.value = v;
    else n.setAttribute(k, String(v));
  }
  for (const c of children.flat(Infinity))
    if (c != null) n.append(c instanceof Node ? c : document.createTextNode(String(c)));
  return n;
};
const clear = (n, ...children) => n.replaceChildren(...children.flat(Infinity).filter((x) => x != null));
const btn = (label, fn, cls = '', attrs = {}) =>
  E('button', { type: 'button', class: cls, text: label, on: { click: () => safe(fn) }, ...attrs });
const shortcutDefaults={Search:'Ctrl+K',New:'Ctrl+N',Edit:'Ctrl+E',Undo:'Ctrl+Z',Redo:'Ctrl+Y',Settings:'Ctrl+,'};
const glyphs = {
  calendar: 'M4 2v3m8-3v3M2 6h12M3 3h10a1 1 0 0 1 1 1v9a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1',
  up: 'M8 13V3m-4 4 4-4 4 4',
  down: 'M8 3v10m-4-4 4 4 4-4',
  left: 'M10.5 3.5 6 8l4.5 4.5',
  right: 'M5.5 3.5 10 8l-4.5 4.5',
  plus: 'M8 3v10M3 8h10',
  remove: 'M4 4l8 8M12 4l-8 8',
  profile: 'M11 5a3 3 0 1 1-6 0 3 3 0 1 1 6 0M2 14c0-5.8 12-5.8 12 0',
  edit: 'M3 12l1-4 7-7 3 3-7 7-4 1z',
  folder: 'M1.5 4a1 1 0 0 1 1-1H6l1.5 1.8h6a1 1 0 0 1 1 1V12a1 1 0 0 1-1 1h-11a1 1 0 0 1-1-1zM2 7h12',
  settings: 'M8 2v2m0 8v2M2 8h2m8 0h2M4 4l1 1m6 6 1 1m0-8-1 1m-6 6-1 1M8 5a3 3 0 1 0 0 6 3 3 0 0 0 0-6',
};
function pictogram(name) {
  const ns = 'http://www.w3.org/2000/svg',
    svg = document.createElementNS(ns, 'svg'),
    path = document.createElementNS(ns, 'path');
  svg.setAttribute('viewBox', '0 0 16 16');
  svg.setAttribute('class', 'button-icon');
  svg.setAttribute('aria-hidden', 'true');
  path.setAttribute('d', glyphs[name]);
  svg.append(path);
  return svg;
}
function iconButton(name, label, fn, attrs = {}) {
  const b = btn('', fn, 'square-btn pictogram', { 'aria-label': label, title: label, ...attrs });
  b.append(pictogram(name));
  return b;
}
const txt = (s, cls = '') => E('span', { class: cls, text: s });
const field = (label, control) => E('label', { class: 'field' }, txt(label, 'field-label'), control);
const input = (value = '', fn = () => {}, attrs = {}) =>
  E('input', { type: 'text', value, on: { input: (e) => fn(e.target.value) }, ...attrs });
const area = (value = '', fn = () => {}, attrs = {}) =>
  E('textarea', { on: { input: (e) => fn(e.target.value) }, ...attrs }, value);
const select = (options, value, fn, attrs = {}) => {
  const el = E(
    'select',
    { on: { change: (e) => safe(() => fn(e.target.value)) }, ...attrs },
    options.map((o) =>
      typeof o === 'object'
        ? E('option', { value: o.value, text: o.label })
        : E('option', { value: o, text: o })
    )
  );
  el.value = String(value ?? '');
  return el;
};
const check = (label, value, fn) =>
  E(
    'label',
    { class: 'check' },
    E('input', { type: 'checkbox', checked: value, on: { change: (e) => safe(() => fn(e.target.checked)) } }),
    txt(label)
  );
const row = (...c) => E('div', { class: 'row' }, c);
const section = (title, ...c) =>
  E('section', { class: 'section' }, E('h3', { class: 'section-title', text: title }), c);
const clone = (x) => JSON.parse(JSON.stringify(x));
const choiceKey = (v) =>
  String(v ?? '')
    .trim()
    .toLowerCase();
const same = (a, b) => choiceKey(a) === choiceKey(b);
const collator = new Intl.Collator(undefined, { sensitivity: 'base', numeric: true });
const cmp = (a, b) => collator.compare(String(a ?? ''), String(b ?? ''));
const unique = (items) => {
  const seen = new Set();
  return items.filter((x) => {
    const k = choiceKey(x);
    if (seen.has(k)) return false;
    seen.add(k);
    return true;
  });
};
const tokens = (s) =>
  unique(
    String(s)
      .split(',')
      .map((x) => x.trim())
      .filter(Boolean)
  );
function isoDate(raw) {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(String(raw ?? ''));
  if (!m) return null;
  const y = Number(m[1]),
    mo = Number(m[2]),
    d = Number(m[3]);
  if (y < 1 || mo < 1 || mo > 12 || d < 1) return null;
  const days = [
    31,
    y % 4 === 0 && (y % 100 !== 0 || y % 400 === 0) ? 29 : 28,
    31,
    30,
    31,
    30,
    31,
    31,
    30,
    31,
    30,
    31,
  ];
  return d <= days[mo - 1] ? m[0] : null;
}
function parseEuropeanDate(raw) {
  const v = String(raw ?? '').trim();
  if (!v) return '';
  if (/^\d{4}$/.test(v) && Number(v) > 0) return v;
  if (/^\d{4}-\d{2}$/.test(v) && isoDate(v + '-01')) return v;
  const partial = /^(\d{2})\/(\d{4})$/.exec(v);
  if (partial && isoDate(`${partial[2]}-${partial[1]}-01`)) return `${partial[2]}-${partial[1]}`;
  const m = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(v);
  return m ? isoDate(`${m[3]}-${m[2]}-${m[1]}`) : isoDate(v);
}
function displayDate(raw) {
  const iso = parseEuropeanDate(raw);
  if (iso?.length === 10) return `${iso.slice(8, 10)}/${iso.slice(5, 7)}/${iso.slice(0, 4)}`;
  if (iso?.length === 7) return `${iso.slice(5, 7)}/${iso.slice(0, 4)}`;
  return String(raw ?? '');
}
function compareDate(a, b, desc = false) {
  const x = parseEuropeanDate(a),
    y = parseEuropeanDate(b);
  if (!x || !y) return x ? -1 : y ? 1 : 0;
  return (desc ? -1 : 1) * (x < y ? -1 : x > y ? 1 : 0);
}
function availableFilter(key) {
  return catalogueFields.has(key) || state.preferences.CustomLists?.[key] ||
    state.preferences.SidebarCategories?.includes(key) || ['Rating','Status'].includes(key);
}
function pruneNav() {
  for (const [k, v] of Object.entries(nav)) {
    const canonical = Array.isArray(v)?v.map(a=>state.choices[k]?.find(x=>same(x,a))).filter(x=>x!==undefined):state.choices[k]?.find((x) => same(x, v));
    if (!availableFilter(k) || canonical === undefined || Array.isArray(canonical)&&!canonical.length) delete nav[k];
    else nav[k] = canonical;
  }
}

const nameFor = {
  Type: 'Type',
  Creator: 'Artist',
  Developer: 'Developer',
  Circle: 'Publisher',
  Year: 'Year',
  Genre: 'Genre',
  Engine: 'Engine',
  Collection: 'Collection',
  Franchise: 'Franchise',
  Status: 'Status',
  Tag: 'Tag',
  Date: 'Release date',
  RJ: 'RJ identifiers',
  RE: 'RE identifiers',
  Notes: 'Notes',
};
const sortFields = [
  'Date',
  'Date',
  'Title',
  'Creator',
  'Type',
  'Engine',
  'Genre',
  'Status',
  'Developer',
  'Circle',
  'Rating',
  'Rating',
];
const sortNames = [
  'Release date ↑',
  'Release date ↓',
  'Title A–Z',
  'Artist A–Z',
  'Type A–Z',
  'Engine A–Z',
  'Genre A–Z',
  'Status A–Z',
  'Developer A–Z',
  'Publisher A–Z',
  'Rating ↑',
  'Rating ↓',
];
const columns = [
  ['Title', 'Title', 220],
  ['Released', 'Date', 110],
  ['Type', 'Type', 110],
  ['Artist', 'Creator', 135],
  ['Engine', 'Engine', 120],
  ['Status', 'Status', 100],
  ['Genre', 'Genre', 105],
  ['Publisher', 'Circle', 135],
  ['Developer', 'Developer', 135],
  ['Collection', 'Collection', 130],
  ['RJ', 'RJ', 110],
  ['RE', 'RE', 110],
  ['Rating', 'Rating', 85],
  ['Tags', 'TagsText', 170],
];
const PAGE = 48,
  TABLE_PAGE = 200;
let state = null,
  works = [],
  byId = new Map(),
  navCounts = new Map(),
  selected = null,
  edition = 0,
  page = 0,
  viewRows = [],
  nav = {},
  personal = '',
  query = '',
  detailsOpen = window.innerWidth > 840,
  modalDirty = false,
  modalCloseHook = null,
  closingModal = false,
  searchTimer,
  dragCol = null;
function builtInSort(w,k) {
  if (k === 'Title') return { kind: 'Caption', value: title(w).trim() };
  const kind=editorFor(w.Type)?.BuiltIns?.[k]?.Kind || (k==='Date'?'Date':'Caption');
  const raw=String(val(w,k)??'').trim();
  if (!raw) return {kind,value:null};
  if (kind==='Number'||kind==='Progress'||kind==='Duration') {
    const number=kind==="Duration"?durationSeconds(raw):Number(raw);
    return {kind:"Number",value:Number.isFinite(number)?number:null};
  }
  if (kind==='Date') return {kind,value:parseEuropeanDate(raw)||null};
  if (kind==='Checkbox') return {kind,value:same(raw,'true')?1:0};
  return {kind:'Caption',value:raw};
}
function compareBuiltIn(a,b,desc) {
  if (a.value===null || b.value===null) return a.value===b.value?0:a.value===null?1:-1;
  const order=['Number','Date','Checkbox','Caption'];
  const v=a.kind!==b.kind ? order.indexOf(a.kind)-order.indexOf(b.kind) :
    a.kind==='Number'||a.kind==='Checkbox' ? a.value-b.value :
    a.kind==='Date' ? (a.value<b.value?-1:a.value>b.value?1:0) : cmp(a.value,b.value);
  return (desc?-1:1)*v;
}
const projection = new CatalogueProjection({
  text: (w) => searchEntry(w),
  facet: (w, k) => catalogueFields.has(k)?extraFacet(w,k):starterSources.includes(k) || /^[a-f0-9]{32}$/i.test(k) ? listFacet(w,k) : (k === 'Genre' ? genreList(w) : k === 'Tag' ? w.Tags : k==='Rating'?[ratingText(w.Rating)||'Unrated']:[val(w, k)]),
  sortKey: (w, k) =>
    catalogueFields.has(k) ? extraSort(w,k) : k === 'Rating' ? Number(w.Rating) || 0 : builtInSort(w,k),
  compare: (k, a, b, desc) => {
    if (catalogueFields.has(k)) return extraCompare(k,a,b,desc);
    if (k==='Rating') return (desc?-1:1)*(a-b);
    return compareBuiltIn(a,b,desc);
  },
  normalize: choiceKey,
});
let readerKeyHandler = null;
// A cancelled drag must not keep resizing the next time the pointer moves.
function trackResize(element, start, move, commit, rollback) {
  const events = new AbortController();
  const options = { signal: events.signal };
  element.setPointerCapture(start.pointerId);
  element.addEventListener('pointermove', (e) => {
    if (e.pointerId === start.pointerId) move(e);
  }, options);
  function finish(e) {
    if (e.pointerId !== start.pointerId) return;
    events.abort();
    if (e.type === 'pointerup') safe(commit);
    else rollback();
  }
  for (const type of ['pointerup', 'pointercancel', 'lostpointercapture'])
    element.addEventListener(type, finish, options);
}
function wire() {
  for (const event of ['dragover', 'drop'])
    document.addEventListener(event, (e) => {
      if (e.dataTransfer?.types.includes('Files')) e.preventDefault();
    });
  wirePopup($('modal'));
  wirePopup($('confirm'));
  $('results').addEventListener('keydown', navigateResults);
  window.addEventListener('resize', keepPopupsOnScreen);
  $('addWork').onclick = () => safe(openNewItem);
  $('batchAdd').onclick=()=>safe(batchAdd);
  $('searchLibraries').onclick=()=>safe(searchLibraries);
  $('settings').onclick = () => safe(() => openSettings());
  $('newProfile').onclick = () => safe(createProfile);
  $('profileSelect').onchange = (e) => safe(() => switchProfile(e.target.value));
  $('galleryMode').onclick = () =>
    safe(() => {
      page = 0;
      selected = null;
      return pref({ Gallery: true });
    });
  $('tableMode').onclick = () =>
    safe(() => {
      page = 0;
      selected = null;
      return pref({ Gallery: false });
    });
  $('filterToggle').onclick = () => safe(() => pref({ AdvancedFilters: !state.preferences.AdvancedFilters }));
  $('sort').onchange = (e) => safe(() => pref(e.target.value.includes('@field:') ? {CustomSort:e.target.value,TableSortProperty:''} : { SortIndex: Number(e.target.value), CustomSort:'', TableSortProperty: '' }));
  $('group').onchange = (e) => safe(() => pref({ GroupBy: e.target.value }));
  $('bulkEdit').onclick = () => safe(bulk);
  $('clearFilters').onclick = reset;
  $('detailToggle').onclick = () => {
    detailsOpen = false;
    renderDetails();
  };
  $('search').oninput = (e) => {
    query = e.target.value;
    page = 0;
    clearTimeout(searchTimer);
    searchTimer = setTimeout(renderAll, 100);
  };
  $('previous').onclick = () => {
    page--;
    selected = null;
    edition = 0;
    renderResults();
    lastResultsViewKey = resultsViewKey();
    $('results').scrollTop = 0;
  };
  $('next').onclick = () => {
    page++;
    selected = null;
    edition = 0;
    renderResults();
    lastResultsViewKey = resultsViewKey();
    $('results').scrollTop = 0;
  };
  $('modalClose').onclick = () => safe(requestClose);
  $('modal').oncancel = (e) => {
    e.preventDefault();
    if (readerKeyHandler && $('modal').classList.contains('reader-full')) {
      safe(() => readerKeyHandler({ key: 'Escape', preventDefault() {} }));
    } else safe(requestClose);
  };
  document.addEventListener('keydown', (e) => {
    if (readerKeyHandler) {
      readerKeyHandler(e);
      if (e.defaultPrevented) return;
    }
    if ($('modal').open || e.defaultPrevented || !e.ctrlKey || e.altKey || e.metaKey || e.repeat) return;
    const chord='Ctrl+'+(e.shiftKey?'Shift+':'')+e.key.toUpperCase();
    const action=Object.keys(shortcutDefaults).find(k=>(state?.preferences?.Shortcuts?.[k]??shortcutDefaults[k])===chord);
    if (!action) return;
    if (e.target.closest?.('input,textarea,select,[contenteditable]') && action!=='Search') return;
    const actions={Search:()=>$('search').focus(),New:openNewItem,Edit:()=>selected&&openEditor(byId.get(selected)),
      Undo:()=>replayHistory(false),Redo:()=>replayHistory(true),Settings:()=>openSettings()};
    e.preventDefault();
    safe(actions[action]);
  });
  for (const [id, key, css, sign, min, max] of [
    ['leftResize', 'SidebarWidth', '--sidebar-width', 1, 160, 340],
    ['rightResize', 'DetailsWidth', '--details-width', -1, 240, 520],
  ]) {
    const el = $(id);
    el.addEventListener('pointerdown', (e) => {
      if (e.button !== 0 || !e.isPrimary) return;
      const start = e.clientX,
        old = parseFloat(getComputedStyle(document.documentElement).getPropertyValue(css));
      let value = old;
      trackResize(
        el, e,
        (ev) => {
          value = Math.min(max, Math.max(min, old + (ev.clientX - start) * sign));
          setWidth(css, value, min, max, old);
        },
        () => pref({ [key]: value }),
        () => setWidth(css, old, min, max, old)
      );
    });
    el.addEventListener('keydown', (e) => {
      if (!['ArrowLeft', 'ArrowRight'].includes(e.key)) return;
      e.preventDefault();
      safe(() =>
        pref({
          [key]: Math.min(
            max,
            Math.max(min, state.preferences[key] + (e.key === 'ArrowRight' ? 10 : -10) * sign)
          ),
        })
      );
    });
  }
}
async function smoke() {
  const results = [];
  const check = (condition, label) => {
    if (!condition) throw new Error('FAIL: ' + label);
    results.push('PASS: ' + label);
  };
  try {
    check(
      startupInfo?.splashShown &&
        startupInfo?.mainParked &&
        startupInfo?.popupParked &&
        startupInfo?.popupWarmed &&
        startupInfo?.mainVisible,
      'startup windows parked until reusable popup ready'
    );
    const brand = document.querySelector('.brand-glyph'),
      brandPath = brand?.querySelector('path');
    check(
      !!brandPath &&
        brand.getBoundingClientRect().width > 0 &&
        brandPath.getBBox().width > 0 &&
        getComputedStyle(brand).visibility === 'visible' &&
        getComputedStyle(brandPath).fill !== 'none' &&
        getComputedStyle(brandPath).fill === getComputedStyle(brand).color,
      'native sidebar logo visible and tintable'
    );
    check(works.length === 125, 'populated fixture catalogue');
    const sample = works.find((w) => w.PrimaryTitle === 'Fixture 000');
    const coverImage = new Image();
    coverImage.src = `media/${sample.Id}/cover`;
    await coverImage.decode();
    check(coverImage.naturalWidth === 16, 'native WebP cover decoded');
    const previewImage = new Image();
    previewImage.src = `media/${sample.Id}/0`;
    await previewImage.decode();
    check(previewImage.naturalWidth === 16, 'native WebP preview decoded');
    for (const [role, name, slot] of [
      ['Creator', 'Artist A', 'Portrait'],
      ['Developer', 'Developer A', 'SmallLogo'],
      ['Developer', 'Developer A', 'FullLogo'],
      ['Circle', 'Publisher A', 'SmallLogo'],
      ['Circle', 'Publisher A', 'FullLogo'],
    ]) {
      const artImage = new Image();
      artImage.src = `party-media/${role}/${slot}?name=${encodeURIComponent(name)}`;
      await artImage.decode();
      check(artImage.naturalWidth === 16, 'native credit artwork decoded ' + role + ' ' + slot);
    }
    chooseWork(sample);
    check(document.querySelectorAll('.preview-thumb').length === 1, 'native preview strip rendered');
    const response = await rpc('open', { id: sample.Id, edition: 0, mode: 'open' });
    check(response?.reader?.names?.length === 2, 'native reader session contains two assigned images');
    openReader(response.reader, title(sample));
    await $('modalBody').querySelector('.reader-stage img').decode();
    check(
      $('modalBody').querySelector('.reader-stage img').naturalWidth === 16,
      'native image resource decoded'
    );
    $('modalBody').querySelector('.reader-toolbar button:nth-child(2)').click();
    await $('modalBody').querySelector('.reader-stage img').decode();
    check($('modalBody').querySelector('.reader-stage img').naturalWidth === 16, 'native WebP decoded');
    closeNow();
    await acceptSnapshot(await rpc('state'));
    check(document.querySelectorAll('.gallery-card').length === 48, 'bounded gallery page');
    $('next').click();
    check(document.querySelectorAll('.gallery-card').length === 48 && page === 1, 'page navigation');
    $('next').click();
    check(
      document.querySelectorAll('.gallery-card').length === 29 && $('next').disabled,
      'last page boundary'
    );
    query = 'Fixture 012';
    page = 0;
    renderAll();
    check(viewRows.length === 1 && viewRows[0].PrimaryTitle === 'Fixture 012', 'search');
    query = 'Japanese 作品 012';
    renderAll();
    check(viewRows.length === 1 && $('results').querySelector('.matching-title')?.textContent.includes('作品 012'),
      'tagged alternative title found and identified in gallery');
    query = 'FixtureImages';
    page = 0;
    renderAll();
    check(viewRows.length === 1 && viewRows[0].Id === sample.Id, 'assigned folder name searchable');
    query = 'SearchCollision012';
    page = 0;
    renderAll();
    check(viewRows.length === 0, 'internal parent folder excluded from search');
    reset();
    nav.Creator = 'Artist A';
    renderAll();
    check(viewRows.length === 63, 'artist sidebar filter');
    reset();
    await pref({ Gallery: false, GroupBy: 'Year' });
    check(document.querySelectorAll('tr.work-row').length === 125, 'table and grouping');
    await pref({ Gallery: true, GroupBy: 'None' });
    const w = clone(works[0]);
    w.Rating = 5;
    await mutation('saveWork', { work: w });
    check(byId.get(w.Id).Rating === 5, 'edit persisted through bridge');
    await mutation('undo');
    check(byId.get(w.Id).Rating === 0, 'undo');
    await mutation('redo');
    check(byId.get(w.Id).Rating === 5, 'redo');
    await openEditor(byId.get(w.Id));
    check($('modal').open && $('modalBody').querySelectorAll('input').length > 0, 'CSS editor opened');
    closeNow();
    openSettings('Types');
    check($('modalBody').querySelectorAll('input[type=checkbox]').length > 0, 'CSS type settings opened');
    closeNow();
    await mutation('delete', { id: w.Id });
    check(!byId.has(w.Id) && (await rpc('trash')).length === 1, 'recoverable deletion');
    await mutation('recover', { ids: [w.Id] });
    check(works.length === 125, 'restore');
    const rating = $('detailBody').querySelectorAll('.rating-star');
    check(rating.length === 6 && rating[0].textContent === '☆', 'unrated and five rating choices');
    await mutation('switchProfile', { name: 'Self-test secondary', create: true, template: 'Games' });
    check(works.length === 0, 'profile isolation');
    check(state.choices.Type.includes('RPG') && $('addWork').textContent === 'New game', 'game template');
    await pref({ ItemSingular: 'Unit', ItemTypeLabel: 'Units' });
    check($('sectionTitle').textContent === 'All units' && $('addWork').textContent === 'New unit',
      'custom terms applied');
    await mutation('manageProfile', { source: state.profile, op: 'rename', name: 'Renamed' });
    check(state.profile === 'Renamed' && unit() === 'unit', 'active library renamed');
    await mutation('manageProfile', { source: state.profile, op: 'delete' });
    check(works.length === 125 && state.profile === 'Default' && state.profiles.length === 1,
      'active deletion opens remaining library');
    check(
      document.documentElement.dataset.theme === (state.preferences.Dark ? 'dark' : 'light'),
      'theme preference applied'
    );
    const nativeResult = new Promise((resolve) => (nativePopupWaiter = resolve));
    await launchPopup('nativeTest');
    const firstNative = await nativeResult;
    if (!firstNative.ok) results.push('DETAIL: ' + firstNative.detail);
    check(firstNative.ok, 'independent native WebView popup lifecycle');
    results.push(`INFO: first native popup ready in ${firstNative.ms} ms`);
    const repeatedNativeResult = new Promise((resolve) => (nativePopupWaiter = resolve));
    await launchPopup('nativeTest', { large: true });
    const secondNative = await repeatedNativeResult;
    if (!secondNative.ok) results.push('DETAIL: ' + secondNative.detail);
    check(secondNative.ok, 'second native popup reuses the same host and closes');
    results.push(`INFO: repeated native popup ready in ${secondNative.ms} ms`);
    await rpc('testResult', { passed: true, report: results.join('\n') });
  } catch (e) {
    await rpc('testResult', { passed: false, report: results.concat(String(e.stack || e)).join('\n') });
  }
}
window.scmRequestNativeClose = () => safe(requestClose);
async function resumeNativePopup(snapshot) {
  staleDraft = false;
  closingModal = false;
  modalDirty = false;
  modalCloseHook = null;
  readerKeyHandler = null;
  query = '';
  selected = null;
  edition = 0;
  page = 0;
  listSelection = {};
  $('customStyle').href = 'custom.css?' + Date.now();
  await acceptSnapshot(snapshot);
  try {
    await startNativePopup(state.popup);
  } catch (e) {
    if (state.popup?.kind === 'nativeTest') {
      await rpc('popupClose', { testError: String(e.stack || e) });
      return;
    }
    const b = modal('Unable to open window', '', 'narrow');
    b.append(E('p', { text: e.message }));
    footer(btn('Close', closeNow));
  }
}
async function startNativePopup(p) {
  document.documentElement.classList.add('native-popup');
  if (p.kind === 'warm') return;
  nav = p.nav || {};
  pruneNav();
  personal = p.personal || '';
  query = p.query || '';
  selected = p.selected || null;
  edition = p.edition || 0;
  viewRows = (p.viewIds || []).map((id) => byId.get(id)).filter(Boolean);
  if (p.kind === 'editor') await openEditor(byId.get(p.id), p.copy, p.initialType, p.section);
  else if (p.kind === 'sidebar') openSidebarEditor();
  else if (p.kind === 'settings') openSettings(p.tab);
  else if (p.kind === 'party') partyPage(p.role, p.name);
  else if (p.kind === 'preview') previews(byId.get(p.id), p.start);
  else if (p.kind === 'reader') await openReader(p.session, p.workTitle);
  else if (p.kind === 'bulk') bulk();
  else if (p.kind === 'history') await history(p.workId);
  else if (p.kind === 'newProfile') createProfile();
  else if (p.kind === 'nativeTest') {
    openSettings(p.large ? 'General' : 'Genres');
    if (!$('modal').open || !document.querySelector('.settings-layout'))
      throw new Error('Native child content missing'); // The reused native HWND and Chromium viewport can update on different dispatcher turns.
    for (let attempt = 0; attempt < 24; attempt++) {
      await new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve)));
      const bounds = $('modal').getBoundingClientRect();
      const pane = document.querySelector('.settings-content');
      const fits = !p.large || innerWidth < 884 || innerHeight < 650 ||
        (pane.scrollHeight <= pane.clientHeight + 1 && pane.scrollWidth <= pane.clientWidth + 1);
      const result = await rpc('popupTestPassed', {
        contentFits: fits,
        viewportWidth: innerWidth,
        viewportHeight: innerHeight,
        modalWidth: Math.round(bounds.width),
        modalHeight: Math.round(bounds.height),
        modalLeft: Math.round(bounds.left),
        modalTop: Math.round(bounds.top),
        devicePixelRatio: window.devicePixelRatio,
      });
      if (result?.ok) break;
      if (attempt < 23) await new Promise((resolve) => setTimeout(resolve, 75));
    }
    closeNow();
  }
}
// SCM bootstrap
(async () => {
  try {
    wire();
    updateState(await rpc('state'));
    if (state.popup) {
      await rpc('ready');
      await startNativePopup(state.popup);
      return;
    }
    renderAll();
    const readiness = await rpc('ready');
    if (readiness?.startupPending) await startupComplete;
    if (state.selfTest) await smoke();
  } catch (e) {
    clear(
      $('results'),
      E('div', { class: 'empty' }, E('h2', { text: 'Unable to open library' }), E('p', { text: e.message }))
    );
    toast(e.message, true);
    if (state?.selfTest) await rpc('testResult', { passed: false, report: String(e.stack || e) });
    if (state?.popup) {
      if (state.popup.kind === 'nativeTest') await rpc('popupClose', { testError: String(e.stack || e) });
      else {
        const b = modal('Unable to open window', '', 'narrow');
        b.append(E('p', { text: e.message }));
        footer(btn('Close', closeNow));
      }
    }
  }
})();

// Use one delayed hint, including for controls inserted after startup.
(() => {
  let timer, anchor, hint, title;
  function dismiss() {
    clearTimeout(timer);
    hint?.remove();
    if (anchor && title && !anchor.hasAttribute('title')) anchor.setAttribute('title',title);
    anchor = hint = title = null;
  }
  document.addEventListener('pointerover',event=>{
    if (event.pointerType==='touch') return;
    if (anchor?.contains(event.target)) return;
    const target=event.target.closest('[data-help],[title]');
    if (target===anchor) return;
    dismiss();
    if (!target) return;
    anchor=target;
    title=target.getAttribute('title');
    const message=target.dataset.help || title;
    if (!message) return;
    if (title) target.removeAttribute('title');
    timer=setTimeout(()=>{
      if (!target.isConnected || !target.matches(':hover')) return dismiss();
      hint=E('div',{class:'hover-help',role:'tooltip',text:message});
      (target.closest('dialog[open]')||document.body).append(hint);
      const rect=target.getBoundingClientRect();
      const bounds=target.closest('dialog[open]')?.getBoundingClientRect() || {left:0,top:0,bottom:innerHeight,right:innerWidth};
      const pos=hint.getBoundingClientRect();
      hint.style.left=Math.max(bounds.left+6,Math.min(rect.left,bounds.right-pos.width-6))-pos.left+'px';
      hint.style.top=(rect.bottom+pos.height+12<bounds.bottom?rect.bottom+6:Math.max(bounds.top+6,rect.top-pos.height-6))-pos.top+'px';
    },2100);
  });
  document.addEventListener('pointerout',e=>{if (anchor && !anchor.contains(e.relatedTarget)) dismiss();});
  for (const event of ['pointerdown','keydown','scroll','blur','resize']) window.addEventListener(event,dismiss,true);
})();
