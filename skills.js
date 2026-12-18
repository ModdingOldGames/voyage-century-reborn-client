'use strict';
// "#skill/<KEY>" (item levels, quest rewards, Skills.cs): the Skills & Stunts table searched for that skill's name.
(function () {
  const V = window.VOYAGE;
  if (!V) return;
  const table = V.tables.find(t => t.title === 'Skills & Stunts');
  if (!table) return;
  const text = v => v && typeof v === 'object' ? String(v.t) : String(v);
  const id = table.fields.indexOf('ID'), nameAt = table.fields.indexOf('Name');
  const previous = window.VOYAGE_ROUTE;
  window.VOYAGE_ROUTE = function (hash) {
    const m = /^#skill\/(.+)$/.exec(hash);
    if (!m) return previous ? previous(hash) : false;
    const key = decodeURIComponent(m[1]);
    const row = table.rows.find(r => text(r[id]) === key);
    const target = '#' + encodeURIComponent(table.title);
    history.replaceState(null, '', target);
    const handled = previous ? previous(target) : false;
    setTimeout(() => {
      const input = document.querySelector('input[type=search]');
      if (!input || !row) return;
      input.value = text(row[nameAt]);
      input.dispatchEvent(new Event('input'));
    }, 0);
    return handled;
  };
  if (/^#skill\//.test(location.hash)) window.dispatchEvent(new HashChangeEvent('hashchange'));
})();
