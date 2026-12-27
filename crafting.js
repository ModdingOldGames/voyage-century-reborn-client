'use strict';
// Crafting (data.js: crafting, craftPages; Export/Crafting.cs):
// - #Crafting: every recipe grouped by craft and skill level (1-10, 11-20, ...), with materials, drawing, success and time;
// - item pages (#item/<key>): the recipes a drawing teaches and where the drawing comes from, the recipe that makes a
//   product, the recipes a material goes into. Drawn below what quests.js and items.js put on the page.
(function () {
  const V = window.VOYAGE;
  if (!V || !V.crafting) return;
  const $ = s => document.querySelector(s);
  const fill = (parent, v) => window.VOYAGE_FILL ? window.VOYAGE_FILL(parent, v) : (parent.append(String(v && typeof v === 'object' ? v.t : v)), parent);
  const pages = V.craftPages || {};
  function el(parent, name, text, cls) {
    const c = document.createElement(name);
    if (text !== undefined && text !== null) c.textContent = text;
    if (cls) c.className = cls;
    if (parent) parent.append(c);
    return c;
  }
  function list(parent, cells, sep) { cells.forEach((c, i) => { if (i) parent.append(sep || ', '); fill(parent, c); }); }

  // one table of recipes: product, craft, level, materials, drawing, success, time
  function recipes(parent, rows, withCraft) {
    const wrap = el(parent, 'div', null, 'scroll-inline');
    const table = el(wrap, 'table', null, 'recipes');
    const head = el(el(table, 'thead'), 'tr');
    const fields = ['Product'].concat(withCraft ? ['Craft'] : [], ['Level', 'Materials', 'Drawing', 'Success', 'Time']);
    fields.forEach(f => el(head, 'th', f));
    const body = el(table, 'tbody');
    rows.forEach(r => {
      const tr = el(body, 'tr');
      fill(el(tr, 'td'), r.product);
      if (withCraft) fill(el(tr, 'td'), r.craft);
      fill(el(tr, 'td', null, 'number'), r.level);
      list(el(tr, 'td'), r.materials);
      const d = el(tr, 'td');
      if (r.drawing) fill(d, r.drawing); else d.append('None needed');
      fill(el(tr, 'td'), r.success);
      fill(el(tr, 'td'), r.time);
    });
    return wrap;
  }

  // ---- the crafting side of item pages
  function itemSection(key) {
    const page = $('#page');
    if (!page || page.hidden || page.querySelector('.item-crafting')) return;
    const p = pages[key];
    if (!p) return;
    const box = el(page.querySelector('p.back') ? null : page, 'section', null, 'item-crafting');
    const back = page.querySelector('p.back');
    if (back) page.insertBefore(box, back);
    const drawing = p.teaches ? p : p.drawing;
    if (drawing) {
      el(box, 'h3', 'Recipes this drawing teaches');
      if (drawing.teaches.length) recipes(box, drawing.teaches, true); else el(box, 'p', 'No recipe of this release uses it.');
      if (!drawing.gated) el(box, 'p', 'No shop, quest or drop gives this drawing, so these recipes come with the skill.', 'note');
      el(box, 'h3', 'Where to get the drawing');
      const ul = el(box, 'ul', null, 'sources');
      drawing.from.forEach(c => fill(el(ul, 'li'), c));
      el(box, 'p', 'Right-click a drawing in the bag to learn it: the drawing is used up and its recipes join the Compose window.', 'note');
    }
    if (p.made && p.made.length) {
      el(box, 'h3', 'How to make it');
      recipes(box, p.made, true);
    }
    if (p.usedIn && p.usedIn.length) {
      el(box, 'h3', 'Crafting material for (' + p.usedIn.length + ')');
      list(el(box, 'p'), p.usedIn);
    }
  }
  function itemRoute() {
    const m = /^#item\/(.+)$/.exec(location.hash);
    if (m) itemSection(decodeURIComponent(m[1]));
  }

  // ---- #Crafting: by craft and level
  function index(craft) {
    const page = $('#page');
    document.body.classList.add('paged', 'craft-paged');
    page.hidden = false;
    page.replaceChildren();
    window.scrollTo(0, 0);
    document.querySelectorAll('nav a').forEach(a => { if (a.getAttribute('href') === '#Crafting') a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current'); });
    $('h2').textContent = craft ? craft : 'Crafting';
    $('#caption').textContent = V.crafting.count + ' recipes by craft and skill level. A recipe with a drawing needs that drawing learned first (' + V.crafting.drawings + ' drawings: sold beside their articles, quest rewards and pirate drops). Select a product, material or drawing for its page.';
    const toc = el(page, 'p', null, 'cats');
    const all = el(toc, 'a', 'All crafts'); all.href = '#Crafting'; if (!craft) all.setAttribute('aria-current', 'true');
    V.crafting.crafts.forEach(c => {
      const a = el(toc, 'a', c.craft + ' (' + c.bands.reduce((n, b) => n + b.recipes.length, 0) + ')');
      a.href = '#Crafting/' + encodeURIComponent(c.craft);
      if (c.craft === craft) a.setAttribute('aria-current', 'true');
    });
    V.crafting.crafts.filter(c => !craft || c.craft === craft).forEach(c => {
      const sec = el(page, 'section', null, 'craft-section');
      const h = el(sec, 'h3');
      const a = el(h, 'a', c.craft); a.href = '#skill/' + c.skill;
      c.bands.forEach(b => {
        el(sec, 'h4', b.title + ' · ' + b.recipes.length + (b.recipes.length === 1 ? ' recipe' : ' recipes'));
        recipes(sec, b.recipes, false);
      });
    });
  }
  function leave() {
    if (!document.body.classList.contains('craft-paged')) return;
    document.body.classList.remove('craft-paged', 'paged');
    const page = $('#page');
    if (page) { page.hidden = true; page.replaceChildren(); }
  }
  const previous = window.VOYAGE_ROUTE;
  window.VOYAGE_ROUTE = function (hash) {
    const m = /^#Crafting(?:\/(.+))?$/.exec(hash);
    if (!m) { leave(); return previous ? previous(hash) : false; }
    if (previous) previous('#');   // closes the other pages
    index(m[1] ? decodeURIComponent(m[1]) : '');
    return true;
  };
  const nav = $('nav');
  const link = document.createElement('a');
  link.textContent = 'Crafting'; link.href = '#Crafting';
  const items = [...nav.querySelectorAll('a')].find(a => a.getAttribute('href') === '#Items');
  if (items) items.after(link); else nav.append(link);
  window.addEventListener('hashchange', itemRoute);
  if (/^#Crafting/.test(location.hash)) window.VOYAGE_ROUTE(location.hash);
  itemRoute();
})();
