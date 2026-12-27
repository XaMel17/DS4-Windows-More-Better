// The newest list is in the code. The one next to this page is as old as the last change of the site.
const lists = ['https://raw.githubusercontent.com/XaMel17/DS4-Windows-More-Better/main/docs/library/list.json', 'library/list.json'];
const ask = document.getElementById('ask'), box = document.getElementById('books'), count = document.getElementById('count'), none = document.getElementById('none');
let rows = [];

function el(kind, text, name) {
  const e = document.createElement(kind);
  if (text) e.textContent = text;
  if (name) e.className = name;
  return e;
}

function words(text) {
  return text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().split(/[^\p{L}\p{N}]+/u).filter(Boolean);
}

async function copy(button, book) {
  const text = book.code + (book.keys ? '\nKeyboard ' + book.keys : '') + '\n';
  try { await navigator.clipboard.writeText(text); }
  catch {
    const t = el('textarea', text);
    document.body.append(t);
    t.select();
    const done = document.execCommand('copy');
    t.remove();
    if (!done) { button.textContent = 'The browser refused'; return; }
  }
  button.textContent = 'Copied: Ctrl + V in the tool';
  clearTimeout(button.back);
  button.back = setTimeout(() => { button.textContent = 'Copy the code'; }, 6000);
}

function row(book) {
  const part = el('article', '', 'book'), head = el('div'), end = el('div', '', 'take'), button = el('button', 'Copy the code', 'act');
  part.id = 'p-' + book.id;
  head.append(el('h2', book.game), el('p', book.name), el('small', 'by ' + (book.by || 'someone')));
  button.type = 'button';
  button.setAttribute('aria-label', 'Copy the code: ' + book.game + ', ' + book.name);
  button.onclick = () => { button.removeAttribute('aria-label'); copy(button, book); };
  end.append(button);
  if (book.tried === false) end.append(el('small', 'Not tried in the game yet'));
  part.append(head, el('p', book.about, 'about'), end);
  return { part, words: words([book.game, book.name, book.about, book.by].join(' ')) };
}

function find() {
  const asked = words(ask.value);
  let seen = 0;
  for (const r of rows) {
    const ok = asked.every(a => r.words.some(w => w.startsWith(a)));
    r.part.hidden = !ok;
    seen += ok;
  }
  count.textContent = seen + (seen === 1 ? ' profile' : ' profiles');
  none.hidden = seen > 0;
}

function show(list) {
  const good = list.profiles.filter(b => b && [b.id, b.game, b.name, b.about, b.code].every(x => typeof x === 'string' && x));
  // What the players made comes first, the newest at the top. Their id is the number of their request.
  const request = b => /^\d+$/.test(b.id) ? Number(b.id) : 0;
  rows = good.sort((a, b) => request(b) - request(a)).map(row);
  box.replaceChildren(...rows.map(r => r.part));
  find();
  const wanted = location.hash.startsWith('#p-') && document.getElementById(location.hash.slice(1));
  if (wanted) wanted.scrollIntoView();
}

ask.oninput = () => { if (rows.length) find(); };
(async () => {
  for (const address of lists) {
    try {
      const answer = await fetch(address, { cache: 'no-cache' });
      if (!answer.ok) continue;
      show(await answer.json());
      return;
    } catch { }
  }
})();
