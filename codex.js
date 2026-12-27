'use strict';
// Pages from the in-game Codex (data.js "codex", Wiki/Export/Codex.cs): places (#place/<scene>), pets (#pet/<key>) and the
// Codex part of item pages (#item/<key>: stats, sold by, dropped by, gathered, crafted, quest rewards, used to make). Blocks
// keep the Codex shape: t = h1/h2/h3/p/li/kv/quote/table/rule, x = text, v = value, m = list mark, r = table rows (first row
// the header); links are [[#route|label]], **bold**, *italic*, `code`.
(function () {
  const V = window.VOYAGE;
  if (!V) return;
  // the Codex pages (3 MB) are a file of their own, codex-data.js, fetched the first time a page needs them
  let pages = V.codex || null, loading = null;
  function withPages(then) {
    if (pages) return then();
    if (!loading) loading = new Promise((ok, fail) => {
      const s = document.createElement('script');
      s.src = 'codex-data.js'; s.onload = () => { pages = window.VOYAGE_CODEX || {}; ok(); }; s.onerror = fail;
      document.head.append(s);
    });
    loading.then(then, () => { pages = {}; then(); });
  }
  const $ = s => document.querySelector(s);
  function el(parent, name, txt, cls) {
    const c = document.createElement(name);
    if (txt !== undefined && txt !== null) c.textContent = txt;
    if (cls) c.className = cls;
    if (parent) parent.append(c);
    return c;
  }
  // inline markup: links first, then bold, italic and code inside the plain parts
  function inline(parent, text) {
    const re = /\[\[(#[^|\]]+)\|([^\]]*)\]\]|\*\*([^*]+)\*\*|\*([^*]+)\*|`([^`]+)`/g;
    let at = 0, m;
    while ((m = re.exec(text))) {
      if (m.index > at) parent.append(text.slice(at, m.index));
      if (m[1]) { const a = el(parent, 'a', m[2]); a.href = m[1]; }
      else if (m[3]) el(parent, 'strong', m[3]);
      else if (m[4]) el(parent, 'em', m[4]);
      else el(parent, 'code', m[5]);
      at = re.lastIndex;
    }
    if (at < text.length) parent.append(text.slice(at));
    return parent;
  }
  function draw(parent, blocks) {
    let list = null, facts = null;
    blocks.forEach(b => {
      if (b.t !== 'li') list = null;
      if (b.t !== 'kv') facts = null;
      switch (b.t) {
        case 'h1': case 'h2': case 'h3': inline(el(parent, 'h4'), b.x); break;
        case 'li': if (!list) list = el(parent, b.m ? 'ol' : 'ul', null, 'codex-list'); inline(el(list, 'li'), b.x); break;
        case 'kv': if (!facts) facts = el(parent, 'dl', null, 'item-facts codex-facts'); inline(el(facts, 'dt'), b.x); inline(el(facts, 'dd'), b.v || ''); break;
        case 'quote': inline(el(parent, 'blockquote', null, 'note'), b.x); break;
        case 'rule': el(parent, 'hr'); break;
        case 'table': {
          if (!b.r || !b.r.length) break;
          const t = el(el(parent, 'div', null, 'scroll-inline'), 'table');
          const head = el(el(t, 'thead'), 'tr');
          b.r[0].forEach(c => inline(el(head, 'th'), c));
          const body = el(t, 'tbody');
          b.r.slice(1).forEach(r => { const tr = el(body, 'tr'); r.forEach(c => inline(el(tr, 'td'), c)); });
          break;
        }
        case 'shot': case 'code': inline(el(parent, 'p', null, 'note'), b.x); break;
        default: inline(el(parent, 'p'), b.x);
      }
    });
  }
  const tables = {place: 'Places', pet: 'Pets'};
  function own(kind, key) {
    const t = V.tables.find(x => x.title === tables[kind]);
    const row = t ? t.rows.find(r => String(r[r.length - 1]) === key) : null;
    const page = $('#page');
    document.body.classList.add('paged', 'item-paged');
    page.hidden = false;
    page.replaceChildren();
    window.scrollTo(0, 0);
    document.querySelectorAll('nav a').forEach(a => { if (a.getAttribute('href') === '#' + encodeURIComponent(tables[kind])) a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current'); });
    $('h2').textContent = row ? (row[0].t || row[0]) : key;
    $('#caption').textContent = row ? row[2] : '';
    withPages(() => {
      if (location.hash !== '#' + kind + '/' + encodeURIComponent(key) && decodeURIComponent(location.hash) !== '#' + kind + '/' + key) return;
      const blocks = pages[kind + '/' + key];
      if (blocks) draw(el(page, 'section', null, 'codex'), blocks);
      else el(page, 'p', 'This entry is not in the Codex of this release.', 'note');
      el(page, 'p', 'From the in-game Codex of this release.', 'note');
      const back = el(page, 'p', null, 'back');
      const a = el(back, 'a', '← All ' + tables[kind].toLowerCase()); a.href = '#' + encodeURIComponent(tables[kind]);
    });
  }
  const previous = window.VOYAGE_ROUTE;
  window.VOYAGE_ROUTE = function (hash) {
    const m = /^#(place|pet)\/(.+)$/.exec(hash);
    if (!m) return previous ? previous(hash) : false;
    if (previous) previous('#');
    own(m[1], decodeURIComponent(m[2]));
    return true;
  };
  // item pages: the Codex part under what items.js and quests.js show
  function itemPart() {
    const m = /^#item\/(.+)$/.exec(location.hash);
    if (!m) return;
    const hash = location.hash;
    withPages(() => {
      const blocks = pages['item/' + decodeURIComponent(m[1])], page = $('#page');
      if (location.hash !== hash || !blocks || !page || page.querySelector('.codex')) return;
      const box = el(null, 'section', null, 'codex');
      el(box, 'h3', 'In the in-game Codex');
      draw(box, blocks);
      page.append(box);
    });
  }
  window.addEventListener('hashchange', () => setTimeout(itemPart, 0));
  if (/^#(place|pet)\//.test(location.hash)) window.VOYAGE_ROUTE(location.hash);
  setTimeout(itemPart, 0);
})();
