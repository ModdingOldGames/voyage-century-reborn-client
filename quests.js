'use strict';
// Quest book, quest / NPC / item pages and the Sources legend (data.js: quests, npcs, questItems; Export/Quests.cs).
(function () {
  const V = window.VOYAGE, fill = window.VOYAGE_FILL, kinds = window.VOYAGE_SOURCES;
  if (!V || !V.quests) return;
  const $ = s => document.querySelector(s);
  const page = $('#page');
  const byId = new Map(V.quests.pages.map(q => [q.id, q]));
  const sectionOf = new Map(), chainOf = new Map();
  V.quests.sections.forEach(s => s.chains.forEach(c => c.quests.forEach(id => { sectionOf.set(id, s.title); chainOf.set(id, c); })));
  function el(parent, name, text, cls) {
    const child = document.createElement(name);
    if (text !== undefined && text !== null) child.textContent = text;
    if (cls) child.className = cls;
    parent.append(child);
    return child;
  }
  function link(parent, href, text) { const a = el(parent, 'a', text); a.href = href; return a; }
  function questLink(parent, id) {
    const q = byId.get(id);
    return q ? link(parent, '#quest/' + id, q.name) : el(parent, 'span', '#' + id);
  }
  function slug(s) { return s.toLowerCase().replace(/[^a-z0-9]+/g, '-'); }
  function legend(parent) {
    const p = el(parent, 'p', null, 'legend');
    el(p, 'span', 'Sources: ');
    Object.keys(kinds).forEach(k => {
      const item = el(p, 'span', null, 'legend-item');
      window.VOYAGE_MARK(item, {p: k});
      item.append(' ' + kinds[k].name);
    });
    p.append(' · ');
    link(p, '#Sources', 'What the markers mean');
  }
  function heading(title, caption) {
    $('h2').textContent = title;
    $('#caption').textContent = caption || '';
  }
  function show(on) {
    document.body.classList.toggle('paged', on);
    page.hidden = !on;
    if (on) { page.replaceChildren(); window.scrollTo(0, 0); }
  }
  function current(hash) {
    document.querySelectorAll('nav a').forEach(a => {
      if (a.getAttribute('href') === hash) a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current');
    });
  }

  function questIndex(filter) {
    heading('Quests', 'Every task the release server offers, grouped by storyline, alliance, profession, daily and event sets. A chain lists its steps in order. Select a quest for its giver, steps, rewards and sources.');
    legend(page);
    const bar = el(page, 'label', 'Search quests', 'quest-search');
    const input = el(bar, 'input');
    input.type = 'search'; input.placeholder = 'Quest, giver, place or ID'; input.autocomplete = 'off';
    input.value = filter || '';
    const toc = el(page, 'div', null, 'toc');
    toc.setAttribute('role', 'navigation');
    toc.setAttribute('aria-label', 'Quest sections');
    const body = el(page, 'div');
    function draw() {
      const words = input.value.toLowerCase().trim().split(/\s+/).filter(Boolean);
      const match = q => !words.length || words.every(w => (q.name + ' ' + q.id + ' ' + (q.giver.name || '') + ' ' + (q.giver.area || '') + ' ' + (q.turnIn ? q.turnIn.name : '') + ' ' + q.category).toLowerCase().includes(w));
      body.replaceChildren(); toc.replaceChildren();
      let shown = 0;
      V.quests.sections.forEach(s => {
        const chains = s.chains.map(c => ({c, ids: c.quests.filter(id => match(byId.get(id)))})).filter(x => x.ids.length);
        if (!chains.length) return;
        const count = chains.reduce((n, x) => n + x.ids.length, 0);
        shown += count;
        link(toc, '#Quests', s.title + ' (' + count + ')').onclick = e => { e.preventDefault(); document.getElementById(slug(s.title)).scrollIntoView(); };
        const sec = el(body, 'section', null, 'quest-section');
        const h = el(sec, 'h3', s.title); h.id = slug(s.title);
        const single = chains.filter(x => !x.c.title);
        chains.filter(x => x.c.title).forEach(x => {
          const box = el(sec, 'div', null, 'chain');
          el(box, 'h4', x.c.title + (x.c.place ? ' · ' + x.c.place : '') + ' · ' + x.c.quests.length + ' steps');
          const ol = el(box, 'ol');
          x.ids.forEach(id => row(el(ol, 'li'), id));
        });
        if (single.length) {
          const groups = new Map();
          single.forEach(x => { const p = x.c.place || 'Other places'; if (!groups.has(p)) groups.set(p, []); groups.get(p).push(...x.ids); });
          [...groups.keys()].sort().forEach(p => {
            const box = el(sec, 'div', null, 'chain');
            el(box, 'h4', p + ' · single tasks');
            const ul = el(box, 'ul');
            groups.get(p).forEach(id => row(el(ul, 'li'), id));
          });
        }
      });
      if (!shown) el(body, 'p', 'No quest matches. Try a shorter search.');
    }
    function row(li, id) {
      const q = byId.get(id);
      questLink(li, id);
      const lvl = q.needs.find(n => /level/i.test(n.t));
      el(li, 'span', ' · ' + (q.giver.name || '—') + (lvl ? ' · ' + lvl.t : '') + (q.season ? ' · season ' + q.season : ''), 'muted');
    }
    input.oninput = draw;
    draw();
  }

  function npcLine(parent, who) {
    if (!who) return;
    const dd = parent;
    if (who.id) { link(dd, '#npc/' + who.id, who.name); dd.append(' · '); fill(dd, who.where); }
    else dd.append(who.name);
  }
  function quest(id) {
    const q = byId.get(id);
    if (!q) { heading('Quest not found', 'No quest #' + id + ' in this release.'); return; }
    heading(q.name, (sectionOf.get(q.id) || '') + ' · ' + (q.category || 'Server quest') + ' · ' + q.kind + ' · ID ' + q.id);
    legend(page);
    const head = el(page, 'p', null, 'quest-title');
    el(head, 'span', 'Title ');
    fill(head, q.title);
    const dl = el(page, 'dl', null, 'facts');
    el(dl, 'dt', 'Giver and start'); npcLine(el(dl, 'dd'), q.giver);
    if (q.turnIn) { el(dl, 'dt', 'Turn in'); npcLine(el(dl, 'dd'), q.turnIn); }
    el(dl, 'dt', 'Requirements');
    const req = el(dl, 'dd');
    if (q.needs.length) q.needs.forEach((n, i) => { if (i) req.append(' · '); fill(req, n); }); else req.append('None');
    if (q.prev.length) { el(dl, 'dt', 'Needs first'); const dd = el(dl, 'dd'); q.prev.forEach((p, i) => { if (i) dd.append(', '); questLink(dd, p); }); }
    el(dl, 'dt', 'Repeat'); fill(el(dl, 'dd'), q.repeat);
    if (q.season) { el(dl, 'dt', 'Season'); el(dl, 'dd', q.season + ' (month-day)'); }
    if (q.journal) { el(page, 'h3', 'Journal'); fill(el(page, 'p', null, 'journal'), q.journal); }
    el(page, 'h3', 'Steps');
    const ol = el(page, 'ol', null, 'steps');
    q.steps.forEach(s => fill(el(ol, 'li'), s));
    el(page, 'h3', 'Rewards');
    const ul = el(page, 'ul', null, 'rewards');
    if (q.rewards.length) q.rewards.forEach(r => fill(el(ul, 'li'), r)); else el(ul, 'li', 'No reward');
    if (q.ending) { el(page, 'h3', 'How the story ends'); fill(el(page, 'p', null, 'journal'), q.ending); }
    const chain = chainOf.get(q.id);
    if (q.next.length) {
      el(page, 'h3', 'Leads to');
      const p = el(page, 'p');
      q.next.forEach((n, i) => { if (i) p.append(', '); questLink(p, n); });
    }
    if (chain && chain.quests.length > 1) {
      el(page, 'h3', 'The whole chain: ' + chain.title);
      const c = el(page, 'ol', null, 'chain-list');
      chain.quests.forEach(n => { const li = el(c, 'li'); if (n === q.id) { el(li, 'strong', q.name); li.setAttribute('aria-current', 'step'); } else questLink(li, n); });
    }
    const back = el(page, 'p', null, 'back');
    link(back, '#Quests', '← All quests');
  }

  function npc(id) {
    const n = (V.npcs || {})[id];
    if (!n) { heading('Character not found', 'No NPC #' + id + ' in this release.'); return; }
    heading(n.name, n.area + ' · NPC ' + id);
    legend(page);
    const dl = el(page, 'dl', null, 'facts');
    el(dl, 'dt', 'Stands at'); fill(el(dl, 'dd'), n.where);
    el(dl, 'dt', 'Scene'); el(dl, 'dd', n.area + ' · ' + n.scene);
    const gives = n.quests.filter(r => r.role === 'gives'), turns = n.quests.filter(r => r.role !== 'gives');
    [['Quests given', gives], ['Quests turned in here', turns]].forEach(([title, list]) => {
      if (!list.length) return;
      el(page, 'h3', title + ' (' + list.length + ')');
      const ul = el(page, 'ul');
      list.forEach(r => questLink(el(ul, 'li'), r.id));
    });
    if (!n.quests.length) el(page, 'p', 'This character gives no quest.');
    link(el(page, 'p', null, 'back'), '#Characters', '← All characters');
  }

  function item(key) {
    const it = (V.questItems || {})[key];
    if (!it) { heading('Item', key + ' is not used by any quest. See the Items section.'); link(el(page, 'p'), '#Items', 'Items'); return; }
    heading(window.VOYAGE_TEXT(it.name), 'Item ' + key);
    legend(page);
    const dl = el(page, 'dl', null, 'facts');
    el(dl, 'dt', 'Name'); fill(el(dl, 'dd'), it.name);
    el(dl, 'dt', 'Base price'); fill(el(dl, 'dd'), it.price);
    [['reward', 'Rewarded by'], ['needed', 'Needed by'], ['carried', 'Carried for']].forEach(([role, title]) => {
      const list = it.quests.filter(r => r.role === role);
      if (!list.length) return;
      el(page, 'h3', title + ' (' + list.length + ')');
      const ul = el(page, 'ul');
      list.forEach(r => questLink(el(ul, 'li'), r.id));
    });
    link(el(page, 'p', null, 'back'), '#Items', '← All items');
  }

  function sources() {
    heading('Sources', 'Every value on the quest, character and item pages carries a marker that says where it comes from. Hover or focus a marker for the exact source; a Guide marker with a link opens the guide.');
    const dl = el(page, 'dl', null, 'facts legend-table');
    Object.keys(kinds).forEach(k => {
      const dt = el(dl, 'dt'); fill(dt, {t: kinds[k].name, p: k});
      el(dl, 'dd', kinds[k].title + '.');
    });
    el(page, 'p', 'Era priority: values from the 0.70 client come first, then guides of 2007-2009, then the later Bounty Bay Online client where 0.70 has nothing. BBO raised many rewards and monster HP, so BBO values are only used where they matched 0.70 or 0.70 has none. Estimates are shown in italics with a dotted underline: they are this server\'s choices and may change when a source turns up.');
    el(page, 'p', 'Thanks to Supremus for sharing the 2008 fan VCO Almanac 1.09: it confirmed discovery grades, monster stats and gear values and corrected 106 estimates.');
    el(page, 'p', 'Hand-made server content (the first Athens tasks, some NPC positions) is marked as an estimate. Spotted a value a period source contradicts? Report it with the link.');
    link(el(page, 'p'), 'https://github.com/ModdingOldGames/vco-server-emulator/issues', 'Report a discrepancy');
  }

  // Routes this file owns; anything else goes back to the tables (wiki.js).
  window.VOYAGE_ROUTE = function (hash) {
    const m = /^#(quest|npc|item)\/(.+)$/.exec(hash);
    const index = /^#Quests(?:\?q=(.*))?$/.exec(hash);
    if (!m && !index && hash !== '#Sources') { show(false); return false; }
    show(true);
    current(m ? (m[1] === 'quest' ? '#Quests' : m[1] === 'npc' ? '#Characters' : '#Items') : index ? '#Quests' : '#Sources');
    if (index) questIndex(index[1] ? decodeURIComponent(index[1]) : '');
    else if (!m) sources();
    else if (m[1] === 'quest') quest(Number(m[2]));
    else if (m[1] === 'npc') npc(m[2]);
    else item(decodeURIComponent(m[2]));
    return true;
  };
  const nav = $('nav');
  const first = document.createElement('a');
  first.textContent = 'Quests'; first.href = '#Quests';
  nav.prepend(first);
  link(nav, '#Sources', 'Sources');
  if (!location.hash) location.hash = '#Quests';
  else window.VOYAGE_ROUTE(location.hash);
})();
