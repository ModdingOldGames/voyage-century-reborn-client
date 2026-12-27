'use strict';
// Provenance markers for handbook values (Wiki/README.md "Provenance markers").
// A cell in data.js is a plain string/number, or {t: text, h: link, p: kind, n: source note, u: source link}.
(function () {
  const kinds = {
    game: {label: '0.70', name: 'Game data', title: 'Read from the original 0.70 client files (or parsed from their text)'},
    bbo: {label: 'BBO', name: 'BBO client', title: 'From the Bounty Bay Online client, the later continuation; used where 0.70 has no value'},
    guide: {label: 'Guide', name: 'Guide', title: 'From a period guide, fan site or research table'},
    est: {label: 'Est.', name: 'Estimate', title: 'An estimate or a rule chosen for this server: no original source gives this value'}
  };
  function text(value) {
    if (value === null || value === undefined) return '';
    return typeof value === 'object' ? String(value.t) : String(value);
  }
  function marker(parent, value) {
    const kind = kinds[value.p];
    if (!kind) return;
    const tip = kind.title + (value.n ? '. Source: ' + value.n : '');
    const mark = document.createElement(value.u ? 'a' : 'span');
    mark.className = 'src src-' + value.p;
    mark.textContent = kind.label;
    mark.title = tip;
    mark.setAttribute('aria-label', kind.name + (value.n ? ': ' + value.n : ''));
    if (value.u) { mark.href = value.u; mark.target = '_blank'; mark.rel = 'noopener noreferrer'; }
    parent.append(' ', mark);
  }
  // Fills parent with one value: its text (a link when the cell has one) and its marker.
  function fill(parent, value) {
    if (value === null || value === undefined || value === '') { parent.append('—'); return parent; }
    if (typeof value !== 'object') { parent.append(String(value)); return parent; }
    const shown = typeof value.t === 'number' ? value.t.toLocaleString('en') : String(value.t);
    let holder = parent;
    if (value.h) { holder = document.createElement('a'); holder.href = value.h; parent.append(holder); }
    if (value.p === 'est') { const em = document.createElement('span'); em.className = 'estimate'; holder.append(em); holder = em; }
    holder.append(shown === '' ? '—' : shown);
    marker(parent, value);
    return parent;
  }
  window.VOYAGE_SOURCES = kinds;
  window.VOYAGE_TEXT = text;
  window.VOYAGE_MARK = marker;
  window.VOYAGE_FILL = fill;
})();
