/* SEN-GEN accessibility check (WCAG 2.1 AA, the parts a script can see).

   How to run it: sign in, open a page, open the browser's developer tools (F12), and paste this
   whole file into the Console. It prints a table of what it found on the page as it is now, and
   returns the list. Run it again after opening a dialog or a tab to check that too.

   What it checks:
     1.1.1  images have alt text
     1.4.3  text contrast (4.5:1, or 3:1 for large text), against what is really painted under the
            text, including the sliding highlight of tabs and choices (shell/useTabGlide)
     3.1.1  the page has a language
     3.3.2  form fields have a label (a placeholder alone is not one)
     4.1.1  ids are not repeated
     4.1.2  buttons and links have a name
   What it cannot check: whether the reading order and wording make sense, text over pictures or
   gradients (skipped), and how a screen reader announces the page. Those need a person.

   Last run (24 Dec 2026): every sidebar page of every role, 0 problems; see
   src/assets/RequirementsSpecifications.md (NFR, accessibility). */
// A small WCAG 2.1 AA check run inside the page. Returns [{rule, where, detail}] for what is on screen now.
(() => {
  const out = [], seen = new Set();
  const visible = el => { const r = el.getBoundingClientRect(); const s = getComputedStyle(el); return r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none' && +s.opacity !== 0; };
  const where = el => { const id = el.id ? '#' + el.id : ''; const cls = (el.className && typeof el.className === 'string') ? '.' + el.className.trim().split(/\s+/).slice(0, 2).join('.') : ''; const txt = (el.innerText || el.value || el.getAttribute('placeholder') || '').trim().slice(0, 40); return `${el.tagName.toLowerCase()}${id}${cls}${txt ? ` "${txt}"` : ''}`; };
  const add = (rule, el, detail = '') => { const k = rule + '|' + where(el) + '|' + detail; if (seen.has(k)) return; seen.add(k); out.push({ rule, where: where(el), detail }); };
  const name = el => {
    const l = el.getAttribute('aria-label') || '';
    const lb = el.getAttribute('aria-labelledby'); const lt = lb ? lb.split(/\s+/).map(i => document.getElementById(i)?.innerText || '').join(' ') : '';
    const t = (el.innerText || '').trim(); const ti = el.getAttribute('title') || '';
    const img = [...el.querySelectorAll('img[alt], svg[aria-label]')].map(i => i.getAttribute('alt') || i.getAttribute('aria-label')).join(' ');
    return (l || lt || t || ti || img).trim();
  };
  // 4.1.2 buttons and links have a name
  for (const el of document.querySelectorAll('button, a[href], [role=button], [role=tab], [role=link]')) if (visible(el) && !name(el)) add('control without a name (4.1.2)', el);
  // 1.3.1 / 3.3.2 form fields have a label
  for (const el of document.querySelectorAll('input, select, textarea')) {
    if (!visible(el) || ['hidden', 'submit', 'button'].includes(el.type) || el.closest('[aria-hidden="true"]')) continue;
    const labelled = el.getAttribute('aria-label') || el.getAttribute('aria-labelledby') || el.closest('label') || (el.id && document.querySelector(`label[for="${CSS.escape(el.id)}"]`)) || el.getAttribute('title');
    if (!labelled) add('field without a label (3.3.2)', el, el.getAttribute('placeholder') ? 'placeholder only' : '');
  }
  // 1.1.1 images
  for (const el of document.querySelectorAll('img')) if (visible(el) && !el.hasAttribute('alt')) add('image without alt (1.1.1)', el);
  // 4.1.1 duplicate ids
  const ids = {}; for (const el of document.querySelectorAll('[id]')) ids[el.id] = (ids[el.id] || 0) + 1;
  for (const [id, n] of Object.entries(ids)) if (n > 1) add('duplicate id (4.1.1)', document.getElementById(id), `${n} times`);
  // 3.1.1 page language
  if (!document.documentElement.lang) add('page without lang (3.1.1)', document.documentElement);
  // 1.4.3 contrast of text
  const rgb = c => {
    let m = c.match(/rgba?\(([^)]+)\)/);
    if (m) { const p = m[1].split(/[ ,/]+/).filter(Boolean).map(Number); return { r: p[0], g: p[1], b: p[2], a: p.length > 3 ? p[3] : 1 }; }
    m = c.match(/color\(srgb ([^)]+)\)/); // what color-mix() computes to
    if (m) { const p = m[1].split(/[ /]+/).filter(Boolean).map(Number); return { r: p[0] * 255, g: p[1] * 255, b: p[2] * 255, a: p.length > 3 ? p[3] : 1 }; }
    return null;
  };
  const lum = ({ r, g, b }) => { const f = v => { v /= 255; return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }; return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b); };
  const mix = (fg, bg) => ({ r: fg.r * fg.a + bg.r * (1 - fg.a), g: fg.g * fg.a + bg.g * (1 - fg.a), b: fg.b * fg.a + bg.b * (1 - fg.a), a: 1 });
  // What is painted under the text: the elements at its centre, top first (this sees a sliding highlight
  // that is a sibling, not a parent), composited down to the first opaque one.
  const bgOf = el => {
    const r = el.getBoundingClientRect(); const x = r.left + Math.min(r.width / 2, 8), y = r.top + r.height / 2;
    const stack = document.elementsFromPoint(x, y); const layers = [];
    if (!stack.length) return null; // outside the window: nothing to sample
    if (stack[0] && stack[0] !== el && !el.contains(stack[0]) && !stack[0].contains(el)) return null; // covered by something else: not seen
    // Sliding highlights (shell/useTabGlide) let the pointer through, so elementsFromPoint misses them.
    const glide = [...document.querySelectorAll('.tab-glide:not(.is-hidden), .nav-glide')].find(g => { const q = g.getBoundingClientRect(); return x >= q.left && x <= q.right && y >= q.top && y <= q.bottom; });
    if (glide) { const gi = stack.findIndex(e => e.contains(glide)); if (gi >= 0) stack.splice(gi, 0, glide); else stack.unshift(glide); }
    for (const e of stack) {
      if (e !== el && el.contains(e)) continue;
      const s = getComputedStyle(e);
      if (s.backgroundImage !== 'none') return null; // gradients and images: cannot tell
      const c = rgb(s.backgroundColor); if (c && c.a > 0) { layers.push(c); if (c.a >= 1) break; }
    }
    let bg = { r: 255, g: 255, b: 255, a: 1 };
    for (const c of layers.reverse()) bg = mix(c, bg);
    return bg;
  };
  const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  const done = new Set();
  for (let n; (n = walker.nextNode());) {
    const el = n.parentElement; if (!el || done.has(el) || !n.textContent.trim() || !visible(el)) continue; done.add(el);
    { const r = el.getBoundingClientRect(); if (r.bottom < 0 || r.top > innerHeight || r.right < 0 || r.left > innerWidth) continue; } // off screen: nothing under it to sample
    if (el.closest('[aria-hidden="true"], .sr-only, svg, option')) continue;
    const s = getComputedStyle(el); let fg = rgb(s.color); if (!fg) continue;
    const bg = bgOf(el); if (!bg) continue;
    if (fg.a < 1) fg = mix(fg, bg);
    const L1 = lum(fg), L2 = lum(bg), ratio = (Math.max(L1, L2) + 0.05) / (Math.min(L1, L2) + 0.05);
    const size = parseFloat(s.fontSize), bold = +s.fontWeight >= 700, large = size >= 24 || (bold && size >= 18.66);
    const need = large ? 3 : 4.5;
    if (el.closest('button:disabled, [aria-disabled="true"], input:disabled')) continue; // disabled controls are exempt
    if (ratio < need) add('low text contrast (1.4.3)', el, `${ratio.toFixed(2)}:1, needs ${need}:1, ${s.color} on rgb(${Math.round(bg.r)},${Math.round(bg.g)},${Math.round(bg.b)}), ${size}px`);
  }
  console.table(out);
  return out;
})()
