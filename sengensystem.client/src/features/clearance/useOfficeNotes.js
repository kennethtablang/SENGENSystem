import { useEffect, useState } from 'react';
import { listTemplates } from './api';
import { readyMade } from './noteTexts';

/* Loads an office's quick notes once: its saved ones and what it often writes. `notesFor(use)` merges them
   with the ready-made notes: saved first, then often used, then ready-made, without repeating a title or a text. */
export function useOfficeNotes(office) {
    const [server, setServer] = useState({ templates: [], recent: [] });
    const [reload, setReload] = useState(0);

    useEffect(() => {
        let active = true;
        listTemplates(office.id).then(r => { if (active) setServer({ templates: r.templates, recent: r.recent ?? [] }); }).catch(() => {});
        return () => { active = false; };
    }, [office.id, reload]);

    function notesFor(use) {
        const seen = new Set();
        const keep = (n) => { // one button per title and per text: the office's own wording replaces a ready-made one
            const key = n.title.toLowerCase();
            if (seen.has(n.message) || seen.has(key)) return false;
            seen.add(n.message); seen.add(key); return true;
        };
        return [
            ...server.templates.filter(t => t.use === use).map(t => ({ ...t, source: 'saved' })),
            ...server.recent.filter(t => t.use === use).map(t => ({ ...t, source: 'often' })),
            ...readyMade(office.kind, use).map(t => ({ ...t, source: 'ready' }))
        ].filter(keep);
    }
    return { notesFor, refresh: () => setReload(v => v + 1) };
}
