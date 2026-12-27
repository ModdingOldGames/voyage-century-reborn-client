'use strict';
// In-game pictures (images.js, made by Wiki/capture from captures of the release client) and the item groups.
// - Tables with "media" in data.js (Items, Ships, Sea enemies, Bestiary; Skills & Stunts icons): pictures in their columns.
// - Items: category and group navigation (#Items/<category>/<group>), drawn through wiki.js's table.
// - Pages: the pictures on item pages (#item/<key>, beside quests.js's quest uses) and ship and creature pages
//   (#ship/<key>, #sea/<key>, #creature/<model>) of their own.
(function () {
  const V = window.VOYAGE, images = window.VOYAGE_IMAGES || {};
  if (!V || !V.tables) return;
  const $ = s => document.querySelector(s);
  const text = v => window.VOYAGE_TEXT ? window.VOYAGE_TEXT(v) : (v === null || v === undefined ? '' : String(typeof v === 'object' ? v.t : v));
  const fill = (parent, v) => window.VOYAGE_FILL ? window.VOYAGE_FILL(parent, v) : (parent.append(text(v)), parent);
  const items = V.tables.find(t => t.title === 'Items');
  const pictured = V.tables.filter(t => t.media);
  const sexes = {m: 'Man', f: 'Woman'};
  const src = {b: id => 'items/b/' + id + '.webp', w: id => 'items/w/' + id + '.webp', m: id => 'items/m/' + id + '.webp', t: id => 'items/t/' + id + '.webp', i: id => 'items/i/' + id + '.webp'};
  const keyAt = t => t.fields.indexOf(t.key || 'ID');
  const picOf = (t, key) => images[(t.pic || '') + key] || {};
  function el(parent, name, txt, cls) {
    const c = document.createElement(name);
    if (txt !== undefined && txt !== null) c.textContent = txt;
    if (cls) c.className = cls;
    if (parent) parent.append(c);
    return c;
  }
  function img(parent, file, alt, cls, w, h) {
    const i = el(parent, 'img', null, cls);
    i.src = file; i.alt = alt; i.loading = 'lazy'; i.decoding = 'async';
    if (w) { i.width = w; i.height = h; }
    return i;
  }
  const current = () => (typeof section !== 'undefined' && section) ? (section.base || section) : null;

  // ---- picture columns of the table on screen
  function decorate() {
    const t = current();
    if (!t || !t.media || document.body.classList.contains('paged')) return;
    const head = [...document.querySelectorAll('thead th')].map(th => th.textContent.replace(/ [↑↓]$/, ''));
    const id = head.indexOf(t.key || 'ID'), name = head.indexOf(t.fields[1]);
    document.querySelectorAll('tbody tr').forEach(tr => {
      if (id < 0 && tr.dataset.key === undefined) return;
      if (tr.dataset.pictures) return;
      tr.dataset.pictures = '1';
      const cells = tr.children, key = tr.dataset.key !== undefined ? tr.dataset.key : cells[id].textContent, pic = picOf(t, key);
      const title = name >= 0 ? cells[name].textContent : key;
      const href = t.route ? '#' + t.route + '/' + encodeURIComponent(key) : '#item/' + encodeURIComponent(key);
      Object.entries(t.media).forEach(([field, kind]) => {
        const at = head.indexOf(field);
        if (at < 0) return;
        const cell = cells[at];
        cell.replaceChildren();
        cell.className = 'pic';
        if (kind === 'bag') { if (pic.b) img(cell, src.b(pic.b), title + ' in the bag', 'bag', 62, 62); else cell.append('—'); }
        else if (kind === 'wear') {
          (pic.w || []).forEach(([sex, file]) => {
            const a = el(cell, 'a'); a.href = href;
            img(a, src.t(file), title + ' worn (' + (sexes[sex] || sex) + ')', 'thumb', 45, 60);
          });
          if (!pic.w) cell.append('—');
        } else if (kind === 'icon') {
          if (pic.i) { const a = el(cell, 'a'); a.href = href; img(a, src.i(pic.i), title, 'sk-icon', 36, 36); } else cell.append('—');
        } else if (kind === 'model') {
          if (pic.m) { const a = el(cell, 'a'); a.href = href; img(a, src.t(pic.m), title, 'thumb model', 120, 90); } else cell.append('—');
        }
      });
    });
  }
  new MutationObserver(decorate).observe($('tbody'), {childList: true});

  // ---- Items by category and group
  const groups = el(null, 'div', null, 'item-groups');
  groups.setAttribute('role', 'navigation');
  groups.setAttribute('aria-label', 'Item categories');
  groups.hidden = true;
  $('.top').after(groups);
  const cats = items ? (items.categories || []) : [];
  const ci = items ? items.fields.indexOf('Category') : -1, gi = items ? items.fields.indexOf('Group') : -1;
  const groupsOf = c => [...new Set(items.rows.filter(r => r[ci] === c).map(r => r[gi]))];
  const slug = s => encodeURIComponent(s);
  function itemList(cat, grp) {
    if (!items || typeof draw !== 'function') return false;
    const rows = items.rows.filter(r => (!cat || r[ci] === cat) && (!grp || r[gi] === grp));
    section = Object.assign({}, items, {rows, base: items});
    document.querySelectorAll('nav a').forEach(a => { if (a.getAttribute('href') === '#Items') a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current'); });
    $('h2').textContent = grp ? grp : cat ? cat : 'Items';
    $('#caption').textContent = (cat ? 'Items · ' + cat + (grp ? ' · ' + grp : '') + '. ' : '') + items.caption;
    input.value = ''; page = 0; order = -1; direction = 1;
    $('.scroll').scrollLeft = 0;
    groups.replaceChildren();
    const top = el(groups, 'p', null, 'cats');
    const all = el(top, 'a', 'All items'); all.href = '#Items'; if (!cat) all.setAttribute('aria-current', 'true');
    cats.forEach(c => {
      const a = el(top, 'a', c); a.href = '#Items/' + slug(c);
      if (c === cat) a.setAttribute('aria-current', 'true');
    });
    if (cat) {
      const sub = el(groups, 'p', null, 'subs');
      const a = el(sub, 'a', 'All ' + cat.toLowerCase()); a.href = '#Items/' + slug(cat); if (!grp) a.setAttribute('aria-current', 'true');
      groupsOf(cat).forEach(g => {
        const b = el(sub, 'a', g + ' (' + items.rows.filter(r => r[ci] === cat && r[gi] === g).length + ')');
        b.href = '#Items/' + slug(cat) + '/' + slug(g);
        if (g === grp) b.setAttribute('aria-current', 'true');
      });
    }
    groups.hidden = false;
    draw();
    return true;
  }

  // ---- ship and creature pages
  const pages = {ship: 'Ships', sea: 'Sea enemies', creature: 'Bestiary'};
  function modelPage(route, key) {
    const t = V.tables.find(x => x.title === pages[route]);
    const page = $('#page');
    document.body.classList.add('paged', 'item-paged');
    page.hidden = false;
    page.replaceChildren();
    window.scrollTo(0, 0);
    document.querySelectorAll('nav a').forEach(a => { if (a.getAttribute('href') === '#' + encodeURIComponent(pages[route])) a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current'); });
    const at = t ? keyAt(t) : -1;
    const rows = t ? t.rows.filter(r => String(r[at]) === key) : [];
    $('h2').textContent = rows.length ? text(rows[0][1]) : key;
    $('#caption').textContent = t ? t.title : '';
    const pic = t ? picOf(t, key) : {};
    const box = el(page, 'section', null, 'item-pictures');
    if (pic.m) {
      const f = el(box, 'figure');
      const a = el(f, 'a'); a.href = src.m(pic.m);
      img(a, src.m(pic.m), $('h2').textContent, 'model', 640, 480);
      el(f, 'figcaption', route === 'creature' ? 'Standing, as met in the world' : 'Plain sails, three-quarter view');
      el(box, 'p', 'In-game capture of this release with the original 0.70 art.', 'note');
    } else el(box, 'p', 'No in-game picture of this ' + (route === 'creature' ? 'creature' : 'ship') + ' in this release.', 'note');
    if (rows.length === 1) {
      // one entry (a sea enemy): its facts as a list, the loot in full and how it is sized included
      const dl = el(page, 'dl', null, 'item-facts');
      t.fields.forEach((f, i) => {
        if ((t.media && t.media[f]) || i === 1 || text(rows[0][i]) === '') return;
        el(dl, 'dt', f);
        fill(el(dl, 'dd'), rows[0][i]);
      });
    } else if (rows.length) {
      const fields = t.fields.map((f, i) => [f, i]).filter(([f]) => !(t.media && t.media[f]));
      const wrap = el(page, 'div', null, 'scroll-inline');
      const table = el(wrap, 'table');
      const tr = el(el(table, 'thead'), 'tr');
      fields.forEach(([f]) => el(tr, 'th', f));
      const body = el(table, 'tbody');
      rows.forEach(r => { const row = el(body, 'tr'); fields.forEach(([, i]) => fill(el(row, 'td'), i === 1 ? text(r[i]) : r[i])); });
    }
    const back = el(page, 'p', null, 'back');
    const a = el(back, 'a', '← All ' + (t ? t.title.toLowerCase() : 'entries')); a.href = '#' + encodeURIComponent(t ? t.title : '');
  }

  // ---- routes: wraps quests.js's router (wiki.js asks it first)
  const previous = window.VOYAGE_ROUTE;
  window.VOYAGE_ROUTE = function (hash) {
    const m = /^#(ship|sea|creature)\/(.+)$/.exec(hash);
    const g = /^#Items(?:\/([^/]+)(?:\/(.+))?)?$/.exec(hash);
    if (!m && !g) {
      groups.hidden = true;
      leave();
      return previous ? previous(hash) : false;
    }
    if (previous) previous('#');   // closes a quests.js page
    leave();
    if (m) { groups.hidden = true; modelPage(m[1], decodeURIComponent(m[2])); return true; }
    return itemList(g[1] ? decodeURIComponent(g[1]) : '', g[2] ? decodeURIComponent(g[2]) : '');
  };
  function leave() {
    if (!document.body.classList.contains('item-paged')) return;
    document.body.classList.remove('item-paged', 'paged');
    const own = $('#page');
    if (own) { own.hidden = true; own.replaceChildren(); }
  }

  // ---- item pages: the pictures above whatever the page shows (quest uses from quests.js), or a page of their own
  // item pages of the Items and Discoveries tables (discovery records moved out of Items keep their #item/ pages)
  const discoveries = V.tables.find(t => t.title === 'Discoveries');
  const itemRows = new Map([items, discoveries].filter(Boolean).flatMap(t => t.rows.map(r => [String(r[keyAt(t)]), r])));
  function figure(key) {
    const pic = images[key] || {}, row = itemRows.get(key);
    const box = el(null, 'section', null, 'item-pictures');
    if (!pic.b && !pic.w) { el(box, 'p', 'No in-game pictures of this item in this release.', 'note'); return box; }
    const name = row ? text(row[1]) : key;
    if (pic.b) { const f = el(box, 'figure'); img(f, src.b(pic.b), name + ' in the bag', 'bag big'); el(f, 'figcaption', 'In the bag'); }
    (pic.w || []).forEach(([sex, file]) => {
      const f = el(box, 'figure');
      const a = el(f, 'a'); a.href = src.w(file);
      img(a, src.w(file), name + ' worn by a ' + (sexes[sex] || sex).toLowerCase(), 'worn', 240, 320);
      el(f, 'figcaption', 'Worn · ' + (sexes[sex] || sex));
    });
    el(box, 'p', 'In-game captures of this release with the original 0.70 art (character with no other gear, standing pose).', 'note');
    return box;
  }
  function facts(key) {
    const row = itemRows.get(key), dl = el(null, 'dl', null, 'item-facts');
    if (!row) return dl;
    items.fields.forEach((f, i) => {
      if (items.media && items.media[f]) return;
      if (text(row[i]) === '') return;
      el(dl, 'dt', f);
      const dd = el(dl, 'dd');
      if ((f === 'Category' || f === 'Group') && text(row[ci]) === 'Discoveries') { const a = el(dd, 'a', text(row[i])); a.href = '#Discoveries'; }
      else if (f === 'Category') { const a = el(dd, 'a', text(row[i])); a.href = '#Items/' + slug(text(row[i])); }
      else if (f === 'Group') { const a = el(dd, 'a', text(row[i])); a.href = '#Items/' + slug(text(row[ci])) + '/' + slug(text(row[i])); }
      else fill(dd, i === 1 && typeof row[i] === 'object' ? Object.assign({}, row[i], {h: undefined}) : row[i]);
    });
    return dl;
  }
  function itemRoute() {
    const m = /^#item\/(.+)$/.exec(location.hash);
    if (!m) return;
    const key = decodeURIComponent(m[1]);
    let page = $('#page');
    const shared = page && !page.hidden && page.childElementCount > 0;
    if (!shared) {
      document.body.classList.add('paged', 'item-paged');
      page.hidden = false;
      page.replaceChildren();
      const row = itemRows.get(key);
      $('h2').textContent = row ? text(row[1]) : key;
      $('#caption').textContent = 'Item';
      const back = el(page, 'p', null, 'back');
      const a = el(back, 'a', '← All items'); a.href = '#Items';
    }
    if (page.querySelector('.item-pictures')) return;
    const row = itemRows.get(key), h2 = $('h2');
    if (row && (h2.textContent === 'Item' || h2.textContent === key)) h2.textContent = text(row[1]);
    page.prepend(figure(key), facts(key));
  }
  window.addEventListener('hashchange', itemRoute);
  if (/^#(ship|sea|creature|Items)/.test(location.hash)) window.VOYAGE_ROUTE(location.hash);
  itemRoute();
  decorate();
})();
