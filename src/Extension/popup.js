/* File Name: popup | Creator: VDM | Associated Files: worker, picker | Exposed Vars: None | Exposed Funcs: None | Desc: Shows whether VDM answers, flips the two switches and starts the Queuesembler. */
const el = id => document.getElementById(id);
const ask = message => chrome.runtime.sendMessage({ do: 'ask', ask: message });

async function show(reply) {
  const { settings } = reply ?? await chrome.storage.local.get('settings'), { version: mine, version_name: label } = chrome.runtime.getManifest();

  el('state').textContent = reply && reply.version !== mine ? `VDM is ${reply.label ?? 'an older version'}, this is ${label}. Exit VDM from the tray, start the new one, then press the reload arrow in chrome://extensions.` : reply ? `Connected to VDM ${label}.` : 'VDM isn\'t running. Your next download wakes it, or press Open VDM.';
  el('takeover').disabled = el('queuesembler').disabled = !reply;
  el('takeover').checked = settings?.takeover ?? true;
  el('queuesembler').checked = settings?.queuesembler ?? false;
  el('pick').disabled = !el('queuesembler').checked;
  el('keys').textContent = `Hold ${settings?.forceKey ?? 'Alt'} and click a link or picture to send it to VDM. Hold ${settings?.skipKey ?? 'Delete'} to leave it with the browser.`;
}

// PDF viewers save behind our back
async function offerThis() {
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
  const [found] = await chrome.scripting.executeScript({ target: { tabId: tab.id }, func: () => document.contentType });

  if (!/^https?:/.test(tab.url) || /html|xml$/.test(found.result)) return;
  el('this').hidden = false;
  el('this').addEventListener('click', async () => {
    const reply = await chrome.runtime.sendMessage({ do: 'force', url: tab.url });
    el('state').textContent = reply?.ok ? 'VDM has it.' : `Chrome took it. ${reply?.why ?? 'VDM didn\'t answer.'}`;
  });
}

async function pick() {
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });

  try { await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['rules.js', 'picker.js'] }); close(); }
  catch { el('state').textContent = 'Chrome doesn\'t allow extensions on this page.'; }
}

async function open() {
  el('state').textContent = 'Opening VDM...';
  const reply = await ask({ do: 'open', wake: true });

  await show(reply);
  if (!reply) el('state').textContent = 'VDM didn\'t answer. Start VDM.exe once, or run VDM Repair.';
}

for (const id of ['takeover', 'queuesembler']) el(id).addEventListener('change', async event => show(await ask({ do: 'set', [id]: event.target.checked }))); // in: each switch, out: wired up
el('pick').addEventListener('click', pick);
el('open').addEventListener('click', open);
ask({ do: 'hello' }).then(show);
offerThis().catch(() => {}); // Chrome's own pages say no
chrome.extension.isAllowedIncognitoAccess().then(allowed => { el('private').hidden = allowed; });
chrome.storage.session.get('trail').then(({ trail = [] }) => {
  el('none').hidden = trail.length > 0;
  el('trail').append(...trail.map(({ name, words }) => { const row = document.createElement('li'), soft = document.createElement('div'); soft.className = 'soft'; soft.textContent = words; row.append(name, soft); return row; }));
});
