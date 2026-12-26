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

// The controller of the visitor, read by the browser. Nothing leaves this page.
const here = document.documentElement.dataset.family, told = document.getElementById('told'), first = told.textContent;
const pages = {
  xbox: ['index.html', 'an Xbox controller'],
  playstation: ['playstation.html', 'a PlayStation controller'],
  switch: ['switch.html', 'a Switch controller']
};
const keys = [...document.querySelectorAll('.pad [data-b]')], sticks = [...document.querySelectorAll('.pad [data-stick]')];
let running = false, shown = '';

function kind(id) {
  id = id.toLowerCase();
  if (id.includes('054c')) return 'playstation';
  if (id.includes('057e')) return 'switch';
  return id.includes('045e') || id.includes('xbox') || id.includes('xinput') ? 'xbox' : here;
}
function tell(pad) {
  const now = pad ? pad.id : '';
  if (now === shown) return;
  shown = now;
  const its = pad ? kind(pad.id) : here;
  if (!pad) told.textContent = first;
  else if (its === here) told.textContent = 'That is what this page receives. The tool shows much more.';
  else {
    const a = document.createElement('a');
    a.href = pages[its][0];
    a.textContent = 'See its page';
    told.replaceChildren('This looks like ' + pages[its][1] + '. ', a);
  }
}
function draw() {
  const pad = [...(navigator.getGamepads ? navigator.getGamepads() : [])].find(p => p && p.mapping === 'standard');
  for (const k of keys) {
    const b = pad && pad.buttons[k.dataset.b];
    k.classList.toggle('on', !!b && (b.pressed || b.value > .1));
  }
  for (const s of sticks) {
    const x = pad ? pad.axes[+s.dataset.stick] : 0, y = pad ? pad.axes[+s.dataset.stick + 1] : 0;
    s.setAttribute('transform', `translate(${(x * 7).toFixed(1)} ${(y * 7).toFixed(1)})`);
  }
  tell(pad);
  running = !!pad;
  if (running) requestAnimationFrame(draw);
}
addEventListener('gamepadconnected', () => { if (!running) { running = true; draw(); } });
