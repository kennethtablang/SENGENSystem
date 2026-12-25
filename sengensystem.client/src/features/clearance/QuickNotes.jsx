import { useState } from 'react';
import { saveTemplate } from './api';
import { fillNote } from './noteTexts';
import { notifyError, notifySuccess } from '../shell/notify';

const SOURCE = { saved: 'Saved by your office', often: 'Often written lately', ready: 'Ready-made' };

/* A row of notes as buttons. Clicking one fills the box with it, with {office} and {item} filled in. */
export function QuickNotes({ notes, values, onPick, label = 'Quick notes' }) {
    if (!notes.length) return null;
    return (
        <div className="sx-quick" role="group" aria-label={label}>
            <span className="sx-quick-label">{label}</span>
            {notes.map(n => {
                const message = fillNote(n.message, values);
                return (
                    <button key={`${n.source}-${n.title}-${n.message}`} type="button" className={`sx-quick-note is-${n.source ?? 'ready'}`}
                        title={`${SOURCE[n.source] ?? SOURCE.ready}${n.times ? `, for ${n.times} students` : ''}: ${message}`}
                        onClick={() => onPick({ ...n, message, howToSettle: n.howToSettle ? fillNote(n.howToSettle, values) : n.howToSettle })}>
                        {n.title}
                    </button>
                );
            })}
        </div>
    );
}

/* "Save as a quick note" under a box: keeps what was typed for the whole office, so nobody types it again. */
export function SaveAsQuickNote({ office, use, text, suggestedTitle = '', onSaved }) {
    const [open, setOpen] = useState(false);
    const [title, setTitle] = useState(suggestedTitle);
    const [busy, setBusy] = useState(false);
    if ((text ?? '').trim().length < 5) return null;

    async function save() {
        setBusy(true);
        try {
            notifySuccess((await saveTemplate({ officeId: office.id, title, message: text.trim(), use })).message);
            setOpen(false);
            onSaved?.();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    if (!open) {
        return <button type="button" className="link-btn sx-quick-save" onClick={() => { setTitle(t => t || suggestedTitle); setOpen(true); }}>Save as a quick note</button>;
    }
    return (
        <div className="sx-quick-save-row">
            <input aria-label="Quick note title" placeholder="Short title, e.g. Unpaid balance" maxLength={100} value={title} onChange={e => setTitle(e.target.value)} />
            <button type="button" className="btn btn-sm btn-primary" disabled={busy || !title.trim()} onClick={save}>Save</button>
            <button type="button" className="btn btn-sm btn-ghost" onClick={() => setOpen(false)}>Cancel</button>
        </div>
    );
}
