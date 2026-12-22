'use strict';
let messageId = 0,
  staleDraft = false,
  resyncing = null;
const waiting = new Map();
const bridge = window.chrome?.webview;
let startupResolve,
  startupInfo = null;
const startupComplete = new Promise((resolve) => (startupResolve = resolve));
function rpcStatus(action) {
  const labels = {
    searchLibraries: 'Searching libraries…',
    importPreview: 'Reading catalogue…',
    importCommit: `Importing ${units()}…`,
    export: 'Exporting catalogue…',
    backup: 'Creating backup…',
    fullBackup: 'Creating full backup…',
    extractBackup: 'Verifying and extracting backup…',
    restore: 'Restoring catalogue…',
    paths: 'Checking file paths…',
    duplicates: 'Checking duplicates…',
    history: 'Loading history…',
    historyDetail: 'Loading changes…',
    storageStats: 'Reviewing stored artwork and history…',
    compactDatabase: 'Compacting database…',
    trimHistory: 'Creating safety copy and trimming history…',
    switchProfile: 'Opening library…',
    saveWork: `Saving ${unit()}…`,
    applySettings: 'Applying settings…',
    bulk: 'Applying bulk edit…',
    undo: 'Undoing change…',
    redo: 'Redoing change…',
  };
  const node = E('div', { class: 'rpc-status', role: 'status', text: labels[action] || 'Working…' });
  const timer = setTimeout(() => {
    const dialog = $('modal');
    (dialog?.open ? dialog : document.body).append(node);
  }, 350);
  return () => {
    clearTimeout(timer);
    node.remove();
  };
}
function rpc(action, data = {}, files = null) {
  return new Promise((resolve, reject) => {
    if (!bridge) {
      reject(new Error('The desktop host is not available.'));
      return;
    }
    if (files && !bridge.postMessageWithAdditionalObjects) {
      reject(new Error('File drops require a newer WebView2 runtime. Use Browse.'));
      return;
    }
    const id = ++messageId;
    const done = rpcStatus(action);
    const timeout = setTimeout(() => {
      waiting.delete(id);
      done();
      reject(
        new Error(
          'The operation has not responded. It may still complete; verify the result before retrying.'
        )
      );
    }, 300000);
    waiting.set(id, { resolve, reject, timeout, done, action });
    const msg = { id, action, data, profile: state?.profile ?? '', syncId: state?.syncId ?? null };
    try {
      if (files) bridge.postMessageWithAdditionalObjects(msg, files);
      else bridge.postMessage(msg);
    } catch (err) {
      waiting.delete(id);
      clearTimeout(timeout);
      done();
      reject(err);
    }
  });
}
bridge?.addEventListener('message', (e) => {
  const m = e.data;
  if (m?.eventName === 'startupComplete') {
    startupInfo = m;
    startupResolve();
    return;
  }
  if (m?.eventName === 'popupOpen') {
    safe(() => resumeNativePopup(m.snapshot));
    return;
  }
  if (m?.eventName === 'popupClosed') {
    safe(() => refreshFromPopup(m));
    return;
  }
  if (m?.eventName === 'popupRefreshFailed') {
    safe(() => resyncCatalogue());
    return;
  }
  if (!m) return;
  if (!waiting.has(m.id)) {
    if (m.value?.syncId != null && !waiting.size && m.value.syncId !== (state?.syncId ?? null))
      safe(() => resyncCatalogue());
    return;
  }
  const w = waiting.get(m.id);
  waiting.delete(m.id);
  clearTimeout(w.timeout);
  w.done?.();
  if (m.resyncRequired) {
    if ($('modal')?.open) staleDraft = true;
    if (m.value) {
      try {
        applyResync(m.value);
      } catch (err) {
        w.reject(err);
        return;
      }
    } else if (w.action !== 'state') safe(() => resyncCatalogue());
  }
  m.ok ? w.resolve(m.value) : w.reject(new Error(m.error || 'Operation failed'));
});
function applyResync(snapshot) {
  if (isOldSnapshot(snapshot)) return;
  if ($('modal')?.open) staleDraft = true;
  updateState(snapshot);
  if (!state.popup) renderAll();
  else viewRows = rowsForView();
}
async function resyncCatalogue() {
  if (resyncing) return resyncing;
  resyncing = (async () => {
    try {
      const next = await rpc('state');
      applyResync(next);
      toast('Catalogue synchronized. Review any open form before retrying.');
      return next;
    } finally {
      resyncing = null;
    }
  })();
  return resyncing;
}
function isOldSnapshot(next) {
  return next?.syncId != null && state?.syncId != null && next.syncId < state.syncId;
}
function hasSnapshotGap(next) {
  return !!next?.delta && next.baseSyncId != null && next.baseSyncId !== state?.syncId;
}
async function acceptSnapshot(next) {
  if (isOldSnapshot(next)) return state;
  if (hasSnapshotGap(next)) return resyncCatalogue();
  updateState(next);
  return next;
}
let nativePopupWaiter = null;
function launchPopup(kind, data = {}) {
  return rpc('popup', {
    kind,
    ...data,
    selected,
    nav,
    personal,
    query,
    edition,
    viewIds: kind === 'bulk' ? viewRows.map((w) => w.Id) : undefined,
  });
}
async function refreshFromPopup(m) {
  $('customStyle').href = 'custom.css?' + Date.now();
  const old = state?.profile;
  await acceptSnapshot(m.snapshot);
  if (old !== state.profile) detailsOpen = true;
  if (m.navigation) {
    nav = m.navigation.nav || {};
    pruneNav();
    personal = m.navigation.personal || '';
    query = m.navigation.query || '';
    $('search').value = query;
    if (selected !== m.navigation.id) edition = 0;
    selected = m.navigation.id || null;
    page = 0;
    detailsOpen = true;
    const idx = grouped(rowsForView())
      .flatMap((x) => x[1])
      .findIndex((w) => w.Id === selected);
    if (idx >= 0) page = Math.floor(idx / (state.preferences.Gallery ? PAGE : TABLE_PAGE));
  }
  renderAll();
  if (m.navigation?.id) revealItem(m.navigation.id);
  if (m.nativeTest !== null && m.nativeTest !== undefined && nativePopupWaiter) {
    nativePopupWaiter({ ok: m.nativeTest, ms: m.nativeTestMs, detail: m.nativeTestDetail });
    nativePopupWaiter = null;
  }
}
function genreOptions(type) {
  return (
    (state.typeConfig[type] || Object.entries(state.typeConfig).find(([k]) => same(k, type))?.[1])?.genres ||
    []
  );
}
function toast(s, error = false) {
  const dialog = $('modal');
  if (dialog.open && error) {
    const banner = $('modalNotice');
    banner.textContent = String(s);
    banner.hidden = false;
    return;
  }
  const n = E('div', { class: 'toast' + (error ? ' error' : ''), text: String(s) });
  $('toasts').append(n);
  setTimeout(() => n.remove(), error ? 8000 : 3300);
}
async function safe(fn) {
  try {
    return await fn();
  } catch (e) {
    toast(e?.message || String(e), true);
    return undefined;
  }
}
let changing = false;
async function mutation(action, data = {}, after) {
  if (changing) throw new Error('Another change is in progress.');
  if (staleDraft && $('modal')?.open)
    throw new Error('This form was opened before synchronization. Close and reopen it before saving.');
  changing = true;
  document.body.classList.add('busy');
  try {
    const next = await rpc(action, data);
    if (next?.works || next?.delta) {
      await acceptSnapshot(next);
      if (!state.popup) {
        const layoutOnly =
          action === 'preferences' &&
          Object.keys(data).every((k) =>
            ['SidebarWidth', 'DetailsWidth', 'Dark', 'AccentColor', 'CornerRadius', 'Density'].includes(k)
          );
        if (!layoutOnly) renderAll();
      } else viewRows = rowsForView();
    }
    if (after) after(next);
    return true;
  } finally {
    changing = false;
    document.body.classList.remove('busy');
  }
}
