import { useCallback, useRef } from 'react';
import { motionEase, motionMs, reducedMotion } from './motion';

/* Rows that glide to their new place when the list changes under them: an approved request leaves
   and the ones below move up, a new student joins the queue and fades in, the queue refresh moves
   someone ahead. Put the returned ref on a <tbody> (or any list) whose children have stable React
   keys. It animates transform and opacity only (FLIP), never blocks a click, and a change that
   comes mid-glide carries on from where the row is.

   What stays instant, because it is something people do over and over: sorting and paging. The
   hook tells them apart by what happened: if the rows that stayed changed order, or most of the
   rows are new, it is a sort or a new page, and the rows just appear in place. Nothing moves under
   reduced motion, on the first fill of the list, or in a list longer than LIMIT rows. */

const LIMIT = 60;

function layoutTops(list) {
    const tops = new Map();
    for (const row of list.children) tops.set(row, row.offsetTop);
    return tops;
}

function currentShift(row) {
    const t = getComputedStyle(row).transform;
    if (!t || t === 'none') return 0;
    const m = t.match(/matrix\(([^)]+)\)/);
    return m ? parseFloat(m[1].split(',')[5]) || 0 : 0;
}

function glide(list, before) {
    const rows = [...list.children];
    const after = layoutTops(list);
    if (reducedMotion() || rows.length > LIMIT || before.size === 0) return after;

    const stayed = rows.filter(r => before.has(r));
    const fresh = rows.length - stayed.length;
    // A sort: the rows that stayed are in a different order. A new page: most rows are new.
    const order = [...before.keys()].filter(r => r.parentNode === list);
    const reordered = stayed.some((r, i) => order[i] !== r);
    if (reordered || fresh > rows.length / 2) return after;

    const duration = motionMs('--dur-move');
    const easing = motionEase('--ease-move');
    for (const row of rows) {
        if (!before.has(row)) {
            row.animate([{ opacity: 0 }, { opacity: 1 }], { duration: motionMs('--dur-pop'), easing: motionEase('--ease-out') });
            continue;
        }
        // Where the row is seen now (its old place plus any glide under way), against where it belongs.
        const from = before.get(row) + currentShift(row) - after.get(row);
        if (Math.abs(from) < 1) continue;
        row.getAnimations().forEach(a => a.cancel());
        row.animate([{ transform: `translateY(${from}px)` }, { transform: 'none' }], { duration, easing });
    }
    return after;
}

export function useRowGlide() {
    const stopRef = useRef(null);
    return useCallback(list => {
        stopRef.current?.();
        stopRef.current = null;
        if (!list || typeof list.animate !== 'function' || typeof MutationObserver === 'undefined') return;
        let tops = layoutTops(list);
        let filled = list.children.length > 1;
        const watch = new MutationObserver(() => {
            // The first time the list fills (loading row replaced by data), nothing glides.
            if (!filled) { tops = layoutTops(list); filled = list.children.length > 1; return; }
            tops = glide(list, tops);
        });
        watch.observe(list, { childList: true });
        stopRef.current = () => watch.disconnect();
    }, []);
}
