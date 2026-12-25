import { useEffect, useState } from 'react';
import { allowEnrollment, listClearanceHolds, withdrawEnrollment } from './api';
import { QuickNotes } from './QuickNotes';
import { REASONS, addNote } from './noteTexts';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { TableSearch, Pagination } from '../shell/tableControls';
import { useServerTable } from '../shell/useServerTable';
import { Modal } from '../ojt/shared';
import { fmtWhen } from '../ojt/format';

/* Students who cannot move to the active term because an earlier clearance is not finished, and the
   Academic Head's permission to enroll anyway: one student or several, for this term only. */
export default function ClearanceHolds() {
    const [view, setView] = useState('blocked');
    const [data, setData] = useState(null);
    const [selected, setSelected] = useState([]);
    const [allowing, setAllowing] = useState(null);
    const [reason, setReason] = useState('');
    const [busy, setBusy] = useState(false);
    const [reload, setReload] = useState(0);
    const [typed, setTyped] = useState('');
    const [search, setSearch] = useState('');
    const table = useServerTable({ rows: data?.students ?? [], total: data?.total ?? 0, search });

    // Ask the server once the typing stops.
    useEffect(() => {
        const timer = setTimeout(() => setSearch(typed.trim()), 300);
        return () => clearTimeout(timer);
    }, [typed]);

    useEffect(() => {
        let active = true;
        listClearanceHolds({ view, ...table.query })
            .then(result => { if (active) { setData(result); setSelected([]); } })
            .catch(err => notifyError(err.message));
        return () => { active = false; };
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [view, table.queryKey, reload]);

    async function run(action) {
        setBusy(true);
        try {
            const result = await action();
            notifySuccess(result.message);
            setReload(v => v + 1);
            return true;
        } catch (err) {
            notifyError(err.message);
            return false;
        } finally {
            setBusy(false);
        }
    }

    async function allow() {
        if (await run(() => allowEnrollment(allowing, reason))) { setAllowing(null); setReason(''); }
    }

    async function withdraw(student) {
        const ok = await confirmAction({
            title: `Withdraw the permission of ${student.name}?`,
            message: 'They cannot enlist in more subjects until the clearance is finished. Subjects they already have are kept.',
            confirmLabel: 'Withdraw'
        });
        if (ok) run(() => withdrawEnrollment(student.id));
    }

    const rows = data?.students ?? [];
    const blocked = view === 'blocked';
    const toggle = id => setSelected(s => s.includes(id) ? s.filter(x => x !== id) : [...s, id]);

    return (
        <>
            <p className="sx-muted" style={{ marginBottom: '0.8rem' }}>
                A student with an unfinished clearance from an earlier term cannot activate, be authorized, or enlist for {data?.semester ?? 'this term'}.
                You can allow a student for this term only. The clearance stays open and must still be finished.
            </p>
            <div className="sx-toolbar">
                <label className="reg-filter">
                    <span>Show</span>
                    <select value={view} onChange={e => { setView(e.target.value); table.setPage(1); }}>
                        <option value="blocked">Cannot enroll ({data?.blockedCount ?? 0})</option>
                        <option value="allowed">Allowed by you ({data?.allowedCount ?? 0})</option>
                    </select>
                </label>
                <TableSearch value={typed} onChange={setTyped} placeholder="Name or student no." label="Find a student" />
            </div>

            {blocked && rows.length > 0 && (
                <div className="sx-bulkbar">
                    <label className="sx-check" style={{ margin: 0 }}>
                        <input type="checkbox" checked={selected.length === rows.length} onChange={e => setSelected(e.target.checked ? rows.map(r => r.id) : [])} />
                        Select this page
                    </label>
                    <button type="button" className="btn btn-primary btn-sm" disabled={busy || selected.length === 0} onClick={() => setAllowing(selected)}>
                        Allow {selected.length || ''} to enroll…
                    </button>
                </div>
            )}

            <div className="card reg-table-wrap">
                <table className="reg-table">
                    <thead>
                        <tr>
                            {blocked && <th className="sx-table-check" />}
                            <th>Student</th><th>Program</th><th>Unfinished clearance</th>{!blocked && <th>Allowed</th>}<th />
                        </tr>
                    </thead>
                    <tbody>
                        {!data && <tr><td colSpan={5} className="reg-empty"><span className="loading-later">Loading…</span></td></tr>}
                        {data && rows.length === 0 && (
                            <tr><td colSpan={5} className="reg-empty">{search ? 'No student matches.' : blocked ? 'No one is blocked. Every earlier clearance is finished or allowed.' : 'You have allowed no one this term.'}</td></tr>
                        )}
                        {rows.map(r => (
                            <tr key={r.id}>
                                {blocked && <td><input type="checkbox" aria-label={`Select ${r.name}`} checked={selected.includes(r.id)} onChange={() => toggle(r.id)} /></td>}
                                <td>
                                    <strong>{r.name}</strong><span className="reg-when">{r.studentNumber}</span>
                                    {r.activationWaiting && <span className="chip chip-yellow">Waiting to activate</span>}
                                </td>
                                <td>{r.program} · Year {r.yearLevel}</td>
                                <td>
                                    {r.unfinished.length === 0 ? <span className="sx-muted">Finished since</span>
                                        : r.unfinished.map(u => <div key={u.what}>{u.what}<span className="reg-when sx-wrap">{u.progress}</span></div>)}
                                </td>
                                {!blocked && <td><span className="sx-wrap">{r.allowed?.reason}</span><span className="reg-when">{r.allowed?.by} · {fmtWhen(r.allowed?.atUtc)}</span></td>}
                                <td className="reg-actions">
                                    {blocked
                                        ? <button type="button" className="btn btn-sm" disabled={busy} onClick={() => setAllowing([r.id])}>Allow…</button>
                                        : <button type="button" className="btn btn-ghost btn-sm" disabled={busy} onClick={() => withdraw(r)}>Withdraw…</button>}
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
                <Pagination {...table} />
            </div>

            {allowing && (
                <Modal title={`Allow ${allowing.length === 1 ? rows.find(r => r.id === allowing[0])?.name ?? 'the student' : `${allowing.length} students`} to enroll`}
                    onClose={() => setAllowing(null)} footer={<>
                        <button type="button" className="btn btn-ghost" onClick={() => setAllowing(null)}>Cancel</button>
                        <button type="button" className="btn btn-primary" disabled={busy || reason.trim().length < 5} onClick={allow}>Allow for this term</button>
                    </>}>
                    <p className="modal-hint">This covers {data?.semester} only. The student is told, and the reason is kept in the audit trail.</p>
                    <div className="field">
                        <label htmlFor="hold-reason">Reason</label>
                        <QuickNotes notes={REASONS.allow} onPick={n => setReason(r => addNote(r, n.message))} label="Quick reasons" />
                        <textarea id="hold-reason" value={reason} maxLength={500} onChange={e => setReason(e.target.value)} />
                    </div>
                </Modal>
            )}
        </>
    );
}
