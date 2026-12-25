import { useEffect, useState } from 'react';
import { clearanceOverview, clearanceProgress, exportClearanceOverview, waiveItem, reverseItem, revokeCertificate, downloadCertificate } from './api';
import { QuickNotes } from './QuickNotes';
import { REASONS, addNote } from './noteTexts';
import { useAuth } from '../auth/useAuth';
import { notifySuccess, notifyError } from '../shell/notify';
import { StatusChip, Modal } from '../ojt/shared';
import { fmtWhen, fmtDate, humanize } from '../ojt/format';
import { rowProps } from '../shell/rowProps';
import { SortHeader, Pagination } from '../shell/tableControls';
import { useTableControls } from '../shell/useTableControls';
import '../registration/registration.css';
import '../ojt/ojt.css';

/* Every clearance this term, where it stands and what is still open (CLR-16/17, INT-06). Search a
   student and open their row to see their progress: what they still have to do, each office's step
   with its hold note, and every deficiency with the office's notes. The School Admin can also waive
   or reverse an office's sign-off and revoke a certificate (CLR-31/32), each with a reason that is
   audited. */

const FILTERS = [
    ['All', 'All'], ['Requested', 'Requested'], ['Open', 'In progress'], ['FullyCleared', 'Fully Cleared'],
    ['WithDeficiencies', 'With deficiencies'], ['Late', 'Late'], ['Declined', 'Declined']
];

export default function ClearanceOverviewPage() {
    const { user } = useAuth();
    const isAdmin = user.role === 'SchoolAdmin' || user.role === 'SuperAdmin';
    const [semesterId, setSemesterId] = useState('');
    const [status, setStatus] = useState('All');
    const [q, setQ] = useState('');
    const [data, setData] = useState(null);
    const [openRow, setOpenRow] = useState(null);
    const [reload, setReload] = useState(0);

    useEffect(() => {
        let active = true;
        const timer = setTimeout(async () => {
            try {
                const result = await clearanceOverview({ semesterId, status, q });
                if (active) setData(result);
            } catch (err) {
                notifyError(err.message);
            }
        }, q ? 250 : 0);
        return () => { active = false; clearTimeout(timer); };
    }, [semesterId, status, q, reload]);

    const table = useTableControls(data?.rows, {
        columns: {
            name: r => r.name, signed: r => (r.total ? r.signed / r.total : null), office: r => r.currentOffice,
            deficiencies: r => r.openDeficiencies.length, status: r => humanize(r.status)
        }
    });
    const row = openRow && data?.rows.find(r => r.id === openRow);

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>Clearance status</h2>
                    <p className="reg-sub">{data?.semester ?? '—'}{data && !data.periodSet && ' · the clearance period is not set yet'}</p>
                    <p className="reg-sub">Search a student and open their row to see what they still have to do and each office’s notes.</p>
                </div>
                <div className="reg-controls" style={{ margin: 0 }}>
                    {(data?.semesters?.length ?? 0) > 1 && (
                        <label className="reg-filter">
                            <span>Term</span>
                            <select value={semesterId || data.semesterId || ''} onChange={e => setSemesterId(e.target.value)}>
                                {data.semesters.map(s => <option key={s.id} value={s.id}>{s.name}{s.isActive ? ' (active)' : ''}</option>)}
                            </select>
                        </label>
                    )}
                    <button type="button" className="btn btn-ghost btn-sm" disabled={!data?.rows?.length}
                        onClick={() => exportClearanceOverview({ semesterId, status, q }).catch(e => notifyError(e.message))}>
                        Export to Excel
                    </button>
                </div>
            </header>

            {data?.counts && (
                <div className="sx-stats">
                    <div className="sx-stat"><strong>{data.counts.requested}</strong><span>Waiting for approval</span></div>
                    <div className="sx-stat"><strong>{data.counts.open}</strong><span>In progress</span></div>
                    <div className="sx-stat"><strong>{data.counts.fullyCleared}</strong><span>Fully Cleared</span></div>
                    <div className="sx-stat"><strong>{data.averageDaysToClear ?? '—'}</strong><span>Average days to clear</span></div>
                </div>
            )}

            {data && (data.pendingByOffice?.length > 0 || data.commonDeficiencies?.length > 0) && (
                <div className="sx-grid2">
                    <section className="card sx-card">
                        <h3>Waiting at each office</h3>
                        <ul className="sx-punches">
                            {data.pendingByOffice.map(p => <li key={p.office}><span>{p.office}</span><strong>{p.count}</strong></li>)}
                        </ul>
                    </section>
                    <section className="card sx-card">
                        <h3>Most common deficiencies</h3>
                        <ul className="sx-punches">
                            {data.commonDeficiencies.map(c => <li key={c.category}><span>{c.category}</span><strong>{c.count}</strong></li>)}
                        </ul>
                    </section>
                </div>
            )}

            <div className="sx-toolbar">
                <div className="sx-tabs" role="tablist">
                    {FILTERS.map(([v, l]) => (
                        <button key={v} type="button" role="tab" className="sx-tab" aria-selected={status === v} onClick={() => setStatus(v)}>{l}</button>
                    ))}
                </div>
                <div className="reg-search">
                    <input type="search" placeholder="Search a student’s name or number" value={q} onChange={e => setQ(e.target.value)} aria-label="Search" />
                </div>
            </div>

            <div className="card reg-table-wrap">
                <table className="reg-table">
                    <thead><tr>
                        <SortHeader label="Student" sortKey="name" sort={table.sort} onSort={table.toggleSort} />
                        <SortHeader label="Signatures" sortKey="signed" sort={table.sort} onSort={table.toggleSort} />
                        <SortHeader label="Now at" sortKey="office" sort={table.sort} onSort={table.toggleSort} />
                        <SortHeader label="Open deficiencies" sortKey="deficiencies" sort={table.sort} onSort={table.toggleSort} />
                        <SortHeader label="Status" sortKey="status" sort={table.sort} onSort={table.toggleSort} />
                    </tr></thead>
                    <tbody>
                        {!data && <tr><td colSpan={5} className="reg-empty"><span className="loading-later">Loading…</span></td></tr>}
                        {data && data.rows.length === 0 && <tr><td colSpan={5} className="reg-empty">No clearances in this view.</td></tr>}
                        {table.pageRows.map(r => (
                            <tr key={r.id} {...rowProps(() => setOpenRow(r.id))}>
                                <td><strong>{r.name}</strong><span className="reg-when">{r.studentNumber} · {r.program}{r.type && ` · ${r.type}`}</span></td>
                                <td className="sx-mono">{r.total ? `${r.signed} / ${r.total}` : '—'}</td>
                                <td>{r.currentOffice ? <>{r.currentOffice} <StatusChip status={r.currentStatus} /></> : '—'}</td>
                                <td>
                                    {r.openDeficiencies.length === 0 ? '—' : r.openDeficiencies.map((d, i) => (
                                        <span key={i} className="reg-when">{d.office}: {d.category}</span>
                                    ))}
                                </td>
                                <td>
                                    <StatusChip status={r.status} />
                                    {r.isLate && <span className="sx-flag">Late</span>}
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
                <Pagination {...table} />
            </div>

            {row && <StudentProgress row={row} isAdmin={isAdmin} onClose={() => setOpenRow(null)} onChanged={() => setReload(v => v + 1)} />}
        </div>
    );
}

function StudentProgress({ row, isAdmin, onClose, onChanged }) {
    const [progress, setProgress] = useState(null);
    const [loadError, setLoadError] = useState('');
    const [refresh, setRefresh] = useState(0);
    const [action, setAction] = useState(null);
    const [reason, setReason] = useState('');
    const [busy, setBusy] = useState(false);

    useEffect(() => {
        let active = true;
        clearanceProgress(row.id)
            .then(p => { if (active) { setProgress(p); setLoadError(''); } })
            .catch(e => { if (active) setLoadError(e.message); });
        return () => { active = false; };
    }, [row.id, refresh]);

    async function go() {
        setBusy(true);
        try {
            const fn = action.kind === 'waive' ? () => waiveItem(action.id, reason)
                : action.kind === 'reverse' ? () => reverseItem(action.id, reason)
                    : () => revokeCertificate(action.id, reason);
            const result = await fn();
            notifySuccess(result.message);
            setAction(null);
            setReason('');
            onChanged();
            setRefresh(v => v + 1);
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    const titles = { waive: 'Waive this office’s sign-off', reverse: 'Reverse this sign-off', revoke: 'Revoke the certificate' };
    const p = progress;
    const certificate = p?.certificate;
    const openDefs = p ? p.deficiencies.filter(d => d.isOpen) : [];
    const pastDefs = p ? p.deficiencies.filter(d => !d.isOpen) : [];

    return (
        <Modal wide title={row.name} onClose={onClose}>
            <div className="cp-head">
                <span className="sx-muted">{row.studentNumber} · {row.program}{p?.student.yearLevel ? ` · Year ${p.student.yearLevel}` : ''}{row.type ? ` · ${row.type}` : ''}</span>
                <span className="cp-head-status">
                    <StatusChip status={row.status} />
                    {(p?.isLate ?? row.isLate) && <span className="sx-flag">Late</span>}
                    {p && p.total > 0 && <span className="cp-count">{p.signed} of {p.total} signed</span>}
                </span>
            </div>

            {loadError && <div className="alert" role="alert">{loadError}</div>}
            {!p && !loadError && <p className="reg-empty">Loading the student’s progress…</p>}

            {p && (
                <>
                    <section className="cp-section">
                        <h3 className="cp-title">Still to do</h3>
                        {p.toDo.length === 0 ? (
                            <p className="cp-done">
                                {p.status === 'FullyCleared'
                                    ? `Nothing. Fully cleared${p.completedAtUtc ? ` on ${fmtWhen(p.completedAtUtc)}` : ''}.`
                                    : 'Nothing is waiting on the student right now.'}
                            </p>
                        ) : (
                            <ol className="cp-todo">
                                {p.toDo.map((t, i) => (
                                    <li key={i} className={`cp-todo-${t.kind}`}>
                                        <span>{t.text}</span>
                                        {t.dueDate && <span className="cp-due">Due {fmtDate(t.dueDate)}</span>}
                                    </li>
                                ))}
                            </ol>
                        )}
                        {p.status === 'Open' && <p className="cp-note">The clearance period closes {fmtDate(p.closeDate)}.</p>}
                    </section>

                    {p.steps.length > 0 && (
                        <section className="cp-section">
                            <h3 className="cp-title">Signatures</h3>
                            <ol className="cp-steps">
                                {p.steps.map(s => (
                                    <li key={s.itemId} className={`cp-step is-${s.status.toLowerCase()}`}>
                                        <div className="cp-step-row">
                                            <strong>{s.office}</strong>
                                            <span className="cp-step-status">
                                                <StatusChip status={s.status} />
                                                {isAdmin && p.status === 'Open' && !['Signed', 'Waived'].includes(s.status) && (
                                                    <button type="button" className="link-btn" onClick={() => setAction({ kind: 'waive', id: s.itemId })}>Waive</button>
                                                )}
                                                {isAdmin && p.status === 'Open' && ['Signed', 'Waived'].includes(s.status) && (
                                                    <button type="button" className="link-btn" onClick={() => setAction({ kind: 'reverse', id: s.itemId })}>Reverse</button>
                                                )}
                                            </span>
                                        </div>
                                        {s.signedBy && <p className="cp-step-meta">Signed by {s.signedBy}{s.signedAtUtc && `, ${fmtWhen(s.signedAtUtc)}`}</p>}
                                        {s.waiveReason && <p className="cp-step-meta">Waived: {s.waiveReason}</p>}
                                        {s.queueNo != null && <p className="cp-step-meta">Queue number {s.queueNo}</p>}
                                        {s.hold && (
                                            <blockquote className="cp-hold">
                                                <span className="cp-hold-label">{s.office}’s note</span>
                                                {s.hold.message}
                                                <span className="cp-hold-meta">
                                                    {[s.hold.heldBy, s.hold.heldAtUtc && fmtWhen(s.hold.heldAtUtc), s.hold.dueDate && `settle by ${fmtDate(s.hold.dueDate)}`]
                                                        .filter(Boolean).join(' · ')}
                                                </span>
                                            </blockquote>
                                        )}
                                    </li>
                                ))}
                            </ol>
                        </section>
                    )}

                    <section className="cp-section">
                        <h3 className="cp-title">Office notes and deficiencies</h3>
                        {p.notesLimited && (
                            <p className="cp-note">You see the full notes of the offices you sign for. Ask the other offices, or the Academic Head, for theirs.</p>
                        )}
                        {p.deficiencies.length === 0 ? (
                            <p className="cp-done">No office has posted a deficiency for this student this term.</p>
                        ) : (
                            <div className="cp-defs">
                                {[...openDefs, ...pastDefs].map(d => (
                                    <article key={d.id} className={`cp-def${d.isOpen ? ' is-open' : ''}`}>
                                        <div className="cp-step-row">
                                            <strong>{d.office}: {d.category}{d.amount != null && ` · ₱${Number(d.amount).toLocaleString('en-PH', { minimumFractionDigits: 2 })}`}</strong>
                                            <StatusChip status={d.status} />
                                        </div>
                                        {d.details && <p>{d.details}</p>}
                                        <dl className="cp-def-notes">
                                            {d.howToSettle && <><dt>How to settle</dt><dd>{d.howToSettle}</dd></>}
                                            {d.dueDate && <><dt>Due</dt><dd>{fmtDate(d.dueDate)}</dd></>}
                                            {d.proofNote && <><dt>Student’s note</dt><dd>{d.proofNote}</dd></>}
                                            {d.reviewRemarks && <><dt>Office’s remarks</dt><dd>{d.reviewRemarks}</dd></>}
                                            <dt>Posted</dt><dd>{fmtWhen(d.postedAtUtc)}{d.resolvedAtUtc && `; closed ${fmtWhen(d.resolvedAtUtc)}`}</dd>
                                        </dl>
                                    </article>
                                ))}
                            </div>
                        )}
                    </section>

                    {certificate && (
                        <section className="cp-section">
                            <h3 className="cp-title">Certificate</h3>
                            <div className="cp-step-row">
                                <span><span className="sx-mono">{certificate.referenceNo}</span> <span className="sx-muted">issued {fmtWhen(certificate.issuedAtUtc)}{certificate.revokeReason && ` · ${certificate.revokeReason}`}</span></span>
                                {certificate.revoked ? <span className="chip chip-danger">Revoked</span> : <span className="chip chip-green">Valid</span>}
                            </div>
                            <div className="sx-actions">
                                <button type="button" className="btn btn-sm" onClick={() => downloadCertificate(certificate.id, certificate.referenceNo).catch(e => notifyError(e.message))}>Download PDF</button>
                                {isAdmin && !certificate.revoked && (
                                    <button type="button" className="btn btn-sm btn-danger" onClick={() => setAction({ kind: 'revoke', id: certificate.id })}>Revoke…</button>
                                )}
                            </div>
                        </section>
                    )}
                </>
            )}

            {action && (
                <Modal title={titles[action.kind]} onClose={() => setAction(null)} footer={<>
                    <button type="button" className="btn btn-ghost" onClick={() => setAction(null)}>Cancel</button>
                    <button type="button" className={`btn ${action.kind === 'waive' ? 'btn-primary' : 'btn-danger'}`} disabled={busy || reason.trim().length < 5} onClick={go}>Confirm</button>
                </>}>
                    <p className="modal-hint">
                        {action.kind === 'reverse' && 'This office and every later office must sign again. After final approval, revoke the certificate instead. '}
                        The reason is recorded in the audit log and shown to the student.
                    </p>
                    <div className="field">
                        <label htmlFor="ov-reason">Reason</label>
                        <QuickNotes notes={REASONS[action.kind]} onPick={n => setReason(r => addNote(r, n.message))} label="Quick reasons" />
                        <textarea id="ov-reason" value={reason} onChange={e => setReason(e.target.value)} />
                    </div>
                </Modal>
            )}
        </Modal>
    );
}
