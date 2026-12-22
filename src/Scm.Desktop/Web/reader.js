'use strict';
function previews(w, start = 0) {
  if (!w.Previews.length) return openEditor(w);
  if (state?.nativePopups && !$('modal').open) return launchPopup('preview', { id: w.Id, start });
  let i = Math.max(0, Math.min(start, w.Previews.length - 1));
  const dialog = $('modal'),
    b = modal('Preview images', title(w), 'preview-dialog');
  const error = E('p', {
    class: 'preview-error',
    hidden: true,
    text: 'Image unavailable. Check the assigned file path and format.',
  });
  const image = E('img', {
    class: 'preview-image',
    alt: 'Preview image',
    on: {
      load: () => {
        if (!image.isConnected) return;
        image.hidden = false;
        error.hidden = true;
        fitPreview(dialog, image);
      },
      error: () => {
        if (!image.isConnected) return;
        image.hidden = true;
        error.hidden = false;
      },
    },
  });
  const stage = E('div', { class: 'preview-stage' }, image, error),
    counter = E('span', { class: 'preview-counter muted', 'aria-live': 'polite' });
  const display = () => {
    error.hidden = true;
    image.hidden = false;
    image.src = `media/${encodeURIComponent(w.Id)}/${i}`;
    counter.textContent = `${i + 1} / ${w.Previews.length}`;
    prev.disabled = i === 0;
    next.disabled = i === w.Previews.length - 1;
  };
  const prev = iconButton('left', 'Previous preview', () => {
      if (i > 0) {
        i--;
        display();
      }
    }),
    next = iconButton('right', 'Next preview', () => {
      if (i < w.Previews.length - 1) {
        i++;
        display();
      }
    });
  b.append(stage);
  readerKeyHandler = (e) => {
    if ($('confirm').open) return;
    if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
      e.preventDefault();
      const n = clamp(i + (e.key === 'ArrowLeft' ? -1 : 1), 0, w.Previews.length - 1);
      if (n !== i) {
        i = n;
        display();
      }
    }
  };
  footer(
    prev,
    counter,
    next,
    btn(
      'Fit',
      () => {
        popupState(dialog).resized = false;
        popupState(dialog).moved = false;
        fitPreview(dialog, image, true);
      },
      '',
      { title: 'Fit dialog to image' }
    ),
    btn('Close', closeNow)
  );
  display();
}
function openReader(session, workTitle) {
  if (state?.nativePopups && !$('modal').open) return launchPopup('reader', { session, workTitle });
  const dialog = $('modal'),
    b = modal(session.manga ? 'Manga reader' : 'Image gallery', workTitle, 'wide tall reader-dialog');
  let pos = 0,
    grid = false,
    thumbPage = 0,
    fit = 'Fit window',
    rtl = session.manga,
    showList = !session.manga,
    full = false,
    timer = null,
    releasePages = null;
  const content = E('div', { class: 'reader-content' }),
    controls = E('div', { class: 'reader-toolbar' }),
    status = E('span', { class: 'muted' });
  b.classList.add('reader-body');
  b.append(controls, content);
  const url = (i, size) => `reader/${encodeURIComponent(session.id)}/${i}/${size}`;
  function stop() {
    if (timer) {
      clearInterval(timer);
      timer = null;
    }
  }
  async function fullscreen(v) {
    await rpc('readerFull', { full: v });
    full = v;
    dialog.classList.toggle('reader-full', full);
    render();
  }
  function move(delta) {
    grid = false;
    pos = Math.max(0, Math.min(session.names.length - 1, pos + delta));
    render();
  }
  function toggleGallery() {
    stop();
    grid = !grid;
    thumbPage = Math.floor(pos / 40);
    render();
  }
  function render() {
    releasePages?.();
    releasePages = null;
    status.textContent = grid
      ? `Gallery ${thumbPage + 1} / ${Math.ceil(session.names.length / 40)}`
      : `${pos + 1} / ${session.names.length}`;
    clear(
      controls,
      btn('← Previous', () => (grid ? (thumbPage--, render()) : move(-1)), '', {
        disabled: grid ? thumbPage === 0 : pos === 0,
      }),
      btn('Next →', () => (grid ? (thumbPage++, render()) : move(1)), '', {
        disabled: grid
          ? thumbPage >= Math.ceil(session.names.length / 40) - 1
          : pos >= session.names.length - 1,
      }),
      status,
      select(
        ['Fit window', 'Actual size', 'Fit width', 'Continuous'],
        fit,
        (v) => {
          fit = v;
          render();
        },
        { 'aria-label': 'Image fit' }
      ),
      select(
        ['Left to right', 'Right to left'],
        rtl ? 'Right to left' : 'Left to right',
        (v) => (rtl = v === 'Right to left'),
        { 'aria-label': 'Reading direction' }
      ),
      btn(showList ? 'Hide pages' : 'Page list', () => {
        showList = !showList;
        render();
      }),
      btn(grid ? 'Single page' : 'Gallery', toggleGallery),
      btn(full ? 'Exit fullscreen' : 'Fullscreen (F11)', () => fullscreen(!full)),
      btn(timer ? 'Stop slideshow' : 'Slideshow', () => {
        if (timer) stop();
        else {
          grid = false;
          timer = setInterval(() => {
            if (pos >= session.names.length - 1) {
              stop();
              render();
            } else move(1);
          }, 4000);
        }
        render();
      })
    );
    clear(content);
    content.classList.toggle('with-list', showList && !grid);
    if (grid) {
      const items = session.names.slice(thumbPage * 40, thumbPage * 40 + 40);
      content.append(
        E(
          'div',
          { class: 'reader-thumbs' },
          items.map((name, i) => {
            const index = thumbPage * 40 + i;
            const tile = btn(
              '',
              () => {
                pos = index;
                grid = false;
                render();
              },
              'reader-tile',
              { title: name, 'aria-label': 'Open page ' + (index + 1) }
            );
            tile.append(
              E('img', { src: url(index, 'thumb'), alt: '', loading: 'lazy' }),
              txt(`${index + 1}. ${name}`)
            );
            return tile;
          })
        )
      );
    } else {
      function syncPageList() {
        if (!showList) return;
        const first = Math.floor(pos / 100) * 100;
        let list = content.querySelector('.reader-pages');
        if (!list || Number(list.dataset.first) !== first) {
          list?.remove();
          const last = Math.min(session.names.length, first + 100);
          list = E(
            'div',
            { class: 'reader-pages', 'data-first': first },
            first > 0
              ? btn('Previous 100 pages', () => {
                  pos = first - 1;
                  render();
                })
              : null,
            session.names.slice(first, last).map((name, offset) => {
              const i = first + offset;
              return btn(
                `${i + 1}. ${name}`,
                () => {
                  pos = i;
                  render();
                },
                i === pos ? 'active' : '',
                { title: name }
              );
            }),
            last < session.names.length
              ? btn('Next 100 pages', () => {
                  pos = last;
                  render();
                })
              : null
          );
          content.prepend(list);
        }
        list
          .querySelectorAll('button')
          .forEach((button) =>
            button.classList.toggle('active', button.textContent.startsWith(pos + 1 + '. '))
          );
        requestAnimationFrame(() => {
          const active = list.querySelector('.active');
          if (!active || !list.isConnected) return;
          const item = active.getBoundingClientRect(),
            box = list.getBoundingClientRect();
          if (item.top < box.top) list.scrollTop += item.top - box.top;
          else if (item.bottom > box.bottom) list.scrollTop += item.bottom - box.bottom;
        });
      }
      syncPageList();
      if (fit === 'Continuous') {
        releasePages = continuousPages(content, session.names, url, pos, (i) => {
          pos = i;
          status.textContent = pos + 1 + ' / ' + session.names.length;
          controls.children[0].disabled = pos === 0;
          controls.children[1].disabled = pos === session.names.length - 1;
          syncPageList();
        });
        return;
      }
      const stage = E('div', {
        class:
          'reader-stage ' +
          { 'Fit window': 'fit-window', 'Actual size': 'actual-size', 'Fit width': 'fit-width' }[fit],
      });
      const img = E('img', {
        src: url(pos, 'full'),
        alt: `Page ${pos + 1}`,
        on: {
          error: () => {
            stage.replaceChildren(E('p', { class: 'muted', text: 'Cannot display this image.' }));
          },
        },
      });
      stage.append(img);
      content.append(stage);
    }
  }
  readerKeyHandler = (e) => {
    if (e.key === 'F11' || (e.key === 'Escape' && full)) {
      e.preventDefault();
      safe(() => fullscreen(!full));
    } else if (
      ['ArrowLeft', 'ArrowRight', 'PageUp', 'PageDown'].includes(e.key) &&
      !['SELECT', 'INPUT', 'TEXTAREA'].includes(document.activeElement?.tagName)
    ) {
      e.preventDefault();
      move(
        e.key === 'PageUp'
          ? -1
          : e.key === 'PageDown'
            ? 1
            : (e.key === 'ArrowRight' ? 1 : -1) * (rtl ? -1 : 1)
      );
    }
  };
  modalCloseHook = async () => {
    releasePages?.();
    stop();
    b.classList.remove('reader-body');
    await rpc('readerClose');
  };
  footer(btn('Close reader', closeNow));
  render();
}
