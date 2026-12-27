'use strict';
// Skills & Stunts (data.js: skills, the "Skills & Stunts" table; Export/Skills.cs), in-game icons from images.js
// ("skill:<KEY>" -> items/i/<id>.webp, Wiki/capture). Routes:
// - #Skills%20%26%20Stunts: the landing page, one card per family (skill, development route, production knowledge);
// - #Skills/<family>[/<page>][?<KEY>]: the family's tree beside a compact table (a node highlighted);
// - #Skills/all: the whole table (wiki.js); #skill/<KEY>: the page of a skill, special skill, route stunt or knowledge.
// The trees are laid out here, without a library: HTML cards over an SVG of the requirement edges. Skill trees put the
// special skills and titles in rows by the skill level they need; route trees keep the places of the 0.70 route windows.
(function () {
  const V = window.VOYAGE;
  if (!V || !V.skills || !V.tables) return;
  const S = V.skills, N = S.nodes, images = window.VOYAGE_IMAGES || {};
  const $ = s => document.querySelector(s);
  const text = v => window.VOYAGE_TEXT ? window.VOYAGE_TEXT(v) : (v === null || v === undefined ? '' : String(typeof v === 'object' ? v.t : v));
  const fill = (parent, v) => window.VOYAGE_FILL ? window.VOYAGE_FILL(parent, v) : (parent.append(text(v)), parent);
  const table = V.tables.find(t => t.title === 'Skills & Stunts');
  const home = '#' + encodeURIComponent('Skills & Stunts');
  const families = new Map(S.families.map(f => [f.id, f]));
  const routes = new Map(S.routes.map(r => [r.id, r.name]));
  const KIND = {skill: 'Skill', active: 'Special skill (active)', passive: 'Special skill (passive)', 'route-active': 'Route stunt (active)',
    'route-passive': 'Route stunt (passive)', knowledge: 'Knowledge', title: 'Title'};
  // who needs whom: the edges read from the other end
  const unlocks = new Map();
  Object.keys(N).forEach(k => (N[k].req || []).forEach(r => {
    if (!unlocks.has(r.k)) unlocks.set(r.k, []);
    unlocks.get(r.k).push({k, lv: r.lv, c: r.c});
  }));

  function el(parent, name, txt, cls) {
    const c = document.createElement(name);
    if (txt !== undefined && txt !== null) c.textContent = txt;
    if (cls) c.className = cls;
    if (parent) parent.append(c);
    return c;
  }
  function link(parent, href, txt, cls) { const a = el(parent, 'a', txt, cls); a.href = href; return a; }
  const nodeHref = k => k.startsWith('TITLE:') ? '#skill/' + encodeURIComponent(N[k].skill) : '#skill/' + encodeURIComponent(k);
  const familyHref = (id, pageName, key) => '#Skills/' + id + (pageName ? '/' + encodeURIComponent(pageName.toLowerCase()) : '') + (key ? '?' + encodeURIComponent(key) : '');
  const initials = s => s.replace(/[^A-Za-z ]/g, ' ').trim().split(/\s+/).slice(0, 2).map(w => w[0]).join('').toUpperCase() || '?';

  // the in-game icon of a node (a capture of the game's own window), or a lettered stand-in
  function icon(parent, key, size, cls) {
    const n = N[key], pic = images['skill:' + key];
    if (pic && pic.i) {
      const i = el(parent, 'img', null, 'sk-icon' + (cls ? ' ' + cls : ''));
      i.src = 'items/i/' + pic.i + '.webp'; i.alt = ''; i.width = size; i.height = size; i.loading = 'lazy'; i.decoding = 'async';
      return i;
    }
    const s = el(parent, 'span', n && n.k === 'title' ? 'T' : initials(n ? n.n : key), 'sk-icon ph k-' + (n ? n.k : 'skill') + (cls ? ' ' + cls : ''));
    s.style.width = s.style.height = size + 'px';
    s.style.fontSize = Math.round(size * 0.34) + 'px';
    s.setAttribute('aria-hidden', 'true');
    return s;
  }
  function spText(n) { const v = text(n.sp); return v === '' ? '' : /^\d+$/.test(v) ? v + ' SP' : v; }
  function meta(n) {
    if (n.k === 'skill') return 'Skill · Lv 1-' + n.max;
    if (n.k === 'title') return text(n.price);
    const parts = [n.max > 1 ? 'Max Lv ' + n.max : '1 level'];
    if (spText(n)) parts.push(spText(n));
    return parts.join(' · ');
  }

  // ---- tooltip: SP, cooldown, what it needs and does (with the source badges)
  const tip = el(document.body, 'div', null, 'sk-tip');
  tip.setAttribute('role', 'tooltip'); tip.id = 'sk-tip'; tip.hidden = true;
  function showTip(target, key) {
    const n = N[key];
    if (!n) return;
    tip.replaceChildren();
    el(tip, 'b', n.n);
    el(tip, 'div', KIND[n.k] || n.k, 'tip-kind');
    const dl = el(tip, 'dl');
    const row = (label, v) => { if (text(v) === '') return; el(dl, 'dt', label); fill(el(dl, 'dd'), v); };
    if (n.k !== 'skill' && n.k !== 'title') { row('SP', n.sp); row('Cooldown', n.cd); }
    if (n.k === 'title') row('Fee', n.price);
    (n.req || []).forEach((r, i) => row(i ? '' : 'Needs', r.c));
    if (n.e) el(tip, 'p', n.e);
    tip.hidden = false;
    const r = target.getBoundingClientRect(), w = Math.min(320, window.innerWidth - 16);
    tip.style.maxWidth = w + 'px';
    const th = tip.offsetHeight;
    let left = Math.min(Math.max(8, r.left + r.width / 2 - w / 2), window.innerWidth - w - 8);
    let top = r.bottom + 8;
    if (top + th > window.innerHeight - 8) top = Math.max(8, r.top - th - 8);
    tip.style.left = left + 'px'; tip.style.top = top + 'px';
  }
  function hideTip() { tip.hidden = true; }
  window.addEventListener('scroll', hideTip, {passive: true});

  // ---- a tree: cards placed on a canvas, the requirement edges below them in SVG, zoom and fit for small screens
  const NW = 80, NH = 76;
  function tree(parent, model, selected) {
    const box = el(parent, 'figure', null, 'tree');
    const bar = el(box, 'div', null, 'tree-bar');
    const view = el(box, 'div', null, 'tree-view');
    view.tabIndex = 0;
    view.setAttribute('role', 'region');
    view.setAttribute('aria-label', model.title || 'Skill tree');
    const sizer = el(view, 'div', null, 'tree-sizer');
    const canvas = el(sizer, 'div', null, 'tree-canvas');
    canvas.style.width = model.w + 'px'; canvas.style.height = model.h + 'px';
    const svgNS = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(svgNS, 'svg');
    svg.setAttribute('width', model.w); svg.setAttribute('height', model.h);
    svg.setAttribute('aria-hidden', 'true');
    const defs = document.createElementNS(svgNS, 'defs');
    defs.innerHTML = '<marker id="sk-arrow" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M0,0 L10,5 L0,10 z" fill="#7d8f93"/></marker>';
    svg.append(defs);
    canvas.append(svg);
    // edge labels above the cards (a label near a short edge's end would hide under its card)
    const over = document.createElementNS(svgNS, 'svg');
    over.setAttribute('width', model.w); over.setAttribute('height', model.h);
    over.setAttribute('class', 'labels');
    (model.frames || []).forEach(fr => {
      const d = el(canvas, 'div', null, 'tree-frame');
      d.style.cssText = 'left:' + fr.x + 'px;top:' + fr.y + 'px;width:' + fr.w + 'px;height:' + fr.h + 'px';
      if (fr.label) el(d, 'span', fr.label);
    });
    (model.rows || []).forEach(r => {
      const l = el(canvas, 'div', r.label, 'row-label');
      l.style.top = (r.y + NH / 2 - 9) + 'px';
    });
    const at = new Map(model.nodes.map(n => [n.id, n]));
    const cards = new Map();
    model.nodes.forEach(p => {
      const n = p.key ? N[p.key] : null;
      const a = el(canvas, 'a', null, 'node k-' + (n ? n.k : 'group') + (p.key === selected ? ' sel' : '') + (p.cls ? ' ' + p.cls : ''));
      a.href = p.href || (p.key ? nodeHref(p.key) : home);
      a.style.left = p.x + 'px'; a.style.top = p.y + 'px';
      if (p.tag) { const t = el(a, 'span', null, 'tag' + (p.tag.p === 'est' ? ' est' : '')); t.textContent = p.tag.t; t.title = 'Needs ' + p.tag.t + (p.tag.n ? ' (source: ' + p.tag.n + ')' : ''); }
      if (p.key) icon(a, p.key, 32);
      else el(a, 'span', '*', 'sk-icon ph k-group').style.cssText = 'width:36px;height:36px;font-size:14px';
      el(a, 'span', n ? n.n : p.name, 'nm');
      el(a, 'span', p.meta || (n ? meta(n) : ''), 'meta');
      if (p.key) {
        a.setAttribute('aria-describedby', 'sk-tip');
        a.addEventListener('mouseenter', () => { showTip(a, p.key); light(p.id, true); });
        a.addEventListener('focus', () => { showTip(a, p.key); light(p.id, true); });
        a.addEventListener('mouseleave', () => { hideTip(); light(p.id, false); });
        a.addEventListener('blur', () => { hideTip(); light(p.id, false); });
      }
      cards.set(p.id, a);
    });
    const lines = [];
    model.edges.forEach(e => {
      const A = at.get(e.a), B = at.get(e.b);
      if (!A || !B) return;
      const ax = A.x + NW / 2, ay = A.y + NH / 2, bx = B.x + NW / 2, by = B.y + NH / 2;
      const dx = bx - ax, dy = by - ay;
      let d, sx, sy, tx, ty;
      if (e.via) {
        // round the cards: down from the box, along the lane at the window's left edge, then into the box below
        sx = ax; sy = A.y + NH; tx = bx; ty = B.y - 2;
        d = 'M' + sx + ',' + sy + e.via.map(p => ' L' + p[0] + ',' + p[1]).join('') + ' L' + tx + ',' + ty;
      } else if (e.trunk !== undefined) {
        // down the trunk at the left of the rows, then into the card: clear of the cards between
        sx = A.x; sy = ay; tx = B.x - 2; ty = by;
        d = 'M' + sx + ',' + sy + ' H' + e.trunk + ' V' + ty + ' H' + tx;
      } else if (Math.abs(dy) >= NH * 0.75) {
        // above / below: bottom edge to top edge
        const down = dy > 0;
        sx = ax; sy = down ? A.y + NH : A.y; tx = bx; ty = down ? B.y - 2 : B.y + NH + 2;
        const m = (sy + ty) / 2;
        d = 'M' + sx + ',' + sy + ' C' + sx + ',' + m + ' ' + tx + ',' + m + ' ' + tx + ',' + ty;
      } else {
        const right = dx > 0;
        sx = right ? A.x + NW : A.x; sy = ay; tx = right ? B.x - 2 : B.x + NW + 2; ty = by;
        const m = (sx + tx) / 2;
        d = 'M' + sx + ',' + sy + ' C' + m + ',' + sy + ' ' + m + ',' + ty + ' ' + tx + ',' + ty;
      }
      const path = document.createElementNS(svgNS, 'path');
      path.setAttribute('d', d);
      path.setAttribute('class', 'edge');
      path.setAttribute('marker-end', 'url(#sk-arrow)');
      svg.insertBefore(path, svg.firstChild.nextSibling);
      const edge = {a: e.a, b: e.b, path, label: null};
      if (e.c && e.label !== false) {
        const g = document.createElementNS(svgNS, 'g');
        g.setAttribute('class', 'elabel' + (e.c.p === 'est' ? ' est' : ''));
        const t = document.createElementNS(svgNS, 'text');
        const lv = /Lv \d+$/.exec(text(e.c));
        t.textContent = lv ? lv[0] : text(e.c);
        const title = document.createElementNS(svgNS, 'title');
        title.textContent = 'Needs ' + text(e.c) + (e.c.n ? ' (source: ' + e.c.n + ')' : '');
        g.append(title, t);
        over.append(g);
        // the label sits three quarters of the way, near the node that needs it (half way on a short edge)
        const len = path.getTotalLength(), pt = path.getPointAtLength(e.via ? Math.max(0, len - 18) : len * (len < 130 ? 0.5 : 0.72));
        const w = t.textContent.length * 5.8 + 8;
        const rect = document.createElementNS(svgNS, 'rect');
        rect.setAttribute('x', pt.x - w / 2); rect.setAttribute('y', pt.y - 8); rect.setAttribute('width', w); rect.setAttribute('height', 15); rect.setAttribute('rx', 7);
        g.insertBefore(rect, t);
        t.setAttribute('x', pt.x); t.setAttribute('y', pt.y + 3); t.setAttribute('text-anchor', 'middle');
        edge.label = g;
      }
      lines.push(edge);
    });
    canvas.append(over);
    function light(id, on) {
      lines.forEach(l => {
        if (l.a !== id && l.b !== id) return;
        l.path.classList.toggle('hl', on);
        if (l.label) l.label.classList.toggle('hl', on);
      });
    }
    // zoom: the canvas scales, the sizer keeps the scroll area right
    let z = 1;
    const label = el(null, 'span', '', 'zoom');
    function apply() {
      canvas.style.transform = 'scale(' + z + ')';
      sizer.style.width = Math.ceil(model.w * z) + 'px';
      sizer.style.height = Math.ceil(model.h * z) + 'px';
      label.textContent = Math.round(z * 100) + '%';
    }
    const fit = () => Math.max(0.45, Math.min(1, (view.clientWidth - 4) / model.w));
    const btn = (txt, title, f) => { const b = el(bar, 'button', txt); b.type = 'button'; b.title = title; b.setAttribute('aria-label', title); b.onclick = () => { f(); apply(); }; return b; };
    btn('−', 'Zoom out', () => { z = Math.max(0.4, Math.round((z - 0.15) * 100) / 100); });
    btn('+', 'Zoom in', () => { z = Math.min(1.8, Math.round((z + 0.15) * 100) / 100); });
    btn('Fit', 'Fit the width', () => { z = fit(); });
    btn('1:1', 'Actual size', () => { z = 1; });
    bar.append(label);
    if (model.note) { const n = el(bar, 'span', null, 'tree-note'); n.append(model.note); }
    requestAnimationFrame(() => {
      // a narrow screen starts zoomed out to fit, but not below a readable size (scroll or zoom in for the rest)
      // a wide screen starts with the whole window in view, like the in-game picture beside it
      const tall = Math.min(1, (view.clientHeight - 4) / model.h);
      z = view.clientWidth > 700 ? Math.max(0.5, Math.min(fit(), tall, 1)) : model.w > view.clientWidth ? Math.max(0.62, fit()) : 1;
      apply();
      const sel = selected && [...cards.values()].find(c => c.classList.contains('sel'));
      if (sel) {
        const r = sel.getBoundingClientRect(), v = view.getBoundingClientRect();
        view.scrollLeft += r.left - v.left - v.width / 2 + r.width / 2;
        view.scrollTop += r.top - v.top - v.height / 2 + r.height / 2;
        sel.scrollIntoView({block: 'nearest'});
      }
    });
    apply();
    return box;
  }

  // ---- the two kinds of layout
  const levelOf = k => Number(text(N[k].at)) || 1;
  // ---- tree models: the 0.70 windows' own layout, scaled up so each box can carry a card
  // A skill family is drawn as the Skill Tutor's Stunt page (0.70 type/userSkillTutor.xml, dlg/DlgSkillTutor.xml): the four rows
  // of skill boxes where the window has them, this skill picked, and its special skills in the four boxes under the divider,
  // in the order the tutor lists them. The game scrolls the skill rows above the divider; here they are unrolled, so the
  // special-skill row sits below the last one. The Title tab has no ladder to draw: the five titles get a row of their own.
  function skillModel(f) {
    const T = S.tutor, key = f.skill, sk = N[key];
    if (!T) return null;
    const SC = 2.0, pad = 14, top = T.view[0], lane = 12;
    const box = (x, y, size) => ({x: pad + (x + size / 2) * SC - NW / 2, y: pad + (y - top) * SC + 6});
    const gridBottom = Math.max(...T.skills.map(s => s[2])) + T.box;          // the last skill row, unrolled
    const slotY = gridBottom + (T.slots[0][1] - T.view[1]);                   // as far under it as the game's row is under the divider
    const nodes = [], edges = [], frames = [];
    const gapBelow = p => p.y + NH + (74 * SC - NH) / 2;   // half way to the next skill row
    const famOf = k => S.families.find(x => x.kind === 'skill' && x.skill === k);
    T.skills.forEach(([k, x, y]) => {
      if (!N[k]) return;
      const p = box(x, y, T.box), mine = k === key, fam = famOf(k);
      nodes.push(Object.assign(p, {id: k, key: k, cls: mine ? 'picked' : 'dim', href: mine ? nodeHref(k) : fam ? familyHref(fam.id) : nodeHref(k),
        meta: mine ? (text(sk.price) === 'Every captain has it' ? 'Every captain' : 'Lesson') : 'Other skill'}));
    });
    const wid = pad * 2 + (T.w - 24) * SC;
    frames.push({x: 4, y: 2, w: wid - 8, h: (gridBottom - top) * SC + 26, label: 'Skill Tutor · skill rows (they scroll above the divider in the game)'});
    // what the lesson needs, and which lessons need this skill, between the boxes
    (sk.req || []).forEach(r => {
      if (r.k === '*') { const me = nodes.find(n => n.id === key); if (me) me.tag = r.c; }
      else edges.push({a: r.k, b: key, c: r.c});
    });
    Object.keys(N).filter(k => N[k].k === 'skill' && k !== key && (N[k].req || []).some(r => r.k === key)).forEach(k => {
      edges.push({a: key, b: k, c: N[k].req.find(r => r.k === key).c});
    });
    // the special skills in the tutor's boxes
    const order = (f.stunts && f.stunts.length ? f.stunts : f.nodes.filter(k => N[k].k === 'active' || N[k].k === 'passive'));
    order.forEach((k, i) => {
      const s = T.slots[i];
      if (!s || !N[k]) return;
      const p = box(s[0], slotY, T.slot);
      nodes.push(Object.assign(p, {id: k, key: k}));
    });
    const sy = pad + (slotY - top) * SC + 6;
    const me = nodes.find(n => n.id === key), down = gapBelow(me);
    const via = (x, y) => [[me.x + NW / 2, down], [lane, down], [lane, y], [x, y]];
    order.forEach((k, i) => { const p = nodes.find(n => n.id === k); if (p) edges.push({a: key, b: k, c: N[k].req[0].c, via: via(p.x + NW / 2, sy - 14)}); });
    const sx0 = pad + T.slots[0][0] * SC - 10, sx1 = pad + (T.slots[T.slots.length - 1][0] + T.slot) * SC + 10;
    frames.push({x: Math.min(sx0, pad + 4), y: sy - 40, w: Math.max(sx1, wid - 8) - Math.min(sx0, pad + 4), h: NH + 50, label: 'Special skills of the picked skill (boxes 1-4, in the order the tutor lists them)'});
    // titles: no layout in the game (the Title tab names the next one only)
    const titles = f.nodes.filter(k => N[k].k === 'title');
    let h = sy + NH + 20;
    if (titles.length) {
      const ty = sy + NH + 80, step = (wid - pad * 2 - NW) / Math.max(1, titles.length - 1);
      titles.forEach((k, i) => {
        nodes.push({id: k, key: k, x: pad + i * step, y: ty});
        const r = N[k].req[0];
        edges.push(r.k === key ? {a: r.k, b: k, c: r.c, via: via(pad + i * step + NW / 2, ty - 14)} : {a: r.k, b: k, c: r.c});
      });
      frames.push({x: 4, y: ty - 40, w: wid - 8, h: NH + 50, label: 'Titles (Title tab, applied for in order; not a window layout in the game)'});
      h = ty + NH + 20;
    }
    return {title: f.name + ' tree', w: wid, h, nodes, edges, frames,
      note: 'Laid out as the 0.70 Skill Tutor (Stunt page).'};
  }

  // A route page is drawn where the 0.70 route window has its buttons (dlg*SkillRoute.xml left / top, one scale both ways).
  function routeModel(f, pg) {
    const SC = 2.0, pad = 10, B = 36;
    const cells = pg.nodes, inPage = new Set(cells.map(c => c[0]));
    // a skill level a stunt needs is a tag on its card; a stunt of another page gets a card above the window
    const outside = [];
    cells.forEach(c => (N[c[0]].req || []).forEach(r => { if (!inPage.has(r.k) && N[r.k] && N[r.k].k !== 'skill' && !outside.includes(r.k)) outside.push(r.k); }));
    const top = outside.length ? NH + 56 : 0;
    const maxX = Math.max(...cells.map(c => c[1])), maxY = Math.max(...cells.map(c => c[2]));
    const w = pad * 2 + (maxX + B + 24) * SC;
    const nodes = cells.map(c => ({id: c[0], key: c[0], x: pad + (c[1] + B / 2) * SC - NW / 2, y: top + pad + c[2] * SC,
      tag: ((N[c[0]].req || []).find(r => N[r.k] && N[r.k].k === 'skill') || {}).c}));
    outside.forEach((k, i) => nodes.push({id: k, key: k, x: w / 2 - (outside.length * (NW + 16)) / 2 + i * (NW + 16), y: 26, meta: 'Other page'}));
    const edges = [];
    cells.forEach(c => (N[c[0]].req || []).forEach(r => { if (!N[r.k] || N[r.k].k !== 'skill') edges.push({a: r.k, b: c[0], c: r.c}); }));
    const h = top + pad * 2 + (maxY + B) * SC + NH - B * SC + 30;
    const frames = [{x: 4, y: top + 2, w: w - 8, h: h - top - 6, label: '0.70 route window · ' + pg.name + ' page'}];
    if (outside.length) frames.push({x: 4, y: 2, w: w - 8, h: NH + 40, label: 'Needed from another page (not drawn in the game window)'});
    return {title: f.name + ' ' + pg.name.toLowerCase() + ' tree', w, h, nodes, edges, frames,
      note: 'Placed as in the 0.70 route window.'};
  }

  // ---- the in-game window the tree is drawn after
  function gameShot(parent, key, caption) {
    const pic = key && images[key];
    if (!pic || !pic.s) return;
    const fig = el(parent, 'figure', null, 'sk-game');
    const a = el(fig, 'a'); a.href = 'items/s/' + pic.s + '.webp';
    const im = el(a, 'img'); im.src = 'items/s/' + pic.s + '.webp'; im.alt = caption; im.loading = 'lazy';
    el(fig, 'figcaption', caption);
  }

  // ---- compact table of a family (or one page of a route family)
  function compact(parent, keys) {
    const wrap = el(parent, 'div', null, 'scroll-inline sk-compact');
    const t = el(wrap, 'table', null, 'sk-table');
    const head = el(el(t, 'thead'), 'tr');
    ['', 'Name', 'Kind', 'Needs', 'SP', 'Cooldown', 'Max'].forEach(h => el(head, 'th', h));
    const body = el(t, 'tbody');
    keys.forEach(k => {
      const n = N[k], tr = el(body, 'tr');
      icon(el(tr, 'td', null, 'pic'), k, 28);
      link(el(tr, 'td'), nodeHref(k), n.n);
      el(tr, 'td', {active: 'Active', 'route-active': 'Active', passive: 'Passive', 'route-passive': 'Passive'}[n.k] || KIND[n.k] || '');
      const need = el(tr, 'td');
      (n.req || []).forEach((r, i) => { if (i) need.append(', '); fill(need, Object.assign({}, r.c, {h: undefined})); });
      if (!(n.req || []).length) need.append('—');
      if (n.k === 'title') fill(el(tr, 'td', null, 'number'), n.price); else fill(el(tr, 'td', null, 'number'), n.sp);
      fill(el(tr, 'td'), n.cd);
      el(tr, 'td', n.k === 'skill' || n.k === 'title' ? '' : String(n.max), 'number');
    });
    return wrap;
  }

  // ---- pages
  const pg = $('#page');
  function open(navHref) {
    document.body.classList.add('paged', 'skill-paged');
    pg.hidden = false;
    pg.replaceChildren();
    hideTip();
    window.scrollTo(0, 0);
    document.querySelectorAll('nav a').forEach(a => { if (a.getAttribute('href') === navHref) a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current'); });
  }
  function heading(title, caption) { $('h2').textContent = title; $('#caption').textContent = caption || ''; }
  function legend(parent) {
    const p = el(parent, 'p', null, 'legend');
    el(p, 'span', 'Sources: ');
    Object.keys(window.VOYAGE_SOURCES || {}).forEach(k => {
      const item = el(p, 'span', null, 'legend-item');
      window.VOYAGE_MARK(item, {p: k});
      item.append(' ' + window.VOYAGE_SOURCES[k].name);
      p.append(' ');   // a place to wrap on a narrow screen
    });
    p.append(' · ');
    link(p, '#Sources', 'What the markers mean');
  }
  function counts(f) {
    if (f.kind === 'skill') {
      const ns = f.nodes.map(k => N[k]);
      const st = ns.filter(n => n.k === 'active' || n.k === 'passive');
      const parts = [st.length + ' special skill' + (st.length === 1 ? '' : 's')];
      const late = st.filter(n => levelOf(f.nodes[ns.indexOf(n)]) > 1).map(n => Number(text(n.at)));
      if (late.length) parts.push('one at Lv ' + Math.min(...late));
      const titles = ns.filter(n => n.k === 'title').length;
      if (titles) parts.push(titles + ' titles');
      return parts.join(' · ');
    }
    return f.pages.map(p => p.nodes.length + ' ' + p.name.toLowerCase()).join(' · ');
  }

  function landing() {
    open(home);
    heading('Skills & Stunts', 'Every skill, its special skills (stunts) and titles, and the stunts of the five development routes. Pick a family for its tree and table, or a stunt for its page.');
    legend(pg);
    const how = el(pg, 'ul', null, 'sk-how');
    el(how, 'li', 'Skills rise as you use them. Skill Tutors in the ports teach new skills and promote a skill at level 31 for levels 32-100.');
    el(how, 'li', 'Special skills are bought at a Skill Tutor with silver and stunt points; each level needs a higher skill level.');
    el(how, 'li', 'Titles are applied for at a Skill Tutor at skill levels 11, 31, 51, 71 and 91, in order.');
    el(how, 'li', 'Route stunts and knowledge are learned in the route window of your development route, with the points your profession level brings.');
    // quick search over every node
    const search = el(pg, 'label', 'Find a skill or stunt', 'quest-search sk-search');
    const input = el(search, 'input');
    input.type = 'search'; input.placeholder = 'Name, e.g. Stab, Fusillade, Tailor'; input.autocomplete = 'off';
    const found = el(pg, 'div', null, 'sk-found');
    input.oninput = () => {
      found.replaceChildren();
      const words = input.value.toLowerCase().trim().split(/\s+/).filter(Boolean);
      if (!words.length) return;
      const hits = Object.keys(N).filter(k => words.every(w => (N[k].n + ' ' + k + ' ' + (KIND[N[k].k] || '')).toLowerCase().includes(w))).slice(0, 40);
      if (!hits.length) { el(found, 'p', 'No skill, stunt or title matches.', 'muted'); return; }
      hits.forEach(k => {
        const a = link(found, nodeHref(k), null, 'chip');
        icon(a, k, 24);
        el(a, 'span', N[k].n);
        el(a, 'small', N[k].k === 'title' ? 'Title · ' + (families.get(N[k].f[0]) || {}).name : KIND[N[k].k]);
      });
    };
    S.groups.forEach(g => {
      const list = S.families.filter(f => f.group === g);
      if (!list.length) return;
      el(pg, 'h3', g);
      const cards = el(pg, 'div', null, 'cards');
      list.forEach(f => {
        const card = link(cards, familyHref(f.id), null, 'card');
        if (f.icon) icon(card, f.icon, 48); else el(card, 'span', '', 'sk-icon ph');
        const b = el(card, 'span', null, 'card-title');
        el(b, 'b', f.name);
        if (f.sub) el(b, 'small', f.sub);
        el(card, 'span', counts(f), 'count');
        // what is in it: the special skills by name; for a route, its points at the top profession level
        if (f.kind === 'skill') {
          el(card, 'span', f.nodes.filter(k => N[k].k === 'active' || N[k].k === 'passive').map(k => N[k].n).join(', '), 'blurb');
          card.title = f.blurb;
        } else {
          const pts = f.pages.filter(p => text(p.points) !== '').map(p => p.points.t + ' ' + p.pool.toLowerCase()).concat(f.make ? [f.make.t + ' production'] : []);
          el(card, 'span', pts.length ? 'Route points at profession level 120: ' + pts.join(', ') + '.' : f.blurb, 'blurb');
        }
      });
    });
    const more = el(pg, 'p', null, 'sk-more');
    link(more, '#Skills/all', 'All skills and stunts in one table');
    more.append(' · ');
    link(more, '#' + encodeURIComponent('Skill Tutors'), 'Skill Tutors and the stunt levels each teaches');
    more.append(' · ');
    link(more, '#' + encodeURIComponent('Skill XP'), 'Skill XP');
  }

  function familyPage(id, pageName, selected) {
    const f = families.get(id);
    if (!f) return landing();
    open(home);
    heading(f.name, f.kind === 'skill' ? 'Skill tree · ' + counts(f) + '. Select a node for its page; hover it for SP, cooldown and effect.'
      : (f.sub ? f.sub + ' · ' : '') + 'Development route tree. Select a node for its page; hover it for SP, cooldown and effect.');
    const crumbs = el(pg, 'p', null, 'crumbs');
    link(crumbs, home, '← Skills & Stunts');
    crumbs.append(' · ' + f.group);
    legend(pg);
    const facts = el(pg, 'dl', null, 'facts sk-facts');
    const fact = (label, v) => { if (text(v) === '') return; el(facts, 'dt', label); fill(el(facts, 'dd'), v); };
    let keys, model;
    if (f.kind === 'skill') {
      const sk = N[f.skill];
      fact('Skill', {t: sk.n, h: nodeHref(f.skill)});
      fact('Lesson', sk.price);
      (sk.req || []).forEach(r => fact('Lesson needs', r.c));
      if (sk.x) { fact('Levels', '1-' + sk.x.phase1 + ', then ' + (sk.x.phase1 + 1) + '-' + sk.x.phase2 + ' once promoted at a Skill Tutor (at most ' + sk.x.promoted + ' skills)'); fact('Stunt points', sk.x.points); }
      keys = f.nodes;
      model = skillModel(f);
    } else {
      const page = f.pages.find(p => p.name.toLowerCase() === (pageName || '').toLowerCase()) || f.pages[0];
      if (f.pages.length > 1) {
        const tabs = el(pg, 'p', null, 'cats sk-tabs');
        tabs.setAttribute('role', 'navigation');
        f.pages.forEach(p => { const a = link(tabs, familyHref(id, p.name), p.name + ' (' + p.nodes.length + ')'); if (p === page) a.setAttribute('aria-current', 'true'); });
      }
      if (f.sub && f.route) fact('Profession', f.sub);
      f.pages.forEach(p => fact(p.name + ' points', text(p.points) === '' ? '' : Object.assign({}, p.points, {t: p.points.t + ' at profession level 120'})));
      if (f.make) fact('Production points', Object.assign({}, f.make, {t: f.make.t + ' at profession level 120'}));
      fact('Learned', f.route ? 'Choose this route at a Skill Tutor (Development routes and special skills), then spend points in its route window: one point a level.' : 'In the third page of any route window, with production points.');
      if (f.src) fact('Layout', f.src);
      keys = page.nodes.map(c => c[0]);
      model = routeModel(f, page);
      if (f.route) {
        const others = el(pg, 'p', null, 'cats sk-routes');
        el(others, 'span', 'Other routes: ', 'muted');
        S.families.filter(x => x.kind === 'route' && x.id !== id).forEach(x => link(others, familyHref(x.id, page.name), x.name));
      }
    }
    const grid = el(pg, 'div', null, 'family');
    tree(grid, model, selected);
    const side = el(grid, 'section', null, 'family-table');
    el(side, 'h3', 'In the game');
    if (f.kind === 'skill') gameShot(side, f.win, 'Skill Tutor, Stunt page, ' + f.name + ' picked: an in-game screenshot of the window the tree follows.');
    else { const page = f.pages.find(p => p.name.toLowerCase() === (pageName || '').toLowerCase()) || f.pages[0]; gameShot(side, page.win, (f.route ? f.name + ' route window' : 'Route window') + ', ' + page.name + ' page: an in-game screenshot of the window the tree follows.'); }
    el(side, 'h3', 'At a glance');
    compact(side, keys);
  }

  function nodePage(key) {
    const n = N[key];
    if (!n) return false;
    open(home);
    const fam = n.f.map(id => families.get(id)).filter(Boolean);
    heading(n.n, (KIND[n.k] || n.k) + (fam.length ? ' · ' + fam.map(f => f.name).join(', ') : ''));
    const crumbs = el(pg, 'p', null, 'crumbs');
    link(crumbs, home, '← Skills & Stunts');
    fam.forEach(f => { crumbs.append(' · '); link(crumbs, familyHref(f.id, n.pool === 'Sea' ? 'Sea combat' : n.pool === 'Land' ? 'Land combat' : '', key), f.name + ' tree'); });
    legend(pg);
    const head = el(pg, 'div', null, 'sk-head');
    const fig = el(head, 'figure');
    icon(fig, key, 88, 'big');
    el(fig, 'figcaption', images['skill:' + key] ? 'In-game icon' : 'No in-game capture yet');
    const facts = el(head, 'dl', null, 'facts');
    const fact = (label, v) => { if (v === undefined || v === null || text(v) === '') return; el(facts, 'dt', label); fill(el(facts, 'dd'), v); };
    fact('Kind', KIND[n.k] || n.k);
    if (n.k === 'skill') {
      fact('Lesson', n.price);
      (n.req || []).forEach((r, i) => fact(i ? '' : 'Lesson needs', r.c));
      if (n.x) { fact('Levels', '1-' + n.x.phase1 + ', then ' + (n.x.phase1 + 1) + '-' + n.x.phase2 + ' once promoted at a Skill Tutor'); fact('Stunt points', n.x.points); }
    } else {
      (n.req || []).forEach((r, i) => fact(i ? '' : 'Needs', r.c));
      fact('SP', n.sp);
      fact('Cooldown', n.cd);
      fact('Highest level', n.max);
      fact(n.pool ? 'Learned with' : 'Price', n.price);
      if (n.voc) {
        const dt = el(facts, 'dt', 'Routes'), dd = el(facts, 'dd');
        n.voc.forEach((r, i) => { if (i) dd.append(', '); link(dd, familyHref(r, n.pool === 'Sea' ? 'Sea combat' : 'Land combat', key), routes.get(r) || r); });
        void dt;
      }
    }
    if (text(n.d) !== '') { el(pg, 'h3', 'Description'); fill(el(pg, 'p', null, 'sk-desc'), n.d); }
    // what each level does
    if (n.lv && n.lv.rows) {
      el(pg, 'h3', 'Every level');
      const wrap = el(pg, 'div', null, 'scroll-inline');
      const t = el(wrap, 'table', null, 'sk-table');
      const hr = el(el(t, 'thead'), 'tr');
      el(hr, 'th', 'Level');
      const th1 = el(hr, 'th', (families.get(n.f[0]) || {}).name || 'Skill');
      th1.append(' level'); window.VOYAGE_MARK(th1, n.lv.gate);
      const th2 = el(hr, 'th', 'Effect'); window.VOYAGE_MARK(th2, n.lv.src);
      const body = el(t, 'tbody');
      n.lv.rows.forEach((r, i) => { const tr = el(body, 'tr'); el(tr, 'td', String(i + 1), 'number'); el(tr, 'td', String(r[0]), 'number'); el(tr, 'td', r[1]); });
    } else if (n.lv && text(n.lv) !== '') {
      el(pg, 'h3', 'Every level');
      fill(el(pg, 'p', null, 'sk-levels'), n.lv);
    }
    if (n.k === 'skill') {
      const fid = n.f[0], f = families.get(fid);
      const stunts = f ? f.nodes.filter(k => N[k].k === 'active' || N[k].k === 'passive') : [];
      if (stunts.length) {
        el(pg, 'h3', 'Special skills (' + stunts.length + ')');
        const box = el(pg, 'div', null, 'chips');
        stunts.forEach(k => { const a = link(box, nodeHref(k), null, 'chip'); icon(a, k, 28); el(a, 'span', N[k].n); el(a, 'small', 'from Lv ' + levelOf(k) + ' · ' + (spText(N[k]) || '')); });
      }
      const titles = f ? f.nodes.filter(k => N[k].k === 'title') : [];
      if (titles.length) {
        el(pg, 'h3', 'Titles');
        const wrap = el(pg, 'div', null, 'scroll-inline');
        const t = el(wrap, 'table', null, 'sk-table');
        const hr = el(el(t, 'thead'), 'tr');
        ['Title', 'Skill level', 'Fee', 'Reputation'].forEach(h => el(hr, 'th', h));
        const body = el(t, 'tbody');
        titles.forEach(k => { const tr = el(body, 'tr'); el(tr, 'td', N[k].n); fill(el(tr, 'td', null, 'number'), N[k].at); fill(el(tr, 'td', null, 'number'), N[k].price); el(tr, 'td', '+' + N[k].x.rep.toLocaleString('en'), 'number'); });
        el(pg, 'p', 'Apply for them in order at a Skill Tutor (Title tab) once the skill reaches the level.', 'muted');
      }
    }
    const next = (unlocks.get(key) || []).filter(u => N[u.k] && N[u.k].k !== 'title' && !(n.k === 'skill' && (N[u.k].k === 'active' || N[u.k].k === 'passive')));
    if (next.length) {
      el(pg, 'h3', 'Opens the way to');
      const box = el(pg, 'div', null, 'chips');
      next.forEach(u => { const a = link(box, nodeHref(u.k), null, 'chip'); icon(a, u.k, 28); el(a, 'span', N[u.k].n); el(a, 'small', 'at Lv ' + u.lv + ' · ' + KIND[N[u.k].k]); });
    }
    if (n.k !== 'skill' && fam.length) {
      el(pg, 'h3', 'In the trees');
      const p = el(pg, 'p');
      fam.forEach((f, i) => { if (i) p.append(' · '); link(p, familyHref(f.id, n.pool === 'Sea' ? 'Sea combat' : n.pool === 'Land' ? 'Land combat' : '', key), f.name); });
    }
    if (n.k === 'active' || n.k === 'passive') {
      el(pg, 'p', 'Skill Tutors teach special-skill levels up to their own limit (3 to 10, see the Skill Tutors table); each level costs silver and a stunt point.', 'muted');
    }
    link(el(pg, 'p', null, 'back'), home, '← Skills & Stunts');
    return true;
  }

  function fullTable() {
    if (!table || typeof draw !== 'function') return false;
    section = table;   // wiki.js's table view
    document.querySelectorAll('nav a').forEach(a => { if (a.getAttribute('href') === home) a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current'); });
    heading(table.title, table.caption);
    const crumbs = $('#sk-crumbs') || el(null, 'p', null, 'crumbs');
    crumbs.id = 'sk-crumbs';
    crumbs.replaceChildren();
    link(crumbs, home, '← Skills & Stunts by family');
    $('.top').after(crumbs);
    crumbs.hidden = false;
    input.value = ''; page = 0; order = -1; direction = 1;
    $('.scroll').scrollLeft = 0;
    draw();
    return true;
  }

  function leave() {
    const c = $('#sk-crumbs');
    if (c) c.hidden = true;
    hideTip();
    if (!document.body.classList.contains('skill-paged')) return;
    document.body.classList.remove('skill-paged', 'paged');
    pg.hidden = true;
    pg.replaceChildren();
  }
  const previous = window.VOYAGE_ROUTE;
  window.VOYAGE_ROUTE = function (hash) {
    const node = /^#skill\/(.+)$/.exec(hash);
    const fam = /^#Skills\/([^/?]+)(?:\/([^?]+))?(?:\?(.+))?$/.exec(hash);
    if (!node && !fam && hash !== home) { leave(); return previous ? previous(hash) : false; }
    leave();
    if (previous) previous('#');   // closes the other pages
    if (node) return nodePage(decodeURIComponent(node[1])) || (landing(), true);
    if (fam && fam[1] === 'all') { return fullTable(); }
    if (fam) { familyPage(decodeURIComponent(fam[1]), fam[2] ? decodeURIComponent(fam[2]) : '', fam[3] ? decodeURIComponent(fam[3]) : ''); return true; }
    landing();
    return true;
  };
  if (/^#(Skills|skill\/)/.test(location.hash)) window.VOYAGE_ROUTE(location.hash);
})();
