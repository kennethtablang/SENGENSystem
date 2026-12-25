import { useEffect, useState } from 'react';
import { listOjtNotes } from './api';
import { OJT_NOTES } from './ojtNoteTexts';

/* The OJT reviewers' quick notes for one box: saved first, then often written, then ready-made,
   one button per title and per text (a saved note replaces a ready-made one with its title). */
export function useOjtNotes() {
    const [server, setServer] = useState({ notes: [], recent: [] });
    const [reload, setReload] = useState(0);

    useEffect(() => {
        let active = true;
        listOjtNotes().then(r => { if (active) setServer({ notes: r.notes, recent: r.recent ?? [] }); }).catch(() => {});
        return () => { active = false; };
    }, [reload]);

    function notesFor(use) {
        if (!use) return [];
        const seen = new Set();
        const keep = (n) => {
            const key = n.title.toLowerCase();
            if (seen.has(n.message) || seen.has(key)) return false;
            seen.add(n.message); seen.add(key); return true;
        };
        return [
            ...server.notes.filter(n => n.use === use).map(n => ({ ...n, source: 'saved' })),
            ...server.recent.filter(n => n.use === use).map(n => ({ ...n, source: 'often' })),
            ...(OJT_NOTES[use] ?? []).map(n => ({ ...n, source: 'ready' }))
        ].filter(keep);
    }
    return { notesFor, refresh: () => setReload(v => v + 1) };
}
