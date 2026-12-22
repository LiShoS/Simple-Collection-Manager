'use strict';
// Dialog geometry is local to the WebView, never a separate OS window.
const popupGeometry = new WeakMap();
const popupMargin = 8;
function popupLimits(d) {
  const w = Math.max(1, innerWidth - 2 * popupMargin),
    h = Math.max(1, innerHeight - 2 * popupMargin);
  return {
    w,
    h,
    minW: Math.min(d.id === 'confirm' ? 300 : 320, w),
    minH: Math.min(d.id === 'confirm' ? 160 : 220, h),
  };
}
const clamp = (v, lo, hi) => Math.min(Math.max(v, lo), Math.max(lo, hi));
function placePopup(d, x, y, w, h) {
  const l = popupLimits(d);
  w = clamp(w, l.minW, l.w);
  h = clamp(h, l.minH, l.h);
  x = clamp(x, popupMargin, innerWidth - popupMargin - w);
  y = clamp(y, popupMargin, innerHeight - popupMargin - h);
  Object.assign(d.style, {
    left: x + 'px',
    top: y + 'px',
    width: w + 'px',
    height: h + 'px',
    right: 'auto',
    bottom: 'auto',
    margin: '0',
  });
  d.classList.add('placed-popup');
}
function resetPopup(d) {
  popupGeometry.delete(d);
  d.classList.remove('placed-popup');
  for (const k of ['left', 'top', 'width', 'height', 'right', 'bottom', 'margin']) d.style.removeProperty(k);
}
function popupState(d) {
  if (!popupGeometry.has(d)) popupGeometry.set(d, { moved: false, resized: false });
  return popupGeometry.get(d);
}
function wirePopup(d) {
  const header = d.querySelector('.dialog-header');
  header.title = 'Drag to move this dialog';
  const start = (e, edge) => {
    if (
      e.button !== 0 ||
      !d.open ||
      (d.id === 'modal' && state?.popup) ||
      d.classList.contains('reader-full') ||
      (!edge && e.target.closest('button,input,select,textarea,a'))
    )
      return;
    e.preventDefault();
    const initial = d.getBoundingClientRect(),
      sx = e.clientX,
      sy = e.clientY,
      target = e.currentTarget,
      st = popupState(d);
    target.setPointerCapture(e.pointerId);
    d.classList.add('popup-dragging');
    const move = (ev) => {
      const dx = ev.clientX - sx,
        dy = ev.clientY - sy,
        l = popupLimits(d);
      let { x, y, width: w, height: h } = initial;
      if (!edge) {
        x += dx;
        y += dy;
        st.moved = true;
      } else {
        st.resized = true;
        if (edge.includes('e')) w = clamp(w + dx, l.minW, innerWidth - popupMargin - x);
        if (edge.includes('s')) h = clamp(h + dy, l.minH, innerHeight - popupMargin - y);
        if (edge.includes('w')) {
          const right = x + w;
          x = clamp(x + dx, popupMargin, right - l.minW);
          w = right - x;
        }
        if (edge.includes('n')) {
          const bottom = y + h;
          y = clamp(y + dy, popupMargin, bottom - l.minH);
          h = bottom - y;
        }
      }
      placePopup(d, x, y, w, h);
    };
    const stop = () => {
      target.removeEventListener('pointermove', move);
      target.removeEventListener('lostpointercapture', stop);
      d.classList.remove('popup-dragging');
    };
    target.addEventListener('pointermove', move);
    target.addEventListener('lostpointercapture', stop, { once: true });
  };
  header.addEventListener('pointerdown', (e) => start(e, ''));
  for (const edge of ['n', 's', 'e', 'w', 'ne', 'nw', 'se', 'sw']) {
    const handle = E('div', {
      class: 'popup-resize resize-' + edge,
      'aria-hidden': 'true',
      'data-edge': edge,
    });
    handle.addEventListener('pointerdown', (e) => start(e, edge));
    d.append(handle);
  }
  d.addEventListener('close', () => {
    if (!d.open) resetPopup(d);
  });
}
function fitPreview(dialog, image, force = false) {
  if (state?.popup) {
    if (!dialog.open || !image.naturalWidth) return;
    const body = $('modalBody'),
      style = getComputedStyle(body),
      padX = parseFloat(style.paddingLeft) + parseFloat(style.paddingRight),
      padY = parseFloat(style.paddingTop) + parseFloat(style.paddingBottom);
    safe(() =>
      rpc('popupFit', {
        imageWidth: image.naturalWidth,
        imageHeight: image.naturalHeight,
        chrome: Math.ceil(
          dialog.querySelector('.dialog-header').offsetHeight + $('modalFooter').offsetHeight + padY + 2
        ),
        padding: Math.ceil(padX + 4),
        force,
      })
    );
    return;
  }
  if (!dialog.open || !image.naturalWidth || popupState(dialog).resized) return;
  const l = popupLimits(dialog),
    st = popupState(dialog),
    old = dialog.getBoundingClientRect(),
    body = $('modalBody'),
    style = getComputedStyle(body),
    padX = parseFloat(style.paddingLeft) + parseFloat(style.paddingRight),
    padY = parseFloat(style.paddingTop) + parseFloat(style.paddingBottom);
  const chrome = () =>
    dialog.querySelector('.dialog-header').offsetHeight + $('modalFooter').offsetHeight + padY + 2;
  let overhead = chrome(),
    scale = Math.min(1, (l.w - padX - 4) / image.naturalWidth, (l.h - overhead - 4) / image.naturalHeight);
  scale = Math.max(0.01, scale);
  let w = clamp(Math.ceil(image.naturalWidth * scale + padX + 4), l.minW, l.w);
  placePopup(dialog, old.x, old.y, w, old.height);
  overhead = chrome();
  scale = Math.max(
    0.01,
    Math.min(1, (w - padX - 4) / image.naturalWidth, (l.h - overhead - 4) / image.naturalHeight)
  );
  const h = clamp(Math.ceil(image.naturalHeight * scale + overhead + 4), l.minH, l.h);
  placePopup(dialog, st.moved ? old.x : (innerWidth - w) / 2, st.moved ? old.y : (innerHeight - h) / 2, w, h);
}
function keepPopupsOnScreen() {
  if (state?.popup) return;
  for (const d of [$('modal'), $('confirm')]) {
    if (!d.open || d.classList.contains('reader-full')) continue;
    const img = d.querySelector('.preview-image');
    if (img && !popupState(d).resized) {
      fitPreview(d, img);
      continue;
    }
    if (d.classList.contains('placed-popup')) {
      const b = d.getBoundingClientRect();
      placePopup(d, b.x, b.y, b.width, b.height);
    }
  }
}
function modal(title, sub = '', cls = 'tall') {
  if (title !== 'Settings' && settingsDraft) {
    if (settingsDraft.changed) throw new Error('Apply your settings before opening this tool.');
    endSettings();
  }
  staleDraft = false;
  const d = $('modal');
  const preserve = d.open && $('modalTitle').textContent === title && d.classList.contains(cls.split(' ')[0]);
  if (!preserve) resetPopup(d);
  $('modalBody').classList.remove('reader-body', 'settings-body');
  $('modalNotice').hidden = true;
  $('modalNotice').textContent = '';
  if (!d.open) d.showModal();
  d.className = cls + (preserve && popupGeometry.has(d) && d.style.left ? ' placed-popup' : '');
  $('modalTitle').textContent = title;
  if (state?.popup && !preserve) safe(() => rpc('popupTitle', { title }));
  $('modalSubtitle').textContent = sub;
  $('modalSubtitle').hidden = !sub;
  clear($('modalBody'));
  clear($('modalFooter'));
  $('modalBody').scrollTop = 0;
  modalDirty = false;
  modalCloseHook = null;
  return $('modalBody');
}
function footer(...nodes) {
  clear($('modalFooter'), nodes);
}
function closeNow() {
  if (state?.popup && waiting.size) {
    toast('An operation is still in progress.', true);
    return;
  }
  modalDirty = false;
  const hook = modalCloseHook;
  modalCloseHook = null;
  readerKeyHandler = null;
  if (state?.popup) {
    if (closingModal) return;
    closingModal = true;
    safe(async () => {
      try {
        if (hook) await hook();
        if ($('modal').open) $('modal').close();
        clear($('modalBody'));
        clear($('modalFooter'));
        await rpc('popupClose');
      } catch (e) {
        closingModal = false;
        throw e;
      }
    });
    return;
  }
  if ($('modal').open) $('modal').close();
  if (hook) safe(hook);
}
async function requestClose() {
  if (closingModal || $('confirm').open) return;
  if (changing || waiting.size) {
    toast('An operation is still in progress.', true);
    return;
  }
  if (
    modalDirty &&
    !(await confirmAction(
      'Discard unsaved changes?',
      'The current form has unsaved edits. Close without saving?',
      'Discard'
    ))
  )
    return;
  closeNow();
}
function confirmAction(title, text, label = 'Confirm') {
  return new Promise((resolve) => {
    const d = $('confirm');
    resetPopup(d);
    $('confirmTitle').textContent = title;
    clear($('confirmText'), text);
    $('confirmYes').disabled = false;
    $('confirmYes').textContent = label;
    const done = (v) => {
      if (d.open) d.close();
      clear($('confirmText'));
      $('confirmNo').onclick = null;
      $('confirmYes').onclick = null;
      $('confirmYes').disabled = false;
      d.oncancel = null;
      resolve(v);
    };
    $('confirmNo').onclick = () => done(false);
    $('confirmYes').onclick = () => done(true);
    d.oncancel = (e) => {
      e.preventDefault();
      done(false);
    };
    d.showModal();
    $('confirmNo').focus();
  });
}
const dirty = (fn) => (v) => {
  if (settingsDraft) markSettings();
  modalDirty = true;
  fn(v);
};
function pathField(label, value, kind, fn, absolute = false, buttonLabel = 'Browse…') {
  const i = input(value, fn, { 'aria-label': label });
  return dropZone(
    E(
      'div',
      { class: 'field' },
      txt(label, 'field-label'),
      E(
        'div',
        { class: 'path-field' },
        i,
        btn(buttonLabel, async () => {
          const v = await rpc('choosePath', { kind, absolute });
          if (v != null) {
            i.value = v;
            fn(v);
          }
        })
      )
    ),
    kind,
    (paths) => {
      i.value = paths[0].path;
      fn(i.value);
    },
    absolute
  );
}
