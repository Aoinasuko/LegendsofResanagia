'use strict';

// Render the scenery with text nodes, just like the objects on the playfield.
function paintText(target, text, color) {
  const fragment = document.createDocumentFragment();
  let run = '', current = '';
  function flush() {
    if (!run) return;
    const span = document.createElement('span');
    span.className = current;
    span.textContent = run;
    fragment.append(span);
    run = '';
  }
  for (const ch of text) {
    const next = ch.trim() ? color(ch) : current;
    if (next !== current) flush();
    current = next;
    run += ch;
  }
  flush();
  target.replaceChildren(fragment);
}

const dragon = document.querySelector('.dragon');
paintText(dragon, dragon.textContent, ch => {
  if (ch === 'o') return 'eye';
  if ('D%'.includes(ch)) return 'ice';
  if ('#*+/\\^|'.includes(ch)) return 'aqua';
  if ('.:'.includes(ch)) return 'shade';
  return 'scale';
});

const main = document.querySelector('main');
const terrain = document.querySelector('#terrain');
let lastSize = '';
function drawTerrain() {
  const cols = Math.ceil(main.clientWidth / 10) + 1;
  const rows = Math.ceil(main.offsetHeight / 21);
  if (lastSize === cols + '/' + rows) return;
  lastSize = cols + '/' + rows;
  let state = 501;
  function random() {
    state = (Math.imul(state, 1664525) + 1013904223) >>> 0;
    return state / 4294967296;
  }
  const field = document.createElement('pre');
  field.className = 'field';
  let text = '';
  for (let y = 0; y < rows; y++) {
    const river = cols * .66 + Math.sin(y * .24) * 12 + Math.sin(y * .52) * 5;
    for (let x = 0; x < cols; x++) {
      const biome = Math.sin(x * .23 + y * .1) + Math.cos(y * .47 - x * .12);
      const roll = random();
      let glyphs = '';
      if (roll < .007) glyphs = 'goqFhdG';
      else if (roll < .02) glyphs = '+!?$*';
      else if (Math.abs(x - river) < 3 && roll < .62) glyphs = '~~.';
      else if (biome > 1.1 && roll < .52) glyphs = 'YYvv",';
      else if (biome < -1.18 && roll < .44) glyphs = '^^#';
      else if (roll < .14) glyphs = '..,';
      text += glyphs ? glyphs[Math.floor(random() * glyphs.length)] : ' ';
    }
    text += '\n';
  }
  paintText(field, text, ch => {
    if ('Yv"'.includes(ch)) return 'pine';
    if ('#^'.includes(ch)) return 'hill';
    if (ch === '~') return 'water';
    if ('+!?$*'.includes(ch)) return 'loot';
    if ('.,'.includes(ch)) return 'road';
    return 'creature';
  });
  terrain.replaceChildren(field);
}

const links = [...document.querySelectorAll('nav a')];
const sections = links.map(link => document.getElementById(link.hash.slice(1)));
function highlightSection() {
  let index = 0;
  sections.forEach((section, i) => {
    if (section.getBoundingClientRect().top <= Math.min(innerHeight * .3, 175)) index = i;
  });
  links.forEach((link, i) => {
    if (i === index) link.setAttribute('aria-current', 'location');
    else link.removeAttribute('aria-current');
  });
}
new ResizeObserver(() => {
  drawTerrain();
  highlightSection();
}).observe(main);
window.addEventListener('scroll', highlightSection, { passive: true });

const modal = document.querySelector('dialog');
const shots = [...document.querySelectorAll('.gallery .frame')];
const image = document.querySelector('#full');
let selected = 0;
function slide(index) {
  selected = (index + shots.length) % shots.length;
  const link = shots[selected];
  const thumbnail = link.querySelector('img');
  image.src = link.href;
  image.alt = thumbnail.alt;
  document.querySelector('#original').href = link.href;
  document.querySelector('#count').textContent = String(selected + 1).padStart(2, '0') + ' / ' + shots.length;
  document.querySelector('#slide-title').textContent = link.nextElementSibling.lastChild.textContent;
  document.querySelector('#caption').textContent = thumbnail.alt;
}
document.querySelectorAll('[data-shot]').forEach(link => {
  link.addEventListener('click', event => {
    if (!modal.showModal || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    slide(Number(link.dataset.shot));
    modal.showModal();
  });
});
document.querySelector('#previous').onclick = () => slide(selected - 1);
document.querySelector('#next-slide').onclick = () => slide(selected + 1);
document.querySelector('#exit').onclick = () => modal.close();
modal.addEventListener('keydown', event => {
  if (event.key === 'ArrowLeft') slide(selected - 1);
  if (event.key === 'ArrowRight') slide(selected + 1);
});
modal.addEventListener('click', event => {
  if (event.target === modal) modal.close();
});
