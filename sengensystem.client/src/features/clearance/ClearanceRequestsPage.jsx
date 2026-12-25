import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import ClearanceHolds from './ClearanceHolds';
import { listClearanceRequests, decideClearances } from './api';
import { QuickNotes } from './QuickNotes';
import { REASONS, addNote } from './noteTexts';
import { notifySuccess, notifyError } from '../shell/notify';
import { StatusChip, Modal } from '../ojt/shared';
import { fmtWhen } from '../ojt/format';
import '../registration/registration.css';
import '../ojt/ojt.css';

/* The Academic Head approves clearance requests (CLR-18/19); approving opens the clearance on the
   student's account with its signatures in order. Several can be decided at once. */

const TABS = [
    { value: 'Requested', label: 'Waiting' },
    { value: 'Open', label: 'Approved' },
    { value: 'Declined', label: 'Declined' },
    { value: 'Holds', label: 'Cannot enroll yet' }
];

export default function ClearanceRequestsPage() {
    const [params] = useSearchParams();
    const [status, setStatus] = useState(params.get('tab') === 'holds' ? 'Holds' : 'Requested');
    const [data, setData] = useState(null);
    const [selected, setSelected] = useState([]);
    const [declining, setDeclining] = useState(false);
    const [remark, setRemark] = useState('');
    const [busy, setBusy] = useState(false);
    const [reload, setReload] = useState(0);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await listClearanceRequests(status === 'Holds' ? 'Requested' : status);
                if (active) { setData(result); setSelected([]); }
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [status, reload]);

    async function decide(action, ids = selected) {
        setBusy(true);
        try {
            const result = await decideClearances(ids, action, action === 'decline' ? remark : null);
            notifySuccess(result.message);
            setDeclining(false);
            setRemark('');
            setReload(v => v + 1);
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    const rows = data?.requests ?? [];
    const toggle = (id) => setSelected(s => s.includes(id) ? s.filter(x => x !== id) : [...s, id]);

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>Clearance requests</h2>
                    <p className="reg-sub">{data?.semester ?? '—'}. Approving opens the student’s clearance for signing.</p>
                </div>
            </header>

            {data && data.periodSet === false && <div className="sx-note">The clearance period for this term has not been set. Ask the School Admin to set it under Clearance setup.</div>}

            {(data?.unstaffedOffices ?? []).length > 0 && (
                <div className="sx-note is-danger">
                    No one can sign today at: {data.unstaffedOffices.join(', ')}. Students will stop there. Ask the School Admin to assign a signatory under Clearance setup.
                </div>
            )}

            <div className="sx-tabs" role="tablist">
                {TABS.map(t => (
                    <button key={t.value} type="button" role="tab" className="sx-tab" aria-selected={status === t.value} onClick={() => setStatus(t.value)}>{t.label}</button>
                ))}
            </div>

            {status === 'Holds' && <ClearanceHolds />}

            {status === 'Requested' && rows.length > 0 && (
                <div className="sx-bulkbar">
                    <label className="sx-check" style={{ margin: 0 }}>
                        <input type="checkbox" checked={selected.length === rows.length && rows.length > 0}
                            onChange={e => setSelected(e.target.checked ? rows.map(r => r.id) : [])} />
                        Select all
                    </label>
                    <button type="button" className="btn btn-primary btn-sm" disabled={busy || selected.length === 0} onClick={() => decide('approve')}>
                        Approve {selected.length || ''}
                    </button>
                    <button type="button" className="btn btn-sm" disabled={busy || selected.length === 0} onClick={() => setDeclining(true)}>Decline…</button>
                </div>
            )}

            {status !== 'Holds' && <div className="card reg-table-wrap">
                <table className="reg-table">
                    <thead>
                        <tr>
                            {status === 'Requested' && <th className="sx-table-check" />}
                            <th>Student</th><th>Program</th><th>Requested</th><th>Open deficiencies</th><th>Status</th>
                        </tr>
                    </thead>
                    <tbody>
                        {!data && <tr><td colSpan={6} className="reg-empty"><span className="loading-later">Loading…</span></td></tr>}
                        {data && rows.length === 0 && <tr><td colSpan={6} className="reg-empty">No clearance requests with this status.</td></tr>}
                        {rows.map(r => (
                            <tr key={r.id}>
                                {status === 'Requested' && (
                                    <td><input type="checkbox" aria-label={`Select ${r.name}`} checked={selected.includes(r.id)} onChange={() => toggle(r.id)} /></td>
                                )}
                                <td><strong>{r.name}</strong><span className="reg-when">{r.studentNumber}</span></td>
                                <td>{r.program} · Year {r.yearLevel}{r.type && <span className="reg-when">{r.type}</span>}{r.hasOjt && <span className="reg-when">on OJT this term</span>}</td>
                                <td>{fmtWhen(r.requestedAtUtc)}</td>
                                <td>{r.openDeficiencies > 0 ? <span className="chip chip-danger">{r.openDeficiencies}</span> : '—'}</td>
                                <td>
                                    <StatusChip status={r.status} />
                                    {r.declineReason && <span className="reg-when sx-wrap">{r.declineReason}</span>}
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>}

            {declining && (
                <Modal title={`Decline ${selected.length} request(s)`} onClose={() => setDeclining(false)} footer={<>
                    <button type="button" className="btn btn-ghost" onClick={() => setDeclining(false)}>Cancel</button>
                    <button type="button" className="btn btn-danger" disabled={busy || remark.trim().length < 3} onClick={() => decide('decline')}>Decline</button>
                </>}>
                    <p className="modal-hint">The student sees this remark and can request again.</p>
                    <div className="field">
                        <label htmlFor="dec-remark">Remark</label>
                        <QuickNotes notes={REASONS.decline} onPick={n => setRemark(r => addNote(r, n.message))} label="Quick reasons" />
                        <textarea id="dec-remark" value={remark} onChange={e => setRemark(e.target.value)} />
                    </div>
                </Modal>
            )}
        </div>
    );
}
