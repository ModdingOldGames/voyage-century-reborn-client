'use strict';
// Guides (data.js: guides, guideLinks; Export/Guides.cs): the server's player guides (docs/guides/*.md).
// - #Guides: every guide by category, with a search over titles and text;
// - #guide/<id>: one guide, its markdown drawn here (headings, paragraphs, lists, pipe tables, notes, code, in-game
//   screenshots from guide-shots.js), its cross links [[kind:id|label]] resolved by Export into handbook pages.
(function () {
  const V = window.VOYAGE;
  if (!V || !V.guides || !V.guides.length) return;
  const $ = s => document.querySelector(s);
  const links = V.guideLinks || {};
  const byId = new Map(V.guides.map(g => [g.id, g]));
  const fill = (parent, v) => window.VOYAGE_FILL ? window.VOYAGE_FILL(parent, v) : (parent.append(String(v && typeof v === 'object' ? v.t : v)), parent);
  function el(parent, name, text, cls) {
    const c = document.createElement(name);
    if (text !== undefined && text !== null) c.textContent = text;
    if (cls) c.className = cls;
    if (parent) parent.append(c);
    return c;
  }
  function slug(s) { return s.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, ''); }

  // ---- inline markdown: `code`, **bold**, *italic*, [[kind:id|label]], [text](url)
  const inlinePattern = /(`[^`]+`)|(\*\*[^*]+\*\*)|(\*[^*\s][^*]*\*)|(\[\[[a-z]+:[^\]|]+(?:\|[^\]]*)?\]\])|(\[[^\]]+\]\((?:https?:\/\/|#)[^)\s]+\))/;
  function inline(parent, text) {
    while (text.length) {
      const m = inlinePattern.exec(text);
      if (!m) { parent.append(text); return; }
      if (m.index) parent.append(text.slice(0, m.index));
      const t = m[0];
      if (m[1]) el(parent, 'code', t.slice(1, -1));
      else if (m[2]) inline(el(parent, 'strong'), t.slice(2, -2));
      else if (m[3]) inline(el(parent, 'em'), t.slice(1, -1));
      else if (m[4]) {
        const body = t.slice(2, -2), at = body.indexOf('|');
        const key = at < 0 ? body.trim() : body.slice(0, at).trim() + '|' + body.slice(at + 1);
        const cell = links[key] || links[body.trim()];
        if (cell) fill(parent, cell);
        else parent.append(at < 0 ? body.slice(body.indexOf(':') + 1) : body.slice(at + 1));
      } else {
        const mm = /^\[([^\]]+)\]\(([^)\s]+)\)$/.exec(t);
        const a = el(parent, 'a'); a.href = mm[2];
        if (/^https?:/.test(mm[2])) { a.target = '_blank'; a.rel = 'noopener noreferrer'; }
        inline(a, mm[1]);
      }
      text = text.slice(m.index + t.length);
    }
  }

  // ---- blocks
  function cells(line) {
    let s = line.trim();
    if (s.startsWith('|')) s = s.slice(1);
    if (s.endsWith('|') && !s.endsWith('\\|')) s = s.slice(0, -1);
    const cells = []; let cur = '', depth = 0;
    for (let i = 0; i < s.length; i++) {
      const ch = s[i];
      if (ch === '\\' && s[i + 1] === '|') { cur += '|'; i++; continue; }
      if (ch === '[' && s[i + 1] === '[') depth++;
      if (ch === ']' && s[i + 1] === ']' && depth > 0) depth--;
      if (ch === '|' && depth === 0) { cells.push(cur.trim()); cur = ''; continue; }
      cur += ch;
    }
    cells.push(cur.trim());
    return cells;
  }
  function table(parent, rows) {
    const wrap = el(parent, 'div', null, 'scroll-inline');
    const t = el(wrap, 'table', null, 'guide-table');
    const head = el(el(t, 'thead'), 'tr');
    cells(rows[0]).forEach(c => inline(el(head, 'th'), c));
    const body = el(t, 'tbody');
    rows.slice(2).forEach(r => {
      const tr = el(body, 'tr');
      cells(r).forEach(c => { const td = el(tr, 'td'); inline(td, c); if (/^[-+]?[\d,.]+ ?%?$/.test(c)) td.className = 'number'; });
    });
  }
  function shot(parent, caption, name) {
    const s = (window.VOYAGE_GUIDE_SHOTS || {})[name];
    if (!s) return;                                    // not captured for this release
    const f = el(parent, 'figure', null, 'guide-shot');
    const a = el(f, 'a'); a.href = s.f;
    const img = el(a, 'img'); img.src = s.f; img.alt = caption; img.loading = 'lazy';
    if (s.w) { img.width = s.w; img.height = s.h; }
    el(f, 'figcaption', caption);
  }
  function render(parent, markdown, toc) {
    const lines = markdown.replace(/\r\n/g, '\n').split('\n');
    let i = 0;
    const isList = l => /^\s*([-*]|\d+\.)\s+/.test(l);
    while (i < lines.length) {
      const line = lines[i];
      if (!line.trim()) { i++; continue; }
      let m;
      if (line.startsWith('```')) {
        const code = []; i++;
        while (i < lines.length && !lines[i].startsWith('```')) code.push(lines[i++]);
        i++; el(parent, 'pre', code.join('\n')); continue;
      }
      if ((m = /^(#{1,4})\s+(.*)$/.exec(line))) {
        const level = m[1].length, h = el(parent, level <= 2 ? 'h3' : level === 3 ? 'h4' : 'h5');
        inline(h, m[2]); h.id = 'g-' + slug(m[2]);
        if (level <= 2 && toc) toc.push([m[2].replace(/\*|`|\[\[[^|\]]*\||\]\]/g, ''), h.id]);
        i++; continue;
      }
      if ((m = /^!\[([^\]]*)\]\(shot:([^)]+)\)\s*$/.exec(line.trim()))) { shot(parent, m[1], m[2]); i++; continue; }
      if (line.trim().startsWith('|') && i + 1 < lines.length && /^\s*\|?\s*:?-{3,}/.test(lines[i + 1])) {
        const rows = [];
        while (i < lines.length && lines[i].trim().startsWith('|')) rows.push(lines[i++]);
        table(parent, rows); continue;
      }
      if (line.startsWith('>')) {
        const quote = [];
        while (i < lines.length && lines[i].startsWith('>')) quote.push(lines[i++].replace(/^>\s?/, ''));
        render(el(parent, 'blockquote', null, 'guide-note'), quote.join('\n'));
        continue;
      }
      if (isList(line)) {
        const stack = [];
        while (i < lines.length && (isList(lines[i]) || (/^\s{2,}\S/.test(lines[i]) && stack.length))) {
          const l = lines[i++];
          const lm = /^(\s*)([-*]|\d+\.)\s+(.*)$/.exec(l);
          if (!lm) { const last = stack[stack.length - 1].list.lastChild; last.append(' '); inline(last, l.trim()); continue; }
          const depth = lm[1].length;
          while (stack.length && stack[stack.length - 1].depth > depth) stack.pop();
          if (!stack.length || stack[stack.length - 1].depth < depth) {
            const host = stack.length ? stack[stack.length - 1].list.lastChild : parent;
            stack.push({depth, list: el(host, /\d/.test(lm[2]) ? 'ol' : 'ul')});
          }
          inline(el(stack[stack.length - 1].list, 'li'), lm[3]);
        }
        continue;
      }
      const para = [];
      while (i < lines.length && lines[i].trim() && !/^(#{1,4}\s|```|>|\s*\|)/.test(lines[i]) && !isList(lines[i]) && !/^!\[/.test(lines[i].trim())) para.push(lines[i++].trim());
      if (!para.length) { inline(el(parent, 'p'), line); i++; continue; }
      inline(el(parent, 'p'), para.join(' '));
    }
  }

  // ---- pages
  function current() {
    document.querySelectorAll('nav a').forEach(a => { if (a.getAttribute('href') === '#Guides') a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current'); });
  }
  function open() {
    const page = $('#page');
    document.body.classList.add('paged', 'guide-paged');
    page.hidden = false; page.replaceChildren(); window.scrollTo(0, 0); current();
    return page;
  }
  function categories() {
    const out = [];
    V.guides.forEach(g => { let c = out.find(x => x.name === g.category); if (!c) out.push(c = {name: g.category, guides: []}); c.guides.push(g); });
    return out;
  }
  function index(filter) {
    const page = open();
    $('h2').textContent = 'Guides';
    $('#caption').textContent = 'How Reborn plays, topic by topic: what to do, the rules the server follows and the numbers behind them. Tables come straight from the release server, screenshots are in-game captures.';
    const bar = el(page, 'label', 'Search guides', 'quest-search');
    const input = el(bar, 'input'); input.type = 'search'; input.placeholder = 'Topic, mechanic or word'; input.autocomplete = 'off'; input.value = filter || '';
    const body = el(page, 'div');
    function draw() {
      body.replaceChildren();
      const words = input.value.toLowerCase().trim().split(/\s+/).filter(Boolean);
      categories().forEach(c => {
        const shown = c.guides.filter(g => { const t = (g.title + ' ' + g.summary + ' ' + g.body).toLowerCase(); return words.every(w => t.includes(w)); });
        if (!shown.length) return;
        el(body, 'h3', c.name);
        const grid = el(body, 'div', null, 'guide-cards');
        shown.forEach(g => {
          const a = el(grid, 'a', null, 'guide-card'); a.href = '#guide/' + g.id;
          el(a, 'strong', g.title);
          if (g.summary) el(a, 'span', g.summary);
        });
      });
      if (!body.childElementCount) el(body, 'p', 'No guide matches. Try a shorter search.', 'muted');
    }
    input.oninput = draw; draw();
  }
  function guide(id) {
    const g = byId.get(id), page = open();
    if (!g) { $('h2').textContent = 'Guide not found'; $('#caption').textContent = ''; const p = el(page, 'p', null, 'back'); const a = el(p, 'a', '← All guides'); a.href = '#Guides'; return; }
    $('h2').textContent = g.title;
    $('#caption').textContent = g.category + (g.summary ? ' · ' + g.summary : '');
    const toc = [], article = el(null, 'div', null, 'guide-body');
    // the page heading already shows the title: drop a leading "# Title" line
    render(article, g.body.replace(/^#\s+[^\n]*\n/, ''), toc);
    if (toc.length > 2) {
      const nav = el(page, 'div', null, 'toc guide-toc'); nav.setAttribute('role', 'navigation'); nav.setAttribute('aria-label', 'On this page');
      toc.forEach(([text, anchor]) => { const a = el(nav, 'a', text); a.href = '#guide/' + id; a.onclick = e => { e.preventDefault(); document.getElementById(anchor).scrollIntoView(); }; });
    }
    page.append(article);
    if (g.related && g.related.length) {
      el(page, 'h3', 'Related');
      const ul = el(page, 'ul', null, 'guide-related');
      g.related.forEach(r => fill(el(ul, 'li'), r));
    }
    const at = V.guides.indexOf(g), foot = el(page, 'p', null, 'back guide-pager');
    const back = el(foot, 'a', '← All guides'); back.href = '#Guides';
    if (at > 0) { foot.append(' · '); const a = el(foot, 'a', '‹ ' + V.guides[at - 1].title); a.href = '#guide/' + V.guides[at - 1].id; }
    if (at < V.guides.length - 1) { foot.append(' · '); const a = el(foot, 'a', V.guides[at + 1].title + ' ›'); a.href = '#guide/' + V.guides[at + 1].id; }
  }
  function leave() {
    if (!document.body.classList.contains('guide-paged')) return;
    document.body.classList.remove('guide-paged', 'paged');
    const page = $('#page');
    if (page) { page.hidden = true; page.replaceChildren(); }
  }
  const previous = window.VOYAGE_ROUTE;
  window.VOYAGE_ROUTE = function (hash) {
    const m = /^#guide\/(.+)$/.exec(hash), list = /^#Guides(?:\?q=(.*))?$/.exec(hash);
    if (!m && !list) { leave(); return previous ? previous(hash) : false; }
    if (previous) previous('#');   // closes the other pages
    if (m) guide(decodeURIComponent(m[1])); else index(list[1] ? decodeURIComponent(list[1]) : '');
    return true;
  };
  const nav = $('nav');
  const link = document.createElement('a');
  link.textContent = 'Guides'; link.href = '#Guides';
  nav.prepend(link);
  if (/^#(Guides|guide\/)/.test(location.hash)) window.VOYAGE_ROUTE(location.hash);
})();
