import { useEffect, useMemo, useState } from 'react';
import { listApprovals, approveRequest, bulkApprove, rejectRequest, dropSeat, overrideCapacity } from './api';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { confirmsHeavy } from '../settings/prefs';
import { formatPHT } from '../registration/options';
import { useServerTable } from '../shell/useServerTable';
import { SortHeader, Pagination } from '../shell/tableControls';
import '../registration/registration.css';
import './enlistment.css';
import SeatCountCheck from './SeatCountCheck';
import UnitOverloads from './UnitOverloads';
import EmptyState from '../shell/EmptyState';
import QuickReasons from '../shell/QuickReasons';
import { TableSkeleton } from '../shell/TableSkeleton';
import { useRowGlide } from '../shell/useRowGlide';

/* FR-ENL-04: the Registrar's slot-approval queue. Approving consumes a seat (capacity is
   enforced transactionally server-side — 40 per section, FR-ENL-03) and emails the student;
   rejecting records an optional reason and emails it.

   FR-ENL-08: the queue runs hundreds of rows deep in the first days of enlistment, and clicking
   Approve once per row is the bottleneck the Registrar actually feels. Rows are selectable, a whole
   student's load can be taken in one action, and the queue can be swept — but every request in a
   batch still passes the same per-request checks, and anything skipped comes back with its reason
   rather than failing the run. */

const statusChip = {
    Requested: 'chip chip-yellow',
    Approved: 'chip chip-blue',
    Rejected: 'chip chip-muted',
    Cancelled: 'chip chip-muted',
    Dropped: 'chip chip-muted'
};

function ApprovalsPage() {
    const rowGlide = useRowGlide(); // rows glide when the queue changes, not when it is sorted or paged
    const [rows, setRows] = useState([]);
    const [total, setTotal] = useState(0);
    const [pendingCount, setPendingCount] = useState(0);
    const [loading, setLoading] = useState(true);
    const [status, setStatus] = useState('Requested');
    const [search, setSearch] = useState('');
    const [appliedSearch, setAppliedSearch] = useState('');
    const [reload, setReload] = useState(0);
    const [busyId, setBusyId] = useState(null);
    const [rejecting, setRejecting] = useState(null); // { requestId, reason }
    // Releasing a seat already granted — the undo that a rejection cannot be, because rejection
    // only applies to a request still pending.
    const [dropping, setDropping] = useState(null); // { requestId, reason }
    const [capEditing, setCapEditing] = useState(null); // { sectionId, sectionCode, capacity, reason }
    // FR-ENL-20: the institutional seat cap (System parameters). Past it, the cap editor becomes an
    // override: it warns and needs a reason. Only the Registrar may make one; the server enforces it.
    const [capLimit, setCapLimit] = useState(null);
    const [capBusy, setCapBusy] = useState(false);
    const [alert, setAlert] = useState(null);
    // Checked request ids, and the in-flight flag for a batch.
    const [selected, setSelected] = useState(() => new Set());
    const [bulkBusy, setBulkBusy] = useState(false);

    // The server decides the filter, order, and page; `rows` is one page of the queue.
    const table = useServerTable({
        rows,
        total,
        // Oldest request first: an approval queue is worked in the order people joined it.
        initialSort: { key: 'requestedAtUtc', dir: 'asc' },
        search: appliedSearch
    });

    /* Only pending rows can be decided, so only they are selectable — and a selection now lives
       for as long as the page it was made on. It used to survive paging, because every page came
       from one already-fetched list; a page is a fetch now, and carrying ids the table can no
       longer show would mean a "3 selected" count with nothing on screen to match it. Deciding the
       whole backlog at once is what "Approve all pending" is for, and that runs server-side across
       every page of the queue. */
    const pendingRows = useMemo(() => rows.filter(r => r.status === 'Requested'), [rows]);
    const pagePendingRows = pendingRows;
    const selectedPending = useMemo(
        () => pendingRows.filter(r => selected.has(r.requestId)), [pendingRows, selected]);
    const allSelected = pagePendingRows.length > 0
        && pagePendingRows.every(r => selected.has(r.requestId));

    function toggleRow(requestId) {
        setSelected(prev => {
            const next = new Set(prev);
            if (next.has(requestId)) next.delete(requestId); else next.add(requestId);
            return next;
        });
    }

    function toggleAll() {
        setSelected(prev => {
            const next = new Set(prev);
            for (const r of pagePendingRows) {
                if (allSelected) next.delete(r.requestId);
                else next.add(r.requestId);
            }
            return next;
        });
    }

    /** Runs a batch and reports it honestly: how many went through, and why the rest didn't. */
    async function runBulk(payload, describe) {
        setBulkBusy(true);
        setAlert(null);
        try {
            const result = await bulkApprove(payload);
            const skipped = result.outcomes.filter(o => !o.approved);
            const text = result.approvedCount === 0 && skipped.length === 0
                ? 'There was nothing pending to approve.'
                : `Approved ${result.approvedCount} request${result.approvedCount === 1 ? '' : 's'}`
                    + (skipped.length > 0 ? ` · ${skipped.length} skipped.` : '.');
            setAlert({
                kind: skipped.length > 0 && result.approvedCount === 0 ? 'error' : 'success',
                text,
                reasons: skipped.map(o =>
                    `${o.studentNumber} · ${o.subjectCode} (${o.sectionCode}): ${o.reason}`)
            });
            if (result.approvedCount > 0) notifySuccess(text);
            setSelected(new Set());
            setReload(v => v + 1);
        } catch (err) {
            setAlert({ kind: 'error', text: err.message });
            notifyError(err.message);
        } finally {
            setBulkBusy(false);
        }
        return describe;
    }

    async function approveSelected() {
        if (selectedPending.length === 0) return;
        const ok = !confirmsHeavy() || await confirmAction({
            title: `Approve ${selectedPending.length} request${selectedPending.length === 1 ? '' : 's'}?`,
            message: 'Each one takes a seat in its section and emails the student. Requests that would '
                + 'clash with the student’s other classes, or that hit a full section, are skipped and '
                + 'reported back — the rest go through.',
            confirmLabel: `Approve ${selectedPending.length}`
        });
        if (!ok) return;
        await runBulk({ requestIds: selectedPending.map(r => r.requestId) });
    }

    async function approveAllPending() {
        const ok = await confirmAction({
            title: `Approve all ${pendingCount} pending request${pendingCount === 1 ? '' : 's'}?`,
            message: 'This sweeps the whole queue for the active term, oldest request first so the '
                + 'students who queued earliest get the seats. Clashes and full sections are skipped '
                + 'and reported; every approval emails its student and cannot be recalled.',
            confirmLabel: `Approve all ${pendingCount}`
        });
        if (!ok) return;
        await runBulk({ allPending: true });
    }

    /** A student's whole outstanding load in one action — the common case at the window. */
    async function approveStudent(row) {
        const theirs = pendingRows.filter(r => r.studentNumber === row.studentNumber);
        const ok = !confirmsHeavy() || await confirmAction({
            title: `Approve ${row.studentName}'s ${theirs.length} pending request${theirs.length === 1 ? '' : 's'}?`,
            message: 'Approves every subject this student is still waiting on. Anything that clashes '
                + 'with their other classes, or hits a full section, is skipped and reported.',
            confirmLabel: `Approve ${theirs.length}`
        });
        if (!ok) return;
        await runBulk({ requestIds: theirs.map(r => r.requestId) });
    }

    useEffect(() => {
        let active = true;
        (async () => {
            setLoading(true);
            try {
                const data = await listApprovals({ status, ...table.query });
                if (!active) return;
                setRows(data.requests);
                setTotal(data.total);
                // Counted server-side over the whole queue, so this stays the real backlog rather
                // than however many pending rows landed on this page.
                setPendingCount(data.pendingCount);
                setCapLimit(data.sectionCapacityCap ?? null);
                // A fresh set of rows invalidates a selection made against the old one.
                setSelected(new Set());
            } catch (err) {
                if (active) setAlert({ kind: 'error', text: err.message });
            } finally {
                if (active) setLoading(false);
            }
        })();
        return () => { active = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [status, table.queryKey, reload]);

    async function approve(row) {
        setBusyId(row.requestId);
        setAlert(null);
        try {
            const res = await approveRequest(row.requestId);
            const text = `Approved ${res.studentName} into ${res.subjectCode} (${res.sectionCode}) — ` +
                `${res.enrolled}/${res.capacity} seats now taken.`;
            setAlert({ kind: 'success', text });
            notifySuccess(text);
            setReload(v => v + 1);
        } catch (err) {
            setAlert({ kind: 'error', text: err.message });
            notifyError(err.message);
        } finally {
            setBusyId(null);
        }
    }

    async function reject() {
        if (!rejecting) return;
        setBusyId(rejecting.requestId);
        setAlert(null);
        try {
            const res = await rejectRequest(rejecting.requestId, rejecting.reason);
            setAlert({ kind: 'success', text: `Rejected the request of ${res.studentName} for ${res.subjectCode}.` });
            notifySuccess(`Rejected the request of ${res.studentName} for ${res.subjectCode}.`);
            setRejecting(null);
            setReload(v => v + 1);
        } catch (err) {
            setAlert({ kind: 'error', text: err.message });
            notifyError(err.message);
        } finally {
            setBusyId(null);
        }
    }

    // Give an approved seat back to its section (FR-ENL-04). The seat returns to the section's
    // enrolled count, so the row's Enrolled figure — and every report built on it — moves too.
    async function drop() {
        if (!dropping) return;
        setBusyId(dropping.requestId);
        setAlert(null);
        try {
            const res = await dropSeat(dropping.requestId, dropping.reason);
            const text = `Released ${res.studentName}'s seat in ${res.subjectCode} (${res.sectionCode}) — ` +
                `${res.enrolled}/${res.capacity} seats now taken.`;
            setAlert({ kind: 'success', text });
            notifySuccess(text);
            setDropping(null);
            setReload(v => v + 1);
        } catch (err) {
            setAlert({ kind: 'error', text: err.message });
            notifyError(err.message);
        } finally {
            setBusyId(null);
        }
    }

    async function saveCap() {
        if (!capEditing) return;
        const capacity = Number(capEditing.capacity);
        if (!Number.isInteger(capacity) || capacity < 1) {
            setAlert({ kind: 'error', text: 'Enter a whole number of seats (1 or more).' });
            return;
        }
        if (capLimit && capacity > capLimit && !capEditing.reason.trim()) {
            setAlert({ kind: 'error', text: `${capacity} seats is past the ${capLimit}-seat cap. Give a reason for the override.` });
            return;
        }
        setCapBusy(true);
        setAlert(null);
        try {
            const res = await overrideCapacity(capEditing.sectionId, capacity, capEditing.reason);
            const past = [
                res.pastCap ? `past the ${res.institutionalCap}-seat cap` : null,
                res.roomName ? `past ${res.roomName}'s ${res.roomCapacity} seats` : null
            ].filter(Boolean);
            const text = `Raised ${res.sectionCode} to ${res.capacity} seats (${res.enrolled} taken)` +
                (past.length ? `: override ${past.join(' and ')}, recorded in the audit trail.` : '.');
            setAlert({ kind: 'success', text });
            notifySuccess(text);
            setCapEditing(null);
            setReload(v => v + 1);
        } catch (err) {
            setAlert({ kind: 'error', text: err.message });
            notifyError(err.message);
        } finally {
            setCapBusy(false);
        }
    }

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>Enlistment approvals</h2>
                    <p className="reg-sub">
                        Review student slot requests. Approving takes a seat (max 40 per section, enforced at
                        the database) and emails the student; rejections carry your note.
                    </p>
                </div>
                <div className="reg-controls">
                    <form onSubmit={e => { e.preventDefault(); setAppliedSearch(search); }} className="reg-search">
                        <input aria-label="Search student or section"
                            type="search" placeholder="Search student or section…"
                            value={search} onChange={e => setSearch(e.target.value)}
                        />
                    </form>
                    <label className="reg-filter">
                        <span>Status</span>
                        <select value={status} onChange={e => setStatus(e.target.value)}>
                            {['Requested', 'Approved', 'Rejected', 'Cancelled', 'Dropped', 'All'].map(s =>
                                <option key={s} value={s}>{s}</option>)}
                        </select>
                    </label>
                    <span className="chip chip-yellow">{pendingCount} pending</span>
                    <button
                        className="btn btn-primary" type="button"
                        disabled={bulkBusy || pendingCount === 0}
                        title="Approve every pending request in the active term, oldest first"
                        onClick={approveAllPending}
                    >
                        {bulkBusy ? 'Approving…' : (pendingCount > 0 ? `Approve all ${pendingCount}` : 'Approve all')}
                    </button>
                </div>
            </header>

            <SeatCountCheck refreshKey={reload} />
            <UnitOverloads refreshKey={reload} />

            {selectedPending.length > 0 && (
                <div className="enl-bulkbar">
                    <span>
                        <strong>{selectedPending.length}</strong> request{selectedPending.length === 1 ? '' : 's'} selected
                    </span>
                    <button className="btn btn-sm btn-ghost" type="button" onClick={() => setSelected(new Set())}>
                        Clear
                    </button>
                    <button
                        className="btn btn-sm btn-primary" type="button"
                        disabled={bulkBusy} onClick={approveSelected}
                    >
                        {bulkBusy ? 'Approving…' : `Approve ${selectedPending.length}`}
                    </button>
                </div>
            )}

            {alert && (
                <div className={alert.kind === 'success' ? 'alert alert-success' : 'alert'}
                    role={alert.kind === 'success' ? 'status' : 'alert'}>
                    <p>{alert.text}</p>
                    {alert.reasons?.length > 0 && (
                        <ul className="enl-skipped">
                            {alert.reasons.map((r, i) => <li key={i}>{r}</li>)}
                        </ul>
                    )}
                </div>
            )}

            {/* Refreshing keeps the rows on screen; only a list with nothing to show yet waits. */}
            {loading && rows.length === 0 ? (
                <TableSkeleton columns={7} />
            ) : rows.length === 0 ? (
                appliedSearch.trim() ? (
                    <EmptyState icon="listcheck" title="No requests match your search">
                        Check the name or section code, or clear the search.
                    </EmptyState>
                ) : status === 'Requested' ? (
                    <EmptyState title="Nothing waiting for approval">
                        Seat requests appear here as students make them.
                    </EmptyState>
                ) : (
                    <EmptyState icon="listcheck" title="No requests in this view">
                        Choose another status to see other requests.
                    </EmptyState>
                )
            ) : (
                <div className="card reg-table-wrap" aria-busy={loading || undefined}>
                    <table className="reg-table">
                        <thead>
                            <tr>
                                <th className="enl-check-col">
                                    <input
                                        type="checkbox"
                                        aria-label="Select every pending request on this page"
                                        checked={allSelected}
                                        disabled={pagePendingRows.length === 0 || bulkBusy}
                                        onChange={toggleAll}
                                    />
                                </th>
                                <SortHeader label="Student" sortKey="studentName" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Subject" sortKey="subjectCode" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Section" sortKey="sectionCode" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Seats" sortKey="seats" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Requested" sortKey="requestedAtUtc" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Status" sortKey="status" sort={table.sort} onSort={table.toggleSort} />
                                <th></th>
                            </tr>
                        </thead>
                        <tbody ref={rowGlide}>
                            {table.pageRows.map(row => (
                                <tr key={row.requestId} className={selected.has(row.requestId) ? 'is-selected' : undefined}>
                                    <td className="enl-check-col">
                                        {row.status === 'Requested' && (
                                            <input
                                                type="checkbox"
                                                aria-label={`Select ${row.studentName}'s request for ${row.subjectCode}`}
                                                checked={selected.has(row.requestId)}
                                                disabled={bulkBusy}
                                                onChange={() => toggleRow(row.requestId)}
                                            />
                                        )}
                                    </td>
                                    <td>
                                        <strong>{row.studentName}</strong>
                                        <span className="enl-subject-title reg-mono">{row.studentNumber}</span>
                                        {row.status === 'Requested'
                                            && pendingRows.filter(r => r.studentNumber === row.studentNumber).length > 1 && (
                                            <button
                                                className="link-btn" type="button"
                                                disabled={bulkBusy}
                                                title="Approve every subject this student is still waiting on"
                                                onClick={() => approveStudent(row)}
                                            >
                                                Approve all {pendingRows.filter(r => r.studentNumber === row.studentNumber).length}
                                            </button>
                                        )}
                                    </td>
                                    <td>
                                        <strong>{row.subjectCode}</strong>
                                        <span className="enl-subject-title">{row.subjectTitle}</span>
                                        {row.ojtOverlaps.length > 0 && (
                                            <span className="enl-ojt-overlap">OJT duty overlap: {row.ojtOverlaps.join('; ')}</span>
                                        )}
                                    </td>
                                    <td className="reg-mono">{row.sectionCode}</td>
                                    <td>
                                        {capEditing?.sectionId === row.sectionId ? (
                                            <div className="enl-cap-form">
                                                <input
                                                    type="number" min="1" step="1"
                                                    aria-label="New seat capacity"
                                                    value={capEditing.capacity}
                                                    onChange={e => setCapEditing({ ...capEditing, capacity: e.target.value })}
                                                    autoFocus
                                                />
                                                <input
                                                    type="text" maxLength={300}
                                                    placeholder={capLimit && Number(capEditing.capacity) > capLimit
                                                        ? 'Reason for the override (required)' : 'Reason (optional)'}
                                                    value={capEditing.reason}
                                                    onChange={e => setCapEditing({ ...capEditing, reason: e.target.value })}
                                                />
                                                <button className="btn btn-primary" type="button" disabled={capBusy} onClick={saveCap}>
                                                    Save cap
                                                </button>
                                                <button className="btn" type="button" onClick={() => setCapEditing(null)}>Back</button>
                                                {capLimit && Number(capEditing.capacity) > capLimit && (
                                                    <p className="enl-cap-warn" role="status">
                                                        Past the {capLimit}-seat cap per section. This is a Registrar override:
                                                        a reason is required and it is recorded in the audit trail.
                                                    </p>
                                                )}
                                            </div>
                                        ) : (
                                            <div className="enl-cap-cell">
                                                <span className={row.enrolled >= row.capacity ? 'chip chip-yellow' : 'chip chip-muted'}>
                                                    {row.enrolled}/{row.capacity}
                                                </span>
                                                {capLimit && row.capacity > capLimit && (
                                                    <span className="chip chip-blue" title={`Seat cap overridden past the ${capLimit}-seat limit`}>Override</span>
                                                )}
                                                <button
                                                    className="link-btn" type="button"
                                                    title="Raise this section's seat cap (FR-ENL-03)"
                                                    onClick={() => setCapEditing({
                                                        sectionId: row.sectionId,
                                                        sectionCode: row.sectionCode,
                                                        capacity: row.capacity + 1,
                                                        reason: ''
                                                    })}
                                                >Raise cap</button>
                                            </div>
                                        )}
                                    </td>
                                    <td className="reg-when">{formatPHT(row.requestedAtUtc)}</td>
                                    <td>
                                        <span className={statusChip[row.status] || 'chip chip-muted'}>{row.status}</span>
                                        {row.rejectionReason && (
                                            <span className="enl-reject-reason" title={row.rejectionReason}> · {row.rejectionReason}</span>
                                        )}
                                    </td>
                                    <td>
                                        {row.status === 'Requested' && (
                                            rejecting?.requestId === row.requestId ? (
                                                <div className="enl-reject-form">
                                                    <QuickReasons kind="rejectSeat" multiline={false} value={rejecting.reason}
                                                        onChange={reason => setRejecting({ ...rejecting, reason })} />
                                                    <input
                                                        type="text" placeholder="Reason (optional)"
                                                        value={rejecting.reason}
                                                        onChange={e => setRejecting({ ...rejecting, reason: e.target.value })}
                                                        autoFocus
                                                    />
                                                    <button className="btn btn-primary" type="button" disabled={busyId === row.requestId} onClick={reject}>
                                                        Confirm reject
                                                    </button>
                                                    <button className="btn" type="button" onClick={() => setRejecting(null)}>Back</button>
                                                </div>
                                            ) : (
                                                <div className="enl-actions">
                                                    <button
                                                        className="btn btn-primary" type="button"
                                                        disabled={busyId === row.requestId}
                                                        onClick={() => approve(row)}
                                                    >Approve</button>
                                                    <button
                                                        className="btn" type="button"
                                                        disabled={busyId === row.requestId}
                                                        onClick={() => setRejecting({ requestId: row.requestId, reason: '' })}
                                                    >Reject</button>
                                                </div>
                                            )
                                        )}
                                        {row.status === 'Approved' && (
                                            dropping?.requestId === row.requestId ? (
                                                <div className="enl-reject-form">
                                                    <QuickReasons kind="releaseSeat" multiline={false} value={dropping.reason}
                                                        onChange={reason => setDropping({ ...dropping, reason })} />
                                                    <input
                                                        type="text" placeholder="Reason (optional)"
                                                        value={dropping.reason}
                                                        onChange={e => setDropping({ ...dropping, reason: e.target.value })}
                                                        autoFocus
                                                    />
                                                    <button className="btn btn-primary" type="button" disabled={busyId === row.requestId} onClick={drop}>
                                                        Confirm release
                                                    </button>
                                                    <button className="btn" type="button" onClick={() => setDropping(null)}>Back</button>
                                                </div>
                                            ) : (
                                                <div className="enl-actions">
                                                    <button
                                                        className="btn" type="button"
                                                        disabled={busyId === row.requestId}
                                                        title="Release this seat back to the section"
                                                        onClick={() => setDropping({ requestId: row.requestId, reason: '' })}
                                                    >Release seat</button>
                                                </div>
                                            )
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

export default ApprovalsPage;
