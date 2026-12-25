/* Closing animation for every dialog, drawer and header menu. Each leaves the page the moment its
   component unmounts, which gives React no time to play anything. So when one is taken out of the
   page, a still copy of it is put back in its place, plays the closing animation (.is-closing in
   index.css and ojt.css), and is removed. The copy is inert: it takes no clicks or focus and screen
   readers skip it, so the page is usable at once and a new one can open over it.

   One observer covers all of them, the shared SetupModal, the confirm boxes, the side drawers and
   the page's own dialogs alike, so none needs code of its own. Dialogs and drawers stand aside when
   the person turned dialog animations off (Settings). Under reduced motion the copy fades briefly
   instead of moving (motion.css). */

const LONGEST_MS = 900; // the slowest closing speed plus room; the copy never outstays this

// Shown over the whole page: the copy goes back on <body>. Menus are placed against the button
// they hang from, so their copy goes back into the same parent, where the original was.
const OVERLAYS = ['modal-overlay', 'sx-drawer-backdrop'];
const MENUS = ['user-menu-drop', 'notif-drop'];
const SCROLLERS = '.modal-overlay, .sx-drawer-backdrop';

// How far each scrolled box inside an open dialog is scrolled. A box taken out of the page reads 0,
// so the positions are noted as the person scrolls, for the copy to show the same place.
const scrolled = new WeakMap();

function kind(node) {
    if (!(node instanceof Element) || node.classList.contains('is-closing')) return null;
    if (OVERLAYS.some(c => node.classList.contains(c))) return 'overlay';
    if (MENUS.some(c => node.classList.contains(c))) return 'menu';
    return null;
}

function playClosing(overlay, parent, before) {
    const copy = overlay.cloneNode(true);
    const from = [overlay, ...overlay.querySelectorAll('*')];
    const to = [copy, ...copy.querySelectorAll('*')];

    // A copy keeps the markup but not what was typed or chosen, so those are carried over.
    from.forEach((node, i) => {
        const twin = to[i];
        if (node instanceof HTMLInputElement) { twin.value = node.value; twin.checked = node.checked; }
        else if (node instanceof HTMLTextAreaElement) twin.value = node.value;
        else if (node instanceof HTMLSelectElement) twin.selectedIndex = node.selectedIndex;
    });

    // Not a dialog any more: nothing should find it, focus it or read it out.
    copy.classList.add('is-closing');
    copy.setAttribute('aria-hidden', 'true');
    copy.inert = true;
    to.forEach(node => {
        node.removeAttribute('id');
        node.removeAttribute('aria-modal');
        if (/^(dialog|alertdialog)$/.test(node.getAttribute('role') ?? '')) node.removeAttribute('role');
    });

    if (parent) parent.insertBefore(copy, before?.parentNode === parent ? before : null);
    else document.body.appendChild(copy);
    from.forEach((node, i) => { if (scrolled.has(node)) to[i].scrollTop = scrolled.get(node); });

    let gone = false;
    const remove = () => { if (!gone) { gone = true; copy.remove(); } };
    copy.addEventListener('animationend', event => { if (event.target === copy) remove(); });
    setTimeout(remove, LONGEST_MS);
}

let installed = false;

export function installDialogExit() {
    if (installed || typeof MutationObserver === 'undefined') return;
    installed = true;

    document.addEventListener('scroll', event => {
        const box = event.target;
        if (box instanceof Element && box.closest(SCROLLERS)) scrolled.set(box, box.scrollTop);
    }, { capture: true, passive: true });

    new MutationObserver(records => {
        const dialogsAnimate = document.documentElement.dataset.dialogAnim !== 'none';
        for (const record of records) {
            record.removedNodes.forEach(node => {
                const what = kind(node);
                if (!what || node.isConnected) return;
                if (what === 'overlay' && dialogsAnimate) playClosing(node);
                // A menu whose header went too (signing out, a new page layout) has nowhere to close.
                if (what === 'menu' && record.target.isConnected) playClosing(node, record.target, record.nextSibling);
            });
        }
    }).observe(document.body, { childList: true, subtree: true });
}
