'use strict';

// The projection owns derived state. Replacing a record invalidates its search,
// filter and sort values together. The original catalogue objects stay untouched.
class CatalogueProjection {
  constructor({ text, facet, sortKey, compare, normalize }) {
    Object.assign(this, { text, facet, sortKey, compare, normalize });
    this.replace([], []);
  }

  replace(rows, keys) {
    this.keys = [...keys];
    this.records = new Map();
    this.search = new Map();
    this.counts = new Map();
    this.facets = new Map();
    this.sortKeys = new Map();
    this.sorted = null;
    for (const key of keys) {
      this.counts.set(key, new Map());
      this.facets.set(key, new Map());
    }
    for (const w of rows) this.insert(w);
    this.rows = [...this.records.values()];
  }

  adjust(w, add) {
    for (const key of this.keys) {
      const values = this.facet(w, key);
      if (!values.length) continue;
      const map = this.facets.get(key);
      const counts = this.counts.get(key);
      // Membership is a set. Repeated tags cannot increase a count twice.
      for (const raw of values) {
        const value = this.normalize(raw);
        let ids = map.get(value);
        if (add) {
          if (!ids) map.set(value, ids = new Set());
          ids.add(w.Id);
          counts.set(value, ids.size);
        } else if (ids?.delete(w.Id)) {
          if (ids.size) counts.set(value, ids.size);
          else {
            counts.delete(value);
            map.delete(value);
          }
        }
      }
    }
  }

  insert(w) {
    const previous = this.records.get(w.Id);
    if (previous) {
      this.adjust(previous, false);
      this.sortKeys.delete(w.Id);
    }
    this.records.set(w.Id, w);
    this.search.set(w.Id, this.text(w));
    this.adjust(w, true);
  }

  remove(id) {
    const old = this.records.get(id);
    if (!old) return;
    this.adjust(old, false);
    this.records.delete(id);
    this.search.delete(id);
    this.sortKeys.delete(id);
  }

  // Keep the title tie-breaker and only one additional field per row.
  keysFor(row, field) {
    let entry = this.sortKeys.get(row.Id);
    if (!entry || entry.field !== field) {
      const title = entry?.title ?? this.sortKey(row, 'Title');
      entry = { row, field, title, value: field === 'Title' ? title : this.sortKey(row, field) };
      this.sortKeys.set(row.Id, entry);
    }
    return entry;
  }

  compareKeys(a, b, field, desc) {
    return this.compare(field, a.value, b.value, desc)
      || (field === 'Title' ? 0 : this.compare('Title', a.title, b.title, false))
      || (a.row.Id < b.row.Id ? -1 : a.row.Id > b.row.Id ? 1 : 0);
  }

  ordered(rows, field, desc) {
    // Resolve each key once instead of looking it up during every comparison.
    return rows.map(row => this.keysFor(row, field))
      .sort((a, b) => this.compareKeys(a, b, field, desc))
      .map(entry => entry.row);
  }

  apply(delta, keys, definitionsChanged = false) {
    if (definitionsChanged || keys.length !== this.keys.length || keys.some((key, i) => key !== this.keys[i])) {
      const next = new Map(this.records);
      for (const id of delta.removed) next.delete(id);
      for (const w of delta.upserts) next.set(w.Id, w);
      this.replace(next.values(), keys);
      return;
    }
    if (!delta.removed.length && !delta.upserts.length) return;
    for (const id of delta.removed) this.remove(id);
    for (const w of delta.upserts) this.insert(w);
    this.rows = [...this.records.values()];
    if (!this.sorted) return;

    const changes = new Set([...delta.removed, ...delta.upserts.map(w => w.Id)]);
    if (changes.size > 512) {
      this.sorted = null;
      return;
    }
    const { field, desc, rows } = this.sorted;
    const cmp = (a, b) => this.compareKeys(this.keysFor(a, field), this.keysFor(b, field), field, desc);
    const updated = [...changes].map(id => this.records.get(id)).filter(Boolean).sort(cmp);
    if (updated.length <= 8) {
      // A single edit should take logarithmically many expensive locale comparisons.
      const next = rows.filter(row => !changes.has(row.Id));
      for (const row of updated) {
        let lo = 0, hi = next.length;
        while (lo < hi) {
          const mid = Math.floor((lo + hi) / 2);
          if (cmp(next[mid], row) < 0) lo = mid + 1;
          else hi = mid;
        }
        next.splice(lo, 0, row);
      }
      this.sorted = { field, desc, rows: next };
      return;
    }
    const merged = [];
    let i = 0;
    for (const row of rows) {
      if (changes.has(row.Id)) continue;
      while (i < updated.length && cmp(updated[i], row) < 0) merged.push(updated[i++]);
      merged.push(row);
    }
    while (i < updated.length) merged.push(updated[i++]);
    this.sorted = { field, desc, rows: merged };
  }

  // Multiple values in one category form a union. Separate categories intersect.
  matchingIds(key, value) {
    const index = this.facets.get(key);
    if (!index) return null;
    if (!Array.isArray(value)) return index.get(this.normalize(value));
    if (value.length === 1) return index.get(this.normalize(value[0]));
    const union = new Set();
    for (const option of value) {
      const ids = index.get(this.normalize(option));
      if (ids) for (const id of ids) union.add(id);
    }
    return union;
  }

  query({ field, desc, filters, personal, terms }) {
    const sets = [];
    for (const [key, value] of Object.entries(filters)) {
      const ids = this.matchingIds(key, value);
      if (!ids?.size) return [];
      sets.push(ids);
    }
    sets.sort((a, b) => a.size - b.size);
    const matches = w => {
      if (personal && !(personal === 'Missing' ? this.normalize(w.Status) === 'missing' : w[personal])) return false;
      for (const ids of sets) if (!ids.has(w.Id)) return false;
      if (terms.length) {
        const text = this.search.get(w.Id);
        for (const term of terms) if (!text.includes(term)) return false;
      }
      return true;
    };
    if (sets.length && sets[0].size < this.rows.length / 8) {
      const candidates = sets.shift();
      return this.ordered([...candidates].map(id => this.records.get(id)).filter(matches), field, desc);
    }
    if (!this.sorted || this.sorted.field !== field || this.sorted.desc !== desc) {
      this.sorted = { field, desc, rows: this.ordered(this.rows, field, desc) };
    }
    return sets.length || personal || terms.length ? this.sorted.rows.filter(matches) : this.sorted.rows.slice();
  }
}
