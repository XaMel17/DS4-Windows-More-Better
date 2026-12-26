// Functions: one at a time on a wide screen, all of them below each other on a phone.
const nav = document.querySelector('.tour nav'), parts = [...document.querySelectorAll('.tour article')];
const tabs = parts.map((part, i) => {
  const b = document.createElement('button');
  b.textContent = part.dataset.name;
  b.setAttribute('role', 'tab');
  b.id = 'tab' + i;
  part.id = 'part' + i;
  part.setAttribute('role', 'tabpanel');
  part.setAttribute('aria-labelledby', b.id);
  b.setAttribute('aria-controls', part.id);
  b.onclick = () => open(i);
  b.onpointerenter = () => { part.querySelector('img').loading = 'eager'; };
  b.onkeydown = e => {
    const step = e.key === 'ArrowDown' ? 1 : e.key === 'ArrowUp' ? -1 : 0;
    if (!step) return;
    e.preventDefault();
    const next = (i + step + tabs.length) % tabs.length;
    open(next);
    tabs[next].focus();
  };
  nav.append(b);
  return b;
});
function open(i) {
  parts.forEach((p, n) => p.classList.toggle('on', n === i));
  tabs.forEach((t, n) => { t.setAttribute('aria-selected', n === i); t.tabIndex = n === i ? 0 : -1; });
}
open(0);

// The drawing lights up with the controller of the visitor, read by the browser, and with a finger or the mouse on it. Nothing leaves this page.
const here = document.documentElement.dataset.family, told = document.getElementById('told'), first = told.textContent;
const pages = {
  xbox: ['index.html', 'an Xbox controller'],
  playstation: ['playstation.html', 'a PlayStation controller'],
  switch: ['switch.html', 'a Switch controller']
};
const drawing = document.querySelector('.pad svg'), touches = new Map();
const keys = [...drawing.querySelectorAll('[data-b]')], sticks = [...drawing.querySelectorAll('[data-stick]')];
const far = s => +s.dataset.far || 7;
let followed = -1, asked = false, shown = '';

function kind(id) {
  id = id.toLowerCase();
  if (id.includes('054c')) return 'playstation';
  if (id.includes('057e')) return 'switch';
  return id.includes('045e') || id.includes('xbox') || id.includes('xinput') ? 'xbox' : here;
}
function tell(pad) {
  const now = pad ? pad.id + pad.mapping : '';
  if (now === shown) return;
  shown = now;
  const its = pad ? kind(pad.id) : here;
  if (!pad) told.textContent = first;
  else if (pad.mapping !== 'standard') told.textContent = 'This browser sees your controller, but not which button is which.';
  else if (its === here) told.textContent = 'That is what this page receives. The tool shows much more.';
  else {
    const a = document.createElement('a');
    a.href = pages[its][0];
    a.textContent = 'See its page';
    told.replaceChildren('This looks like ' + pages[its][1] + '. ', a);
  }
}

// Several can be there, real ones and those made by the tool: the one being played with counts.
const busy = p => p.buttons.some(b => b.pressed || b.value > .1) || p.axes.some(a => Math.abs(a) > .35);
function find() {
  const all = [...(navigator.getGamepads ? navigator.getGamepads() : [])].filter(p => p && p.connected);
  const known = all.filter(p => p.mapping === 'standard'), last = known.find(p => p.index === followed);
  const pad = last && busy(last) ? last : known.find(busy) || last || known[0] || all[0];
  followed = pad ? pad.index : -1;
  return pad;
}
function draw() {
  const pad = find(), read = pad && pad.mapping === 'standard' ? pad : null, held = [...touches.values()];
  for (const k of keys) {
    const b = read && read.buttons[k.dataset.b];
    k.classList.toggle('on', !!b && (b.pressed || b.value > .1) || held.some(t => t.button === k.dataset.b));
  }
  for (const s of sticks) {
    const i = +s.dataset.stick, t = held.find(t => t.stick === i && t.moved);
    const x = t ? t.x : read ? read.axes[i] : 0, y = t ? t.y : read ? read.axes[i + 1] : 0;
    s.classList.toggle('on', Math.hypot(x, y) > .15);
    s.setAttribute('transform', `translate(${(x * far(s)).toFixed(1)} ${(y * far(s)).toFixed(1)})`);
  }
  tell(pad);
  if (pad && !asked) { asked = true; requestAnimationFrame(() => { asked = false; draw(); }); }
}
addEventListener('gamepadconnected', draw);
// Some browsers don't announce a controller that was there before the page.
setInterval(() => { if (!asked && !document.hidden) draw(); }, 400);

drawing.addEventListener('pointerdown', e => {
  const s = e.target.closest('[data-stick],[data-pull]'), k = e.target.closest('[data-b]');
  if (!s && !k) return;
  if (s) {
    const stick = +(s.dataset.stick || s.dataset.pull), knob = sticks.find(x => +x.dataset.stick === stick && x.ownerSVGElement === drawing);
    const size = knob.parentNode.getScreenCTM().a * far(knob);
    touches.set(e.pointerId, { stick, size, fromX: e.clientX, fromY: e.clientY, button: stick ? '11' : '10' });
    e.preventDefault();
  } else touches.set(e.pointerId, { button: k.dataset.b });
  if (here === 'phone' && e.pointerType === 'touch' && navigator.vibrate) navigator.vibrate(15);
  draw();
});
addEventListener('pointermove', e => {
  const t = touches.get(e.pointerId);
  if (!t || !t.size) return;
  const x = (e.clientX - t.fromX) / t.size, y = (e.clientY - t.fromY) / t.size, length = Math.max(1, Math.hypot(x, y));
  t.x = x / length;
  t.y = y / length;
  // Pressed in as long as it stays in its place.
  if (Math.hypot(x, y) > .2) { t.moved = true; t.button = ''; }
  draw();
});
for (const end of ['pointerup', 'pointercancel']) addEventListener(end, e => { if (touches.delete(e.pointerId)) draw(); });
