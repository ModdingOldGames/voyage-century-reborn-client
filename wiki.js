'use strict';
const $ = selector => document.querySelector(selector);
const {tables, version, revision} = window.VOYAGE;
const link = $('#version');
link.textContent = 'Release ' + version + ' · ' + revision.slice(0,7);
if (/^[a-f0-9]{40}$/.test(revision)) link.href += '/tree/' + revision;
const pageSize = 40, input = $('input');
let section, page, order, direction;
function node(parent, name, text) {
  const child = document.createElement(name);
  if (text !== undefined) child.textContent = text;
  parent.append(child);
  return child;
}
function draw() {
  const words = input.value.toLowerCase().trim().split(/\s+/);
  const rows = section.rows.filter(row => {
    const line = row.map(window.VOYAGE_TEXT).join(' ').toLowerCase();
    return words.every(w=>line.includes(w));
  });
  const col = new Intl.Collator('en',{numeric:true});
  if (order >= 0) rows.sort((a,b)=>direction*col.compare(window.VOYAGE_TEXT(a[order]),window.VOYAGE_TEXT(b[order])));
  $('thead').replaceChildren();
  const head = node($('thead'),'tr');
  section.fields.forEach((field,i)=>{
    const th = node(head,'th');
    const active = order === i;
    if(active) th.setAttribute('aria-sort',direction===1?'ascending':'descending');
    node(th,'button',field+(active?(direction===1?' ↑':' ↓'):'')).onclick=()=>{
      direction=active?-direction:1; order=i; page=0; draw();
    };
  });
  $('tbody').replaceChildren();
  const from = page*pageSize, to = Math.min(rows.length,from+pageSize);
  rows.slice(from,to).forEach(row=>{
    const tr=node($('tbody'),'tr');
    row.forEach(value=>{
      const numeric=typeof (value&&typeof value==='object'?value.t:value)==='number';
      const cell=window.VOYAGE_FILL(node(tr,'td'),value);
      if (numeric) cell.className='number';
    });
  });
  $('#status').textContent=rows.length?(from+1)+'–'+to+' of '+rows.length:'No matches. Try a shorter search.';
  $('#prev').disabled=page===0;
  $('#next').disabled=to===rows.length;
  $('.scroll').scrollTop=0;
}
function change(){
  // Quest, NPC and item pages and the Sources legend (quests.js) take their own routes.
  if (window.VOYAGE_ROUTE && window.VOYAGE_ROUTE(location.hash)) return;
  section=tables.find(t=>'#'+encodeURIComponent(t.title)===location.hash)||tables[0];
  document.querySelectorAll('nav a').forEach(a=>{
    if(a.getAttribute('href')==='#'+encodeURIComponent(section.title))a.setAttribute('aria-current','page');else a.removeAttribute('aria-current');
  });
  $('h2').textContent=section.title;
  $('#caption').textContent=section.caption;
  input.value='';page=0;order=-1;direction=1;
  $('.scroll').scrollLeft=0;draw();
}
tables.forEach(t=>node($('nav'),'a',t.title).href='#'+encodeURIComponent(t.title));
input.oninput=()=>{page=0;draw()};
$('#prev').onclick=()=>{page--;draw()};
$('#next').onclick=()=>{page++;draw()};
window.addEventListener('hashchange',change);
change();
