import { useEffect, useState } from 'react';
import { listTermActivations, validateTermActivation, bulkApproveTermActivations } from './api';
import { notifySuccess, notifyError } from '../shell/notify';
import { formatPHT } from './options';
import { useServerTable } from '../shell/useServerTable';
import { SortHeader, Pagination } from '../shell/tableControls';
import { confirmAction, askText } from '../shell/confirm';
import { useBulkSelection, namesOf, bulkAlert } from '../shell/useBulkSelection';
import { BulkBar, BulkHeadCell, BulkCell, BulkResult } from '../shell/BulkBar';
import './registration.css';
import EmptyState from '../shell/EmptyState';
import { QUICK_REASONS } from '../shell/reasonTexts';
import { TableSkeleton } from '../shell/TableSkeleton';
import { useRowGlide } from '../shell/useRowGlide';

/* The sortable columns now live on the server (ListTermActivationsEndpoint) — including the rule
   this list used to encode, that the student is sorted on the number they actually identify
   themselves by, with the internal registration number as the fallback for anyone not yet issued
   one. Sorting here would only have ordered the page it was handed. */

const statusChip = {
    Pending: 'chip chip-muted',
    Validated: 'chip chip-blue',
    Rejected: 'chip chip-yellow'
};

function TermActivationsPage() {
    const rowGlide = useRowGlide(); // rows glide when the queue changes, not when it is sorted or paged
    const [activations, setActivations] = useState([]);
    const [total, setTotal] = useState(0);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);
    const [filter, setFilter] = useState('Pending');
    const [busyId, setBusyId] = useState(null);
    const [reload, setReload] = useState(0);
    const table = useServerTable({
        rows: activations,
        total,
        initialSort: { key: 'requestedAtUtc', dir: 'desc' }
    });
    // FR-SIS-20: approving several at once, where the year level needs no decision.
    const blockedReason = a => (a.status !== 'Pending' ? `Already ${a.status.toLowerCase()}` : a.clearanceBlock || a.bulkBlock);
    const bulk = useBulkSelection(activations, a => !blockedReason(a), a => a.studentName);
    const [bulkBusy, setBulkBusy] = useState(false);
    const [bulkResult, setBulkResult] = useState(null);
    const { selecting } = bulk;

    useEffect(() => {
        let active = true;
        (async () => {
            setLoading(true);
            setError(null);
            try {
                const data = await listTermActivations({ status: filter, forBulk: selecting, ...table.query });
                if (!active) return;
                setActivations(data.activations);
                setTotal(data.total);
            } catch (err) {
                if (active) setError(err.message);
            } finally {
                if (active) setLoading(false);
            }
        })();
        return () => { active = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [filter, table.queryKey, reload, selecting]);

    function startSelecting() {
        setFilter('Pending');
        setBulkResult(null);
        // Until the list is back with what may be ticked, nothing may be.
        setActivations([]);
        setLoading(true);
        bulk.start();
    }

    async function approveSelected() {
        const count = bulk.selected.size;
        if (!(await confirmAction({
            title: `Approve ${count} term activation${count === 1 ? '' : 's'}?`,
            message: `${namesOf(bulk.selected)} will be activated at the year level they confirmed, and emailed.`,
            confirmLabel: `Approve ${count}`
        }))) return;

        setBulkBusy(true);
        try {
            const result = bulkAlert(await bulkApproveTermActivations([...bulk.selected.keys()]), 'Approved');
            setBulkResult(result);
            (result.ok ? notifySuccess : notifyError)(result.text);
            bulk.stop();
            setReload(r => r + 1);
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBulkBusy(false);
        }
    }

    async function act(id, approve) {
        let remarks = null;
        if (!approve) {
            remarks = await askText({
                title: `Reject the request of ${activations.find(a => a.id === id)?.studentName ?? 'this student'}?`,
                message: 'The student is told that the request was not approved, with your reason.',
                label: 'Reason (optional)',
                maxLength: 500,
                suggestions: QUICK_REASONS.rejectActivation,
                confirmLabel: 'Reject',
                danger: true
            });
            if (remarks === null) return; // Cancel rejects nothing
        }
        setBusyId(id);
        setError(null);
        try {
            // The server derives the year level (advance on a new school year, hold within one);
            // omitting it here keeps that derivation authoritative rather than second-guessing it.
            const result = await validateTermActivation(id, { approve, remarks });
            notifySuccess(approve
                ? `Term activation approved — enrolled as ${result.yearLevelLabel}.`
                : 'Term activation rejected.');
            setReload(r => r + 1);
        } catch (err) {
            setError(err.message);
            notifyError(err.message);
        } finally {
            setBusyId(null);
        }
    }

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>Term activations</h2>
                    <p className="reg-sub">
                        Validate returning students' requests to activate for the current term. Approving one
                        emails the student a confirmation and settles the year level they come back into —
                        a student moves up a year when the school year turns over, and stays put within it.
                    </p>
                </div>
                <div className="reg-controls">
                    <label className="reg-filter">
                        <span>Status</span>
                        <select value={filter} onChange={e => setFilter(e.target.value)}>
                            {['Pending', 'Validated', 'Rejected', 'All'].map(s => <option key={s} value={s}>{s}</option>)}
                        </select>
                    </label>
                    {!selecting && (
                        <button className="btn btn-primary" type="button" onClick={startSelecting}
                            title="Approve the requests whose year level matches, all at once">
                            Select several
                        </button>
                    )}
                </div>
            </header>

            {selecting && (
                <BulkBar bulk={bulk} label="Approve several term activations" action="Approve" busyLabel="Approving…"
                    hint="Requests whose year level does not match the record stay one by one."
                    busy={bulkBusy} onRun={approveSelected} />
            )}
            <BulkResult result={bulkResult} />

            {error && <div className="alert" role="alert">{error}</div>}

            {/* Refreshing keeps the rows on screen; only a list with nothing to show yet waits. */}
            {loading && activations.length === 0 ? (
                <TableSkeleton columns={7} />
            ) : activations.length === 0 ? (
                filter === 'Pending' ? (
                    <EmptyState title="No requests waiting">
                        Returning students' requests to activate this term appear here.
                    </EmptyState>
                ) : (
                    <EmptyState icon="listcheck" title={`No ${filter === 'All' ? '' : `${filter.toLowerCase()} `}requests`}>
                        Choose another status to see other requests.
                    </EmptyState>
                )
            ) : (
                <div className="card reg-table-wrap" aria-busy={loading || undefined}>
                    <table className="reg-table">
                        <thead>
                            <tr>
                                <BulkHeadCell bulk={bulk} busy={bulkBusy} label="Select every request on this page that can be approved" />
                                <SortHeader label="Student no." sortKey="studentNumber" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Name" sortKey="studentName" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Program" sortKey="program" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Year level" sortKey="yearLevel" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Term" sortKey="semesterName" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Requested" sortKey="requestedAtUtc" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Status" sortKey="status" sort={table.sort} onSort={table.toggleSort} />
                                <th></th>
                            </tr>
                        </thead>
                        <tbody ref={rowGlide}>
                            {table.pageRows.map(a => (
                                <tr key={a.id} className={bulk.selected.has(a.id) ? 'is-selected' : undefined}>
                                    <BulkCell bulk={bulk} busy={bulkBusy} row={a} name={a.studentName} blocked={blockedReason(a)} />
                                    <td className="reg-mono">
                                        {a.officialStudentNumber || a.registrationNumber}
                                        {!a.officialStudentNumber && (
                                            <span className="reg-provisional" title="A registration number. The official Student ID has not been issued yet.">Reg. no.</span>
                                        )}
                                    </td>
                                    <td>
                                        <strong>{a.lastName || a.studentName}</strong>
                                        {a.lastName && <span className="reg-when">{a.studentName}</span>}
                                    </td>
                                    <td>{a.program}</td>
                                    <td>
                                        {a.yearLevelLabel}
                                        {/* What the student confirmed when they filed. Worth showing only
                                            when it disagrees with the record — that is the request worth
                                            a second look before approving. */}
                                        {a.declaredYearLevel && a.declaredYearLevel !== a.yearLevel ? (
                                            <span className="reg-when">
                                                Student confirmed {a.declaredYearLevelLabel}
                                            </span>
                                        ) : a.status === 'Pending' && (
                                            <span className="reg-when">Advances on approval</span>
                                        )}
                                    </td>
                                    <td>{a.semesterName}</td>
                                    <td className="reg-when">{formatPHT(a.requestedAtUtc)}</td>
                                    <td>
                                        <span className={statusChip[a.status] || 'chip chip-muted'}>{a.status}</span>
                                        {(a.clearanceBlock || (selecting && a.bulkBlock)) && (
                                            <span className="reg-when reg-wrap">{a.clearanceBlock || a.bulkBlock}</span>
                                        )}
                                    </td>
                                    <td className="reg-actions">
                                        {a.status === 'Pending' && (
                                            <>
                                                <button className="btn btn-primary btn-sm" disabled={busyId === a.id || Boolean(a.clearanceBlock)}
                                                    onClick={() => act(a.id, true)}>
                                                    Approve
                                                </button>
                                                <button className="btn btn-ghost btn-sm" disabled={busyId === a.id}
                                                    onClick={() => act(a.id, false)}>
                                                    Reject
                                                </button>
                                            </>
                                        )}
                                    </td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                    <Pagination {...table} />
                </div>
            )}
        </div>
    );
}

export default TermActivationsPage;
