/* File Name: keys | Creator: VDM | Associated Files: worker, rules | Exposed Vars: None | Exposed Funcs: None | Desc: Watches for the two keys held while clicking a link or a picture. One sends it to VDM, the other leaves it with the browser. */
(() => {
  const held = new Set(); // keys that aren't modifiers
  let keys = { forceKey: 'Alt', skipKey: 'Delete' };

  const learn = settings => { if (settings) keys = settings; };

  const down = (event, name) => ({ Alt: event.altKey, Ctrl: event.ctrlKey, Shift: event.shiftKey })[name] ?? held.has(name);

  const isFile = link => link.hasAttribute('download') || /\.(?!html?$|php$|aspx?$|jsp$)[a-z0-9]{2,5}$/i.test(new URL(link.href).pathname);

  const LOOK = 'position:fixed;left:50%;bottom:32px;transform:translateX(-50%);padding:10px 18px;border-radius:4px;background:#12263a;color:#f4f8fa;font:14px "Segoe UI",sans-serif;box-shadow:0 4px 18px #0009;z-index:2147483647;pointer-events:none';
  let caught = null, sign = null; // this press, this message

  function say(words) {
    sign?.remove();
    sign = document.createElement('vdm-note');
    const text = document.createElement('div'), mine = sign;

    text.style.cssText = LOOK;
    text.textContent = words;
    sign.attachShadow({ mode: 'closed' }).append(text);
    document.documentElement.append(sign);
    setTimeout(() => mine.remove(), 2500);
  }

  async function hand(target) {
    say('Sending to VDM...');
    // in: link or picture, out: VDM or Chrome has it
    try {
      const wish = target.link ? { url: target.link, referrer: location.href } : await globalThis.vdmRules.find(target.node, target.src).catch(() => ({ url: target.src })); // what you see still counts
      const reply = await chrome.runtime.sendMessage({ do: 'force', url: wish.url, name: wish.name, referrer: wish.page ?? wish.referrer ?? location.href });
      say(reply?.ok ? 'VDM has it' : `Chrome took it. ${reply?.why ?? 'VDM didn\'t answer.'}`);
    } catch { say('Refresh this page, then try again'); }
  }

  function aim(event) {
    const link = event.composedPath().find(n => n instanceof Element && n.matches('a[href], area[href]')), good = !!link && /^https?:/.test(link.href);
    const picture = good && isFile(link) ? null : globalThis.vdmRules.under(event.clientX, event.clientY, null, event.composedPath());

    return picture ?? (good ? { link: link.href } : null);
  }

  const swallow = event => { event.preventDefault(); event.stopImmediatePropagation(); };

  // the press comes first, so pages can't grab it
  function press(event) {
    caught = null;
    if (!event.isTrusted || event.button !== 0 || !chrome.runtime?.id) return; // no fakes, no leftovers
    if (down(event, keys.skipKey)) { chrome.runtime.sendMessage({ do: 'skip' }); return; }
    if (!down(event, keys.forceKey) || !(caught = aim(event))) return;
    swallow(event);
  }

  function release(event) {
    if (!caught || !event.isTrusted) return;
    swallow(event);
    if (!caught.sent) hand(caught);
    caught.sent = true;
  }

  const middle = event => { if (caught && event.isTrusted) swallow(event); };

  function click(event) {
    if (!caught) return;
    release(event);
    caught = null;
  }

  chrome.storage.local.get('settings').then(found => learn(found.settings));
  chrome.storage.onChanged.addListener(change => learn(change.settings?.newValue));
  addEventListener('keydown', event => held.add(event.key), true);
  addEventListener('keyup', event => held.delete(event.key), true);
  addEventListener('blur', () => held.clear());
  addEventListener('pointerdown', press, true);
  addEventListener('mousedown', middle, true);
  addEventListener('pointerup', release, true);
  addEventListener('mouseup', middle, true);
  addEventListener('click', click, true);
})();
