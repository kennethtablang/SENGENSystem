import { useEffect, useState } from 'react';
import { clearanceOverview, exportClearanceOverview, waiveItem, reverseItem, revokeCertificate, downloadCertificate } from './api';
import { useAuth } from '../auth/useAuth';
import { notifySuccess, notifyError } from '../shell/notify';
import { StatusChip, Modal, Drawer } from '../ojt/shared';
import { fmtWhen, humanize } from '../ojt/format';
import { rowProps } from '../shell/rowProps';
import { SortHeader, Pagination } from '../shell/tableControls';
import { useTableControls } from '../shell/useTableControls';
import '../registration/registration.css';
import '../ojt/ojt.css';

/* Every clearance this term, where it stands and what is still open (CLR-16/17, INT-06). The
   School Admin can also waive or reverse an office's sign-off and revoke a certificate (CLR-31/32),
   each with a reason that is audited. */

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
                    <input type="search" placeholder="Search name or student number" value={q} onChange={e => setQ(e.target.value)} aria-label="Search" />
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
                        {!data && <tr><td colSpan={5} className="reg-empty">Loading…</td></tr>}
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

            {row && <RowDrawer row={row} isAdmin={isAdmin} onClose={() => setOpenRow(null)} onChanged={() => setReload(v => v + 1)} />}
        </div>
    );
}

function RowDrawer({ row, isAdmin, onClose, onChanged }) {
    const [action, setAction] = useState(null);
    const [reason, setReason] = useState('');
    const [busy, setBusy] = useState(false);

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
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    const titles = { waive: 'Waive this office’s sign-off', reverse: 'Reverse this sign-off', revoke: 'Revoke the certificate' };

    return (
        <Drawer title={row.name} subtitle={`${row.studentNumber} · ${row.program}${row.type ? ` · ${row.type}` : ''}`} onClose={onClose}>
            <p><StatusChip status={row.status} /> {row.isLate && <span className="sx-flag">Late</span>}</p>
            {row.items.length > 0 && (
                <ul className="sx-punches">
                    {row.items.map(i => (
                        <li key={i.id}>
                            <span>
                                <strong>{i.office}</strong>
                                {i.signedBy && <span className="sx-muted"> · {i.signedBy}</span>}
                                {i.waiveReason && <span className="reg-when">Waived: {i.waiveReason}</span>}
                            </span>
                            <span>
                                <StatusChip status={i.status} />
                                {isAdmin && row.status === 'Open' && !['Signed', 'Waived'].includes(i.status) && (
                                    <button type="button" className="link-btn" onClick={() => setAction({ kind: 'waive', id: i.id })}> Waive</button>
                                )}
                                {isAdmin && row.status === 'Open' && ['Signed', 'Waived'].includes(i.status) && (
                                    <button type="button" className="link-btn" onClick={() => setAction({ kind: 'reverse', id: i.id })}> Reverse</button>
                                )}
                            </span>
                        </li>
                    ))}
                </ul>
            )}
            {row.certificate && (
                <section className="card sx-card" style={{ marginTop: '1rem' }}>
                    <div className="sx-card-head">
                        <h3>Certificate <span className="sx-mono">{row.certificate.referenceNo}</span></h3>
                        {row.certificate.revoked ? <span className="chip chip-danger">Revoked</span> : <span className="chip chip-green">Valid</span>}
                    </div>
                    <p className="sx-muted">Issued {fmtWhen(row.certificate.issuedAtUtc)}{row.certificate.revokeReason && ` · ${row.certificate.revokeReason}`}</p>
                    <div className="sx-actions">
                        <button type="button" className="btn btn-sm" onClick={() => downloadCertificate(row.certificate.id, row.certificate.referenceNo).catch(e => notifyError(e.message))}>Download PDF</button>
                        {isAdmin && !row.certificate.revoked && (
                            <button type="button" className="btn btn-sm btn-danger" onClick={() => setAction({ kind: 'revoke', id: row.certificate.id })}>Revoke…</button>
                        )}
                    </div>
                </section>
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
                        <textarea id="ov-reason" value={reason} onChange={e => setReason(e.target.value)} />
                    </div>
                </Modal>
            )}
        </Drawer>
    );
}
