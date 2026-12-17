'use strict';
// Item pictures (images.js, made by Wiki/capture: in-game captures of the release client): the bag cell and the worn
// look in the Items list and on item pages (#item/<key>). Independent of the other scripts: it decorates the Items table
// whenever it is drawn and adds the pictures to an item page, or makes one when no other script did.
(function () {
  const V = window.VOYAGE, images = window.VOYAGE_IMAGES || {};
  if (!V || !V.tables) return;
  const items = V.tables.find(t => t.title === 'Items');
  if (!items) return;
  const keyAt = items.fields.indexOf(items.key || 'ID');
  const rows = new Map(items.rows.map(r => [String(r[keyAt]), r]));
  const sexes = {m: 'Man', f: 'Woman'};
  const text = v => window.VOYAGE_TEXT ? window.VOYAGE_TEXT(v) : (v === null || v === undefined ? '' : String(typeof v === 'object' ? v.t : v));
  const bag = id => 'items/b/' + id + '.webp', worn = id => 'items/w/' + id + '.webp', thumb = id => 'items/t/' + id + '.webp';
  const href = key => '#item/' + encodeURIComponent(key);
  function img(parent, src, alt, cls, w, h) {
    const i = document.createElement('img');
    i.src = src; i.alt = alt; i.loading = 'lazy'; i.decoding = 'async';
    if (cls) i.className = cls;
    if (w) { i.width = w; i.height = h; }
    parent.append(i);
    return i;
  }

  // ---- the Items list: thumbnails in the Icon and Worn columns, item names link to their pages
  function decorate() {
    if (document.querySelector('h2').textContent !== 'Items') return;
    const head = [...document.querySelectorAll('thead th')].map(th => th.textContent.replace(/ [↑↓]$/, ''));
    const at = name => head.indexOf(name);
    const icon = at('Icon'), wear = at('Worn'), name = at('Item'), id = at(items.key || 'ID');
    if (id < 0) return;
    document.querySelectorAll('tbody tr').forEach(tr => {
      if (tr.dataset.pictures) return;
      tr.dataset.pictures = '1';
      const cells = tr.children, key = cells[id].textContent, pic = images[key] || {};
      const title = name >= 0 ? cells[name].textContent : key;
      if (icon >= 0) {
        cells[icon].replaceChildren();
        cells[icon].className = 'pic';
        if (pic.b) img(cells[icon], bag(pic.b), title + ' in the bag', 'bag', 62, 62); else cells[icon].append('—');
      }
      if (wear >= 0) {
        cells[wear].replaceChildren();
        cells[wear].className = 'pic';
        (pic.w || []).forEach(([sex, file]) => {
          const a = document.createElement('a');
          a.href = href(key);
          img(a, thumb(file), title + ' worn (' + (sexes[sex] || sex) + ')', 'thumb', 45, 60);
          cells[wear].append(a);
        });
        if (!pic.w) cells[wear].append('—');
      }
      if (name >= 0 && !cells[name].querySelector('a')) {
        const a = document.createElement('a');
        a.href = href(key);
        a.textContent = cells[name].textContent;
        cells[name].replaceChildren(a);
      }
    });
  }
  new MutationObserver(decorate).observe(document.querySelector('tbody'), {childList: true});

  // ---- item pages: the pictures above whatever the page shows (quest uses from quests.js), or a page of their own
  function figure(key) {
    const pic = images[key], row = rows.get(key);
    const box = document.createElement('section');
    box.className = 'item-pictures';
    if (!pic) {
      const p = document.createElement('p');
      p.className = 'note';
      p.textContent = 'No in-game pictures of this item in this release.';
      box.append(p);
      return box;
    }
    const name = row ? text(row[items.fields.indexOf('Item')]) : key;
    if (pic.b) {
      const f = document.createElement('figure');
      img(f, bag(pic.b), name + ' in the bag', 'bag big');
      const c = document.createElement('figcaption'); c.textContent = 'In the bag'; f.append(c);
      box.append(f);
    }
    (pic.w || []).forEach(([sex, file]) => {
      const f = document.createElement('figure');
      const a = document.createElement('a'); a.href = worn(file);
      img(a, worn(file), name + ' worn by a ' + (sexes[sex] || sex).toLowerCase(), 'worn', 240, 320);
      f.append(a);
      const c = document.createElement('figcaption'); c.textContent = 'Worn · ' + (sexes[sex] || sex); f.append(c);
      box.append(f);
    });
    const note = document.createElement('p');
    note.className = 'note';
    note.textContent = 'In-game captures of this release with the original 0.70 art (character with no other gear, standing pose).';
    box.append(note);
    return box;
  }
  function facts(key) {
    const row = rows.get(key), dl = document.createElement('dl');
    dl.className = 'item-facts';
    if (!row) return dl;
    items.fields.forEach((f, i) => {
      if (items.media && items.media[f]) return;
      const v = text(row[i]);
      if (v === '') return;
      const dt = document.createElement('dt'); dt.textContent = f;
      const dd = document.createElement('dd'); dd.textContent = v;
      dl.append(dt, dd);
    });
    return dl;
  }
  function route() {
    const m = /^#item\/(.+)$/.exec(location.hash);
    if (!m) {
      // leaving a page this script made (another script hides its own pages)
      if (document.body.classList.contains('item-paged')) {
        document.body.classList.remove('item-paged');
        const own = document.getElementById('page');
        if (own) { own.hidden = true; own.replaceChildren(); }
      }
      return;
    }
    const key = decodeURIComponent(m[1]);
    let page = document.getElementById('page');
    const shared = page && !page.hidden && page.childElementCount > 0;
    if (!shared) {
      // no other script made a page for this item: make one
      if (!page) { page = document.createElement('article'); page.id = 'page'; document.querySelector('.scroll').after(page); }
      page.hidden = false;
      page.replaceChildren();
      document.body.classList.add('item-paged');
      const row = rows.get(key);
      document.querySelector('h2').textContent = row ? text(row[items.fields.indexOf('Item')]) : key;
      document.getElementById('caption').textContent = 'Item ' + key;
      const back = document.createElement('p'); back.className = 'back';
      const a = document.createElement('a'); a.href = '#Items'; a.textContent = '← All items'; back.append(a);
      page.append(back);
    }
    if (page.querySelector('.item-pictures')) return;
    const row = rows.get(key), h2 = document.querySelector('h2');
    if (row && (h2.textContent === 'Item' || h2.textContent === key)) h2.textContent = text(row[items.fields.indexOf('Item')]);
    page.prepend(figure(key), facts(key));
  }
  window.addEventListener('hashchange', route);
  route();
  decorate();
})();
