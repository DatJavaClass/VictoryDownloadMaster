/* File Name: rules | Creator: VDM | Associated Files: picker, keys | Exposed Vars: None | Exposed Funcs: vdmRules.find, vdmRules.under | Desc: Finds the original behind a picture. DeviantArt has its own rule, everything else gets the general one. Only takes what the site offers this user. */
globalThis.vdmRules ??= (() => {
  const PICTURE = /\.(jpe?g|png|gif|webp|avif|bmp|tiff?|svg)$/i;
  const HINTS = ['data-original', 'data-full', 'data-full-src', 'data-large', 'data-zoom-image', 'data-hires', 'data-src']; // common lazy loaders

  const full = (url, base = location.href) => { if (!url) return null; try { const link = new URL(url, base); return /^https?:$/.test(link.protocol) ? link.href : null; } catch { return null; } };

  const isPicture = url => !!url && PICTURE.test(new URL(url).pathname);

  const fetchPage = async url => { const reply = await fetch(url, { credentials: 'same-origin' }); if (!reply.ok) throw new Error(`page said ${reply.status}`); return reply.text(); };

  const measure = url => new Promise(done => {
    const probe = new Image();

    probe.onload = () => done({ url, width: probe.naturalWidth, height: probe.naturalHeight });
    probe.onerror = () => done(null);
    setTimeout(done, 15000, null);
    probe.src = url;
  });

  const biggest = found => found.filter(Boolean).sort((a, b) => b.width * b.height - a.width * a.height)[0];

  function deviation(html, id) {
    const state = /window\.__INITIAL_STATE__\s*=\s*JSON\.parse\("([\s\S]*?)"\);/.exec(html);

    if (!state) throw new Error('page has no details');
    const all = JSON.parse(JSON.parse(`"${state[1].replace(/\\'/g, "'")}"`))['@@entities'];
    return { art: all.deviation[id], extra: all.deviationExtended?.[id] };
  }

  async function deviantArt(page) {
    const id = /-(\d+)$/.exec(new URL(page).pathname)[1], { art, extra } = deviation(await fetchPage(page), id);
    const { baseUri, prettyName, token = [], types = [] } = art.media, original = extra?.originalFile, offered = extra?.download;
    const type = baseUri.split('.').pop(), name = `${prettyName}.${type}`;

    if (offered && await chrome.runtime.sendMessage({ do: 'reachable', url: offered.url })) return { url: offered.url, name, width: offered.width, height: offered.height, whole: true, expires: true };

    const shown = types.filter(t => t.t === 'fullview' || t.t === 'preview').sort((a, b) => b.w * b.h - a.w * a.h)[0];
    if (!shown) throw new Error('no picture offered');
    const key = token[shown.r] ?? token[0], url = baseUri + (shown.c ?? '').replace('<prettyName>', prettyName) + (key ? `?token=${key}` : '');
    const whole = original ? shown.w >= original.width && shown.h >= original.height : !shown.c;
    const note = offered ? 'The artist offers the original, but this browser couldn\'t get it. Signed in to DeviantArt?' : 'The artist doesn\'t offer the original.';

    return { url, name: shown.c ? `${prettyName}.${/\.(\w+)$/.exec(shown.c)?.[1] ?? type}` : name, width: shown.w, height: shown.h, whole, note: whole ? '' : note, best: original };
  }

  const fromSet = set => (set ?? '').split(/,\s+/).map(part => part.trim().split(/\s+/)[0]).filter(Boolean);

  async function behind(page) {
    const doc = new DOMParser().parseFromString(await fetchPage(page), 'text/html');
    const links = [...doc.querySelectorAll('a[href]')].filter(a => a.hasAttribute('download') || /original|full.?(size|res)|download/i.test(a.textContent)).map(a => full(a.getAttribute('href'), page)).filter(isPicture);

    return [...links, full(doc.querySelector('meta[property="og:image"]')?.content, page)].filter(Boolean).slice(0, 6);
  }

  async function general(picture, src, page) {
    const sets = [picture.srcset, ...[...picture.closest('picture')?.querySelectorAll('source') ?? []].map(s => s.srcset)].flatMap(fromSet);
    const linked = isPicture(page) ? page : null, near = [linked, src, ...sets, ...HINTS.map(h => picture.getAttribute(h))].map(u => u && full(u)).filter(Boolean);
    const shown = await measure(src), best = biggest(await Promise.all([...new Set(near)].map(measure)));

    if (linked && best?.url === linked) return { ...best, whole: true };
    if (!page || linked) return { ...best, whole: !!best };

    const deeper = new URL(page).origin === location.origin ? biggest(await Promise.all((await behind(page).catch(() => [])).map(measure))) : null;
    const top = biggest([best, deeper]), grew = top && shown && top.width * top.height > shown.width * shown.height * 1.2;
    return { ...top, whole: !!grew, note: grew ? '' : 'This looks like a smaller version. Open its page and pick it there for the original.' };
  }

  async function find(picture, src) {
    const page = full(picture.closest('a[href]')?.href), art = [page, location.href].find(u => u && /(^|\.)deviantart\.com$/.test(new URL(u).hostname) && /\/art\/[^/]+-\d+$/.test(new URL(u).pathname));

    if (art) return { ...await deviantArt(art), again: () => deviantArt(art), page: art };
    const found = await general(picture, src, page === location.href ? null : page);
    if (!found.url) throw new Error('nothing to download');
    return { ...found, page: location.href };
  }

  const backdrop = node => /url\("?(https?:[^")]+)/.exec(getComputedStyle(node).backgroundImage)?.[1];

  const covers = (node, x, y) => { const box = node.getBoundingClientRect(); return x >= box.left && x <= box.right && y >= box.top && y <= box.bottom; };

  function under(x, y, host, path = []) {
    const hidden = [...document.images].filter(i => covers(i, x, y)); // glass panes hide some

    // in: top element, out: first picture
    for (const node of [...path.filter(n => n instanceof HTMLImageElement), ...document.elementsFromPoint(x, y), ...hidden]) {
      if (node === host) return null;
      const src = node instanceof HTMLImageElement ? node.currentSrc || node.src : backdrop(node), box = node.getBoundingClientRect();
      if (src && /^https?:/.test(src) && box.width >= 40 && box.height >= 40) return { node, src, box };
    }

    return null;
  }

  return { find, under };
})();
