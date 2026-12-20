import { useState } from 'react';

/* Ticking rows of a paged table to act on them together. The selection is a Map of id → name and is
   kept across pages and filters, so a list can be built over the whole queue and the confirmation can
   name students who are on another page. `canPick` says which rows may be ticked; the server checks
   every one again. */
export function useBulkSelection(pageRows, canPick, nameOf) {
    const [selecting, setSelecting] = useState(false);
    const [selected, setSelected] = useState(() => new Map());

    const pickable = pageRows.filter(canPick);
    const allPicked = pickable.length > 0 && pickable.every(r => selected.has(r.id));

    const change = (rows, on) => setSelected(prev => {
        const next = new Map(prev);
        for (const r of rows) {
            if (on) next.set(r.id, nameOf(r));
            else next.delete(r.id);
        }
        return next;
    });

    return {
        selecting,
        selected,
        pickableCount: pickable.length,
        allPicked,
        start: () => { setSelected(new Map()); setSelecting(true); },
        stop: () => { setSelected(new Map()); setSelecting(false); },
        toggle: (row) => change([row], !selected.has(row.id)),
        togglePage: () => change(pickable, !allPicked)
    };
}

/** "Ana Cruz, Ben Reyes and 4 more", for the confirmation. */
export function namesOf(selected) {
    const names = [...selected.values()];
    return names.slice(0, 5).join(', ') + (names.length > 5 ? ` and ${names.length - 5} more` : '');
}

/** The result of a bulk run as an alert: how many went through, then each skipped student and why. */
export function bulkAlert(result, verb) {
    const skipped = result.outcomes.filter(o => !o.done);
    return {
        ok: result.doneCount > 0,
        text: `${verb} ${result.doneCount} student${result.doneCount === 1 ? '' : 's'}`
            + (skipped.length > 0 ? ` · ${skipped.length} skipped.` : '.'),
        reasons: skipped.map(o => `${o.studentNumber ? `${o.studentNumber} · ` : ''}${o.fullName}: ${o.reason}`)
    };
}
