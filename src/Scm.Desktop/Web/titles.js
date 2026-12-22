'use strict';

// The shortcuts are suggestions. Stored tags belong directly to each spelling.
function titleTagSuggestions(items) {
  const defaults = ['Original', 'English', 'Romaji'];
  const used = new Map();
  for (const w of items) {
    for (const alternative of w.AlternativeTitles || []) {
      for (const tag of alternative.Tags) {
        const key = choiceKey(tag);
        if (!used.has(key)) used.set(key, { tag, count: 0 });
        used.get(key).count++;
      }
    }
  }
  const ranked = [...used.values()].sort((a, b) => b.count - a.count || cmp(a.tag, b.tag));
  return unique([...defaults, ...ranked.map(x => x.tag)]).slice(0, 6);
}

function alternativeTitleEditor(titles, suggestions) {
  const root = E('div', { class: 'alternative-titles' });
  const add = btn('Add alternative title', () => {
    titles.push({ Text: '', Tags: [] });
    modalDirty = true;
    draw(titles.length - 1);
  }, 'text-btn');
  function titleRow(item, index) {
    const number = index + 1;
    const name = input(item.Text, dirty(v => { item.Text = v; refresh(); }), { dir: 'auto', class: 'alt-title-input' });
    const tags = input(item.Tags.join(', '), dirty(value => {
      item.Tags = tokens(value);
      refresh();
    }), {
      placeholder: 'Type tags, separated by commas',
      autocomplete: 'off',
      'aria-label': 'Title tags ' + number,
      title: 'Tag this title only. Choose suggestions or type your own tags separated by commas.',
    });
    const shortcuts = suggestions().map(tag => btn(tag, () => {
      const current = item.Tags.findIndex(t => same(t, tag));
      if (current < 0) item.Tags.push(tag);
      else item.Tags.splice(current, 1);
      tags.value = item.Tags.join(', ');
      modalDirty = true;
      refresh();
    }, 'title-tag-choice'));
    function refresh() {
      if (item.Text.trim() || !item.Tags.length) {
        name.removeAttribute('aria-invalid');
        name.removeAttribute('aria-describedby');
        name.parentElement?.querySelector('.title-error')?.remove();
      }
      for (const button of shortcuts)
        button.setAttribute('aria-pressed', String(item.Tags.some(t => same(t, button.textContent))));
    }
    refresh();
    return E('div', { class: 'alt-title-row', role: 'group', 'aria-label': 'Alternative title ' + number },
      field('Alternative title', name),
      field('Title tags', tags),
      iconButton('remove', 'Remove alternative title ' + number, () => {
        titles.splice(index, 1);
        modalDirty = true;
        draw(Math.min(index, titles.length - 1));
      }),
      E('div', { class: 'title-tag-choices' }, shortcuts)
    );
  }
  function draw(focusIndex) {
    clear(root, titles.map(titleRow), add);
    if (focusIndex != null)
      (root.querySelectorAll('.alt-title-input')[focusIndex] || add).focus();
  }
  draw();
  return root;
}

function reportMissingTitle(input, number) {
  input.setAttribute('aria-invalid', 'true');
  input.setAttribute('aria-describedby', 'title-error-' + number);
  if (!input.parentElement.querySelector('.title-error')) {
    input.parentElement.append(E('span', {
      id: 'title-error-' + number, role: 'alert', class: 'title-error',
      text: 'Enter alternative title ' + number + ' or remove its tags.',
    }));
  }
  input.focus();
}

function titleDescription(alternative) {
  return alternative.Tags.length ? alternative.Tags.join(' · ') + ' — ' + alternative.Text : alternative.Text;
}

function matchingTitle(w, search) {
  if (!search.trim() || !w.AlternativeTitles?.length) return '';
  const terms = search.trim().toLocaleLowerCase().split(/\s+/);
  const primary = title(w).toLocaleLowerCase();
  const extra = terms.filter(term => !primary.includes(term));
  if (!extra.length) return '';
  const found = w.AlternativeTitles.find(t => {
    const text = [t.Text, ...t.Tags].join(' ').toLocaleLowerCase();
    return extra.some(term => text.includes(term));
  });
  return found ? titleDescription(found) : '';
}

function alternativeTitleDetails(w) {
  const rows = w.AlternativeTitles.filter(t => t.Tags.length || !same(t.Text, title(w)));
  if (!rows.length) return null;
  return E('ul', { class: 'detail-original', 'aria-label': 'Alternative titles' },
    rows.map(t => E('li', {},
      t.Tags.map(tag => txt(tag, 'title-tag')),
      E('bdi', { text: t.Text })
    )));
}
