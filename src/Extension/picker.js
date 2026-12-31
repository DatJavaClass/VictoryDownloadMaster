/* File Name: picker | Creator: VDM | Associated Files: rules, worker | Exposed Vars: None | Exposed Funcs: None | Desc: The Queuesembler. Click pictures to line them up, settle the doubtful ones, then send the lot to VDM. */
(() => {
  if (globalThis.vdmPicker) { globalThis.vdmPicker.close(); return; } // second press closes it

  const OLD = 300000; // signed links expire
  const LOOK = `:host { all: initial; } * { box-sizing: border-box; font: 14px "Segoe UI", sans-serif; }
    .panel { position: fixed; right: 20px; bottom: 20px; width: 360px; max-height: 70vh; display: flex; flex-direction: column; padding: 16px; background: #12263af5; color: #f4f8fa; border-radius: 4px; box-shadow: 0 8px 32px #0009; z-index: 2147483647; }
    h2 { margin: 0 0 4px; font-size: 16px; } p { margin: 0 0 10px; color: #b4c3cc; } ul { margin: 0; padding: 0; overflow: auto; list-style: none; color-scheme: dark; }
    li { display: grid; grid-template-columns: 48px 1fr auto; gap: 4px 10px; align-items: center; margin-bottom: 6px; padding: 8px; background: #000a1466; } li.doubt { border-left: 3px solid #e0a83c; }
    img { width: 48px; height: 48px; object-fit: cover; } .name { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; } .note { grid-column: 1 / -1; color: #b4c3cc; font-size: 12px; } .row { display: flex; gap: 8px; margin-top: 10px; } li .row { grid-column: 1 / -1; margin: 0; }
    button { padding: 7px 14px; border: 0; border-radius: 2px; background: #39788b; color: #fff; cursor: pointer; } button:hover { background: #4a93a9; } button.grey { background: #3d4d5f; } button:disabled { opacity: .45; } :focus-visible { outline: 2px solid #f4f8fa; outline-offset: 1px; }
    .frame { position: fixed; border: 3px solid #5bb2cb; pointer-events: none; z-index: 2147483646; } [hidden] { display: none; }`;
  const host = document.createElement('vdm-queuesembler'), shade = host.attachShadow({ mode: 'closed' }), items = [];

  function make(tag, props = {}, ...kids) {
    const node = Object.assign(document.createElement(tag), props);

    node.append(...kids);
    return node;
  }

  const [title, hint, list, frame] = [make('h2', { textContent: 'Queuesembler' }), make('p', { textContent: 'Select first asset' }), make('ul'), make('div', { className: 'frame', hidden: true })];
  const sendKey = make('button', { textContent: 'Send to VDM', disabled: true, onclick: send }), closeKey = make('button', { textContent: 'Close', className: 'grey', onclick: close });

  const ready = item => item.state === 'ready';

  const drop = item => { if (items.includes(item)) items.splice(items.indexOf(item), 1); draw(); };

  const keep = item => { item.state = 'ready'; draw(); };

  const size = item => item.width ? `${item.width} x ${item.height}` : 'size unknown';

  function wordsFor(item) {
    // in: item state, out: words
    switch (item.state) {
      case 'looking': return 'Looking for the original...';
      case 'ready': return `${item.whole ? 'Best version found' : 'Smaller version'}, ${size(item)}`;
      case 'doubt': return `${item.note} Found ${size(item)}${item.best ? `, the original is ${size(item.best)}` : ''}.`;
      default: return `Couldn't use this one: ${item.note}`;
    }
  }

  function line(item) {
    const label = item.name ?? 'Picture', row = make('li', { className: item.state === 'doubt' ? 'doubt' : '' }, make('img', { src: item.thumb, alt: '' }), make('span', { className: 'name', textContent: label, title: label }), make('button', { textContent: 'Remove', className: 'grey', onclick: () => drop(item) }), make('span', { className: 'note', textContent: wordsFor(item) }));

    if (item.state === 'doubt') row.append(make('div', { className: 'row' }, make('button', { textContent: 'Keep smaller', onclick: () => keep(item) }), make('button', { textContent: 'Skip', className: 'grey', onclick: () => drop(item) })));
    return row;
  }

  function draw() {
    const count = items.filter(ready).length;

    list.replaceChildren(...items.map(line));
    hint.textContent = items.length ? `${count} ready. Click more, or send them.` : 'Select first asset';
    sendKey.disabled = count === 0;
  }

  const under = event => globalThis.vdmRules.under(event.clientX, event.clientY, host);

  function hover(event) {
    const found = under(event);

    frame.hidden = !found;
    if (found) Object.assign(frame.style, { left: `${found.box.left}px`, top: `${found.box.top}px`, width: `${found.box.width}px`, height: `${found.box.height}px` });
  }

  const nameOf = url => decodeURIComponent(new URL(url).pathname.split('/').pop()) || 'Picture';

  const bare = url => url?.split('?token')[0];

  async function add({ node, src }) {
    const item = { thumb: src, state: 'looking' };

    items.push(item);
    draw();
    try {
      const found = await globalThis.vdmRules.find(node, src);
      if (items.some(i => i !== item && bare(i.url) === bare(found.url))) { drop(item); hint.textContent = 'That one is already in the list.'; return; }
      Object.assign(item, found, { title: found.name, name: found.name ?? nameOf(found.url), when: Date.now(), state: found.whole ? 'ready' : 'doubt' });
    } catch (error) { Object.assign(item, { state: 'failed', note: error.message }); }
    draw();
  }

  const swallow = event => { if (event.composedPath().includes(host)) return false; event.preventDefault(); event.stopImmediatePropagation(); return true; };

  function click(event) {
    if (!event.isTrusted || !swallow(event) || event.button !== 0) return;
    const found = under(event);

    if (found) add(found); else hint.textContent = 'No picture there. Try another spot.';
  }

  async function fresh(item) {
    if (!item.expires || Date.now() - item.when < OLD) return item;

    try { return { ...item, ...await item.again() }; }
    catch { return item; } // old link may still work
  }

  async function send() {
    const going = items.filter(ready);

    sendKey.disabled = true;
    hint.textContent = 'Sending...';
    const packed = (await Promise.all(going.map(fresh))).map(i => ({ url: i.url, name: i.title, referrer: i.page })), reply = await chrome.runtime.sendMessage({ do: 'send', items: packed }).catch(() => null);

    if (!reply?.ok) { draw(); hint.textContent = reply?.why === 'off' ? 'Queuesembler is switched off in VDM.' : 'VDM didn\'t answer. Your list is still here.'; return; }
    for (const item of going) items.splice(items.indexOf(item), 1); // in: sent ones, out: only doubts left
    draw();
    hint.textContent = `Sent ${reply.count} to VDM.${items.length ? ` ${items.length} still here.` : ''}`;
  }

  function escape(event) { if (event.key === 'Escape') close(); }

  const EVENTS = [['click', click], ['auxclick', swallow], ['mousedown', swallow], ['mouseup', swallow], ['pointerdown', swallow], ['pointerup', swallow], ['mousemove', hover], ['keydown', escape]];

  function close() {
    for (const [name, act] of EVENTS) window.removeEventListener(name, act, true); // in: each listener, out: page is normal
    host.remove();
    delete globalThis.vdmPicker;
  }

  shade.append(make('style', { textContent: LOOK }), frame, make('div', { className: 'panel' }, title, hint, list, make('div', { className: 'row' }, sendKey, closeKey)));
  document.documentElement.append(host);
  for (const [name, act] of EVENTS) window.addEventListener(name, act, true); // in: each listener, out: clicks are ours
  globalThis.vdmPicker = { close };
})();
