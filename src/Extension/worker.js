/* File Name: worker | Creator: VDM | Associated Files: keys, picker, popup, BrowserLink | Exposed Vars: None | Exposed Funcs: None | Desc: Holds each new download, offers it to VDM, and cancels the browser's copy only after VDM says yes. No answer means the browser carries on. */
const HOST = 'com.vdm.link';
const PATIENCE = 15000; // ms, then browser wins
const GOOGLE = /(^|\.)(youtube\.com|googlevideo\.com|takeout\.google\.com|takeout-download\.usercontent\.google\.com)$/; // Google's own route
const posted = new Map(); // form replies, can't refetch
const following = new Set(); // downloads on VDM's list
const named = new Set(); // downloads offered already
const risky = new Set(); // Chrome asks about these
let skipUntil = 0;

const debug = (...words) => console.debug('VDM', ...words);

const originOf = url => { try { return new URL(url).origin; } catch { return ''; } };

const settings = async () => (await chrome.storage.local.get({ settings: { takeover: true, queuesembler: false, forceKey: 'Alt', skipKey: 'Delete' } })).settings;

// two lists of one download confuse people
const bubble = show => chrome.downloads.setUiOptions({ enabled: show || risky.size > 0 }).catch(error => debug('bubble stays', error.message));

async function vdm(message) {
  const late = new Promise(done => setTimeout(done, PATIENCE, null));

  try {
    const reply = await Promise.race([chrome.runtime.sendNativeMessage(HOST, { sent: Date.now(), version: chrome.runtime.getManifest().version, ...message }), late]);
    if (reply?.settings) await chrome.storage.local.set({ settings: reply.settings, vdmVersion: reply.version ?? null });
    await bubble(!reply?.settings?.takeover);
    await refresh(reply?.extension);
    return reply;
  } catch (error) { debug('no answer', error.message); await bubble(true); return null; }
}

// newer files on disk? load them
async function refresh(ready) {
  const { tried } = await chrome.storage.local.get('tried');

  if (!ready || ready === chrome.runtime.getManifest().version || tried === ready || following.size) return;
  await chrome.storage.local.set({ tried: ready }); // once, never in circles
  setTimeout(() => chrome.runtime.reload(), 1500);
}

async function cookiesFor(urls, storeId) {
  const jar = {};

  // in: each site, out: its own cookies
  for (const url of new Set(urls.filter(Boolean))) {
    const found = await chrome.cookies.getAll({ url, ...(storeId && { storeId }) });
    if (found.length) jar[originOf(url)] = found.map(c => `${c.name}=${c.value}`).join('; ');
  }

  return jar;
}

const pack = async (url, referrer, more = {}, storeId) => ({ url, referrer, agent: navigator.userAgent, cookies: await cookiesFor([url, more.finalUrl], storeId), ...more });

function badge(text, color) {
  chrome.action.setBadgeBackgroundColor({ color });
  chrome.action.setBadgeText({ text });
  setTimeout(() => chrome.action.setBadgeText({ text: '' }), 3000);
}

async function leftover(id, keep) {
  const mark = `left-${id}`, had = mark in await chrome.storage.session.get(mark);

  if (keep) await chrome.storage.session.set({ [mark]: true }); else await chrome.storage.session.remove(mark);
  return had;
}

const nameOf = item => (item.filename || item.url || '').split(/[\\/]/).pop().split('?')[0] || 'Download';

async function note(item, words) {
  if (item.incognito) return; // private stays private
  const { trail = [] } = await chrome.storage.session.get('trail');

  await chrome.storage.session.set({ trail: [{ name: nameOf(item), words }, ...trail].slice(0, 5) });
}

const WHY = {
  key: 'Chrome kept it. You held the skip key.',
  google: 'Chrome is fetching it, because Google wants it that way. VDM lists it and files it.',
  other: 'Another extension started it, so Chrome is fetching it. VDM lists it and files it.',
  saved: 'Chrome saved it itself. VDM lists it.',
  off: 'Chrome kept it. Takeover is switched off.',
  form: 'Chrome is fetching it, because the site made it on the spot. VDM lists it and files it.',
  silent: 'Chrome kept it. VDM didn\'t answer.'
};

const search = async id => (await chrome.downloads.search({ id }))[0];

const talk = (port, message) => new Promise((done, fail) => {
  port.onMessage.addListener(function hear(reply) { port.onMessage.removeListener(hear); done(reply); });
  port.onDisconnect.addListener(() => fail(new Error('VDM hung up')));
  port.postMessage({ sent: Date.now(), ...message });
});

async function obey(item, act, paused) {
  if (act === 'cancel') await chrome.downloads.cancel(item.id);
  if (act === 'pause' && !item.paused) await chrome.downloads.pause(item.id);
  if (act === 'run' && item.paused && paused) await chrome.downloads.resume(item.id); // only undo our own pause

  return act === 'pause';
}

const short = url => /^https?:|^blob:/.test(url) ? url : url.slice(0, 60); // data links hold whole files

// VDM moved the file, so Chrome's entry is stale
const tidy = async (item, reply) => { if (reply?.ok) await chrome.downloads.erase({ id: item.id }); };

// lists the browser's download in VDM, live
async function follow(first) {
  const key = crypto.randomUUID(), port = chrome.runtime.connectNative(HOST), wake = true;
  let item = first, paused = false;

  try {
    // in: still coming, out: here or lost
    while (item?.state === 'in_progress') {
      const reply = await talk(port, { do: 'follow', wake, key, name: nameOf(item), url: short(item.url), size: item.totalBytes, done: item.bytesReceived });
      if (!reply.ok) throw new Error(reply.why);
      paused = await obey(item, reply.why, paused);
      await new Promise(done => setTimeout(done, 700));
      item = await search(first.id);
    }

    if (item?.state === 'complete' && item.exists) await tidy(item, await talk(port, { do: 'arrive', wake, key, path: item.filename, url: short(item.url) })); else await talk(port, { do: 'lost', key });
    await leftover(first.id, false);
  } catch (error) { debug('stopped following', error.message); }
  finally { port.disconnect(); following.delete(first.id); }

  if ((await search(first.id))?.state === 'complete') await sortLate(first.id); // finished while nobody listened
}

async function sortLate(id) {
  if (!await leftover(id, false)) return;
  const item = await search(id);

  if (item?.state === 'complete' && item.exists) await tidy(item, await vdm({ do: 'sort', wake: true, path: item.filename, url: short(item.url) }));
}

async function keepInChrome(item, words) {
  await leftover(item.id, true);
  following.add(item.id);
  if (words) await note(item, words);
  await vdm({ do: 'hello', wake: true }); // sets the bubble
  follow(item);
}

async function offer(item) {
  const link = item.finalUrl || item.url, { takeover } = await settings();

  if (item.byExtensionId === chrome.runtime.id) return keepInChrome(item); // reason is noted already
  if (Date.now() < skipUntil) { skipUntil = 0; await bubble(true); return note(item, WHY.key); }
  if (!takeover) return note(item, WHY.off);
  if (item.byExtensionId) return keepInChrome(item, WHY.other);
  if (GOOGLE.test(new URL(link).hostname)) return keepInChrome(item, WHY.google);
  if (!/^https?:/.test(link) || posted.has(link)) return keepInChrome(item, WHY.form);

  const size = item.fileSize > 0 ? item.fileSize : item.totalBytes;
  const reply = await vdm({ do: 'take', wake: true, ...await pack(posted.has(item.url) ? link : item.url, item.referrer, { finalUrl: link, size, mime: item.mime }, item.incognito ? '1' : '0') });

  if (reply?.ok) {
    await chrome.downloads.cancel(item.id);
    await chrome.downloads.erase({ id: item.id });
    badge('✓', '#4A93A9');
    return note(item, 'VDM has it.');
  }

  if (reply?.why === 'off') return note(item, WHY.off);
  if (reply) return keepInChrome(item, `Chrome is fetching it. VDM lists it and files it. ${reply.why === 'late' ? 'The site was too slow for VDM.' : reply.why}`);
  await leftover(item.id, true);
  return note(item, WHY.silent);
}

async function force({ url, referrer, name }) {
  const reply = await vdm({ do: 'take', force: true, wake: true, ...await pack(url, referrer, { name }) });

  await note({ url, filename: name }, reply?.ok ? 'VDM has it.' : reply ? `Chrome took it. ${reply.why}` : WHY.silent);
  if (reply?.ok) badge('✓', '#4A93A9'); else await chrome.downloads.download({ url }); // never lose the click
  return reply;
}

async function send(items) {
  const packed = await Promise.all(items.map(i => pack(i.url, i.referrer, { name: i.name })));

  return vdm({ do: 'queue', wake: true, items: packed });
}

// headers only, the body is never read
async function reachable(url) {
  const stop = new AbortController();

  try {
    const reply = await fetch(url, { credentials: 'include', signal: stop.signal });
    return reply.ok && !reply.headers.get('content-type')?.startsWith('text/html');
  } catch (error) { debug('not reachable', error.message); return false; }
  finally { stop.abort(); }
}

async function hear(message) {
  // in: message kind, out: its answer
  switch (message.do) {
    case 'skip': skipUntil = Date.now() + 10000; return true;
    case 'force': return force(message);
    case 'send': return send(message.items);
    case 'reachable': return reachable(message.url);
    case 'ask': return vdm(message.ask);
    default: return null;
  }
}

// saved pages skip the naming step
async function net(id) {
  if (named.has(id)) return;
  const item = await search(id), { takeover } = await settings();

  if (!item || !takeover || item.state === 'interrupted') return;
  if (item.state === 'in_progress' && !item.filename) { setTimeout(net, 1500, id); return; } // Chrome is still asking you
  if (item.state === 'in_progress') { await keepInChrome(item, WHY.saved); return; }
  await leftover(id, true);
  await note(item, WHY.saved);
  await sortLate(id);
}

chrome.downloads.onCreated.addListener(item => setTimeout(net, 1500, item.id));

chrome.downloads.onDeterminingFilename.addListener((item, suggest) => {
  named.add(item.id);
  offer(item).catch(error => debug('offer failed', error.message)).finally(() => { try { suggest(); } catch (error) { debug('already gone', error.message); } });

  return true; // Chrome waits for suggest
});

// warnings need Chrome's own buttons
chrome.downloads.onChanged.addListener(({ id, danger, state }) => {
  if (danger && !['safe', 'accepted'].includes(danger.current)) risky.add(id); else if (!danger && !state) return;
  if (state || ['safe', 'accepted'].includes(danger?.current)) risky.delete(id);
  if (risky.size) bubble(true);
});

chrome.downloads.onChanged.addListener(change => { if (change.state?.current === 'complete' && !following.has(change.id)) sortLate(change.id); });

chrome.webRequest.onBeforeRequest.addListener(ask => {
  const now = Date.now();

  if (ask.method !== 'GET') posted.set(ask.url, now);
  for (const [url, when] of posted) if (now - when > 60000) posted.delete(url); // in: old entries, out: forgotten
}, { urls: ['<all_urls>'], types: ['main_frame', 'sub_frame', 'other'] });

chrome.runtime.onMessage.addListener((message, sender, reply) => {
  if (sender.id !== chrome.runtime.id || (message.do === 'ask' && !sender.url?.startsWith(chrome.runtime.getURL('')))) return false; // pages don't touch settings
  hear(message).then(reply, () => reply(null));

  return true; // answer comes later
});

// tabs opened before the extension need keys too
chrome.runtime.onInstalled.addListener(async () => {
  const tabs = await chrome.tabs.query({ url: ['http://*/*', 'https://*/*'] });

  for (const { id } of tabs) chrome.scripting.executeScript({ target: { tabId: id, allFrames: true }, files: ['rules.js', 'keys.js'] }).catch(error => debug('tab skipped', error.message)); // in: each open tab, out: keys work
});

vdm({ do: 'hello' });
