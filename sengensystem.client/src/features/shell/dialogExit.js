/* Closing animation for every dialog. A dialog leaves the page the moment its component unmounts,
   which gives React no time to play anything. So when a .modal-overlay is taken out of the page, a
   still copy of it is put back in its place, plays the closing animation (index.css, .is-closing),
   and is removed. The copy is inert: it takes no clicks or focus and screen readers skip it.

   One observer covers all of them, the shared SetupModal, the confirm boxes and the page's own
   dialogs alike, so no dialog needs code of its own. It stands aside when the person turned dialog
   animations off or asked for reduced motion (Settings, or the device's own setting). */

const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
const LONGEST_MS = 900; // the slowest closing speed plus room; the copy never outstays this

// How far each scrolled box inside an open dialog is scrolled. A box taken out of the page reads 0,
// so the positions are noted as the person scrolls, for the copy to show the same place.
const scrolled = new WeakMap();

function animating() {
    const root = document.documentElement.dataset;
    return root.dialogAnim !== 'none' && root.motion !== 'reduced' && !reducedMotion.matches;
}

function playClosing(overlay) {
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

    document.body.appendChild(copy);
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
        if (box instanceof Element && box.closest('.modal-overlay')) scrolled.set(box, box.scrollTop);
    }, { capture: true, passive: true });

    new MutationObserver(records => {
        if (!animating()) return;
        for (const record of records) {
            record.removedNodes.forEach(node => {
                if (node instanceof Element && node.classList.contains('modal-overlay')
                    && !node.classList.contains('is-closing') && !node.isConnected) {
                    playClosing(node);
                }
            });
        }
    }).observe(document.body, { childList: true, subtree: true });
}
