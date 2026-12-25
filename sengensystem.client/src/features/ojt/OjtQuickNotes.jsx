import { useState } from 'react';
import { saveOjtNote, deleteOjtNote } from './api';
import { notifyError, notifySuccess } from '../shell/notify';

const SOURCE = { saved: 'Saved by the OJT reviewers', often: 'Often written lately', ready: 'Ready-made' };

/* Buttons that fill a review box with a note in one click. A saved note has a × to delete it. */
export function OjtQuickNotes({ notes, onPick, onChanged }) {
    if (!notes.length) return null;

    async function remove(n) {
        try {
            await deleteOjtNote(n.id);
            notifySuccess(`Quick note “${n.title}” deleted.`);
            onChanged?.();
        } catch (err) {
            notifyError(err.message);
        }
    }

    return (
        <div className="sx-quick" role="group" aria-label="Quick notes">
            <span className="sx-quick-label">Quick notes</span>
            {notes.map(n => (
                <span key={`${n.source}-${n.title}`} className="sx-quick-item">
                    <button type="button" className={`sx-quick-note is-${n.source}`}
                        title={`${SOURCE[n.source]}${n.times ? `, for ${n.times} students` : ''}: ${n.message}`} onClick={() => onPick(n)}>
                        {n.title}
                    </button>
                    {n.source === 'saved' && (
                        <button type="button" className="sx-quick-x" aria-label={`Delete quick note ${n.title}`} title="Delete this quick note" onClick={() => remove(n)}>×</button>
                    )}
                </span>
            ))}
        </div>
    );
}

/* "Save as a quick note" under a review box, for the Academic Head and every OJT Coordinator. */
export function SaveOjtNote({ use, text, onSaved }) {
    const [open, setOpen] = useState(false);
    const [title, setTitle] = useState('');
    const [busy, setBusy] = useState(false);
    if (!use || (text ?? '').trim().length < 5) return null;

    async function save() {
        setBusy(true);
        try {
            notifySuccess((await saveOjtNote({ use, title, message: text.trim() })).message);
            setOpen(false);
            setTitle('');
            onSaved?.();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    if (!open) return <button type="button" className="link-btn sx-quick-save" onClick={() => setOpen(true)}>Save as a quick note</button>;
    return (
        <div className="sx-quick-save-row">
            <input aria-label="Quick note title" placeholder="Short title, e.g. Journal too short" maxLength={100} value={title} onChange={e => setTitle(e.target.value)} />
            <button type="button" className="btn btn-sm btn-primary" disabled={busy || !title.trim()} onClick={save}>Save</button>
            <button type="button" className="btn btn-sm btn-ghost" onClick={() => setOpen(false)}>Cancel</button>
        </div>
    );
}
