import { Fragment, useEffect, useState } from 'react';
import { useAuth } from '../auth/useAuth';
import { listChecklists, updateDocumentStatus, receiveAllDocuments, sendReminders, getMyLink, claimRecord, exportChecklists } from './api';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { confirmsHeavy } from '../settings/prefs';
import { statusOptionsFor, documentStatusLabel, humanize, formatPHT, formatDay, todayPHT } from '../registration/options';
import { useServerTable } from '../shell/useServerTable';
import { SortHeader, Pagination } from '../shell/tableControls';
import RequirementsModal from './RequirementsModal';
import ChecklistImportModal from './ChecklistImportModal';
import '../registration/registration.css';
import './documents.css';
import EmptyState from '../shell/EmptyState';

/* FR-DOC: the digital admission-requirements checklist.
   Staff (Admission Officer / Registrar / School Admin) see the per-enrollee board and record
   each paper's submission status (FR-DOC-01..03) and trigger reminder emails (FR-DOC-05).
   Students see their own checklist — after claiming their SIS record, the identity link
   that subject enlistment requires (FR-ENL-05). */

const statusChipClass = {
    NotSubmitted: 'chip chip-muted',
    Submitted: 'chip chip-blue',
    XeroxCopy: 'chip chip-yellow',
    CertificateOfGrades: 'chip chip-yellow'
};

// ---------- Student view ----------

function StudentChecklist() {
    const [state, setState] = useState(null); // { linked, claimable?, registration? }
    const [loading, setLoading] = useState(true);
    const [busy, setBusy] = useState(false);
    const [studentNumber, setStudentNumber] = useState('');
    const [dateOfBirth, setDateOfBirth] = useState('');
    const [alert, setAlert] = useState(null);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const data = await getMyLink();
                if (active) setState(data);
            } catch (err) {
                if (active) setAlert({ kind: 'error', text: err.message });
            } finally {
                if (active) setLoading(false);
            }
        })();
        return () => { active = false; };
    }, []);

    async function claim(e) {
        e.preventDefault();
        setBusy(true);
        setAlert(null);
        try {
            const data = await claimRecord(studentNumber.trim(), dateOfBirth);
            setState(data);
            setAlert({ kind: 'success', text: `Linked! Welcome, ${data.registration.fullName}.` });
            notifySuccess(`Student record ${data.registration.studentNumber} linked to your account.`);
        } catch (err) {
            const text = err.fieldErrors?.studentNumber?.[0] || err.fieldErrors?.dateOfBirth?.[0] || err.message;
            setAlert({ kind: 'error', text });
            notifyError(text);
        } finally {
            setBusy(false);
        }
    }

    if (loading) return <p className="reg-empty">Loading your record…</p>;

    if (!state?.linked) {
        return (
            <div className="doc-claim card">
                <h3>Claim your student record</h3>
                <p>
                    Enter the student number from your SIS registration confirmation email and your date
                    of birth to link your record. Your account email must match the email on your SIS
                    {state?.claimable && <> — <strong>we found a record matching your email, so you're one step away</strong></>}.
                </p>
                {alert && <div className={alert.kind === 'success' ? 'alert alert-success' : 'alert'}
                    role={alert.kind === 'success' ? 'status' : 'alert'}>{alert.text}</div>}
                <form onSubmit={claim} className="doc-claim-form">
                    <input
                        type="text"
                        placeholder="e.g. 2026-000001"
                        value={studentNumber}
                        onChange={e => setStudentNumber(e.target.value)}
                        required
                    />
                    <input
                        type="date"
                        aria-label="Date of birth"
                        value={dateOfBirth}
                        onChange={e => setDateOfBirth(e.target.value)}
                        required
                    />
                    <button className="btn btn-primary" type="submit" disabled={busy}>
                        {busy ? 'Linking…' : 'Link my record'}
                    </button>
                </form>
            </div>
        );
    }

    const r = state.registration;
    return (
        <div className="doc-student">
            {alert && <div className={alert.kind === 'success' ? 'alert alert-success' : 'alert'}
                    role={alert.kind === 'success' ? 'status' : 'alert'}>{alert.text}</div>}
            <div className="doc-student-summary card">
                <div>
                    <h3>{r.fullName}</h3>
                    {/* ADM-04: the official Student ID, once the Admission Office has assigned it. */}
                    {r.officialStudentNumber && <><span>Student ID </span><span className="reg-mono">{r.officialStudentNumber}</span> · </>}
                    <span className="reg-mono" title="Registration number">{r.studentNumber}</span> · {r.program} · {humanize(r.studentType)}
                </div>
                <div className="doc-student-chips">
                    <span className={r.registrationStatus === 'Confirmed' ? 'chip chip-blue' : 'chip chip-muted'}>
                        SIS {r.registrationStatus}
                    </span>
                    <span className={r.documentsComplete ? 'chip chip-blue' : 'chip chip-yellow'}>
                        Requirements {r.submittedCount}/{r.totalCount}
                    </span>
                    <span className={r.isPreAuthorized ? 'chip chip-blue' : 'chip chip-muted'}>
                        {r.isPreAuthorized ? 'Cleared for enlistment' : 'Not yet cleared for enlistment'}
                    </span>
                </div>
            </div>
            <div className="card doc-list-card">
                <h4>Admission requirements</h4>
                <ul className="doc-list">
                    {r.documents.map(d => (
                        <li key={d.requirementCode}>
                            <span>
                                {d.label}
                                {d.gatesAuthorization && (
                                    <span className="doc-gate-tag" title="Required before you can be cleared for enlistment">
                                        Required to be cleared
                                    </span>
                                )}
                                {d.submittedOn && (
                                    <span className="doc-received-on">Received {formatDay(d.submittedOn)}</span>
                                )}
                            </span>
                            <span className={statusChipClass[d.status] || 'chip chip-muted'}>
                                {documentStatusLabel(d.status)}
                            </span>
                        </li>
                    ))}
                </ul>
                {!r.documentsComplete && (
                    <p className="doc-hint">
                        Bring the missing papers to the Admission Office. The ones marked
                        <strong> Required to be cleared</strong> must be in before you can be cleared for
                        subject enlistment; the rest can follow.
                    </p>
                )}
            </div>
        </div>
    );
}

// ---------- Staff view ----------

function StaffBoard() {
    const [rows, setRows] = useState([]);
    const [total, setTotal] = useState(0);
    const [completeCount, setCompleteCount] = useState(0);
    const [reminderTargetCount, setReminderTargetCount] = useState(0);
    const [loading, setLoading] = useState(true);
    const [completion, setCompletion] = useState('All');
    const [search, setSearch] = useState('');
    const [appliedSearch, setAppliedSearch] = useState('');
    const [reload, setReload] = useState(0);
    const [expanded, setExpanded] = useState(null); // registrationId
    const [alert, setAlert] = useState(null);
    const [remindBusy, setRemindBusy] = useState(false);
    const [receivingId, setReceivingId] = useState(null);
    const [manageOpen, setManageOpen] = useState(false);
    const [importOpen, setImportOpen] = useState(false);
    const [exportBusy, setExportBusy] = useState(false);
    const table = useServerTable({
        rows,
        total,
        initialSort: { key: 'fullName', dir: 'asc' },
        search: appliedSearch
    });

    useEffect(() => {
        let active = true;
        (async () => {
            setLoading(true);
            try {
                const data = await listChecklists({ completion, ...table.query });
                if (!active) return;
                setRows(data.checklists);
                setTotal(data.total);
                // Both counted server-side across the whole board, so the headline figures do not
                // shrink to "on this page" now that the board is paged.
                setCompleteCount(data.completeCount);
                setReminderTargetCount(data.reminderTargetCount ?? 0);
            } catch (err) {
                if (active) setAlert({ kind: 'error', text: err.message });
            } finally {
                if (active) setLoading(false);
            }
        })();
        return () => { active = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [completion, table.queryKey, reload]);

    async function setDocStatus(row, doc, status) {
        setAlert(null);
        try {
            const result = await updateDocumentStatus(doc.id, status);
            notifySuccess(
                `${doc.label} of ${row.studentNumber} set to ${documentStatusLabel(status)} ` +
                `(${result.submittedCount}/${result.totalCount}).`);
            setReload(v => v + 1);
        } catch (err) {
            setAlert({ kind: 'error', text: err.message });
            notifyError(err.message);
        }
    }

    // FR-DOC-10: a complete folder handed in at once. Papers already recorded are left as they are.
    async function receiveAll(row) {
        const missing = row.documents.filter(d => d.status === 'NotSubmitted').map(d => d.label);
        const ok = await confirmAction({
            title: `Mark all papers of ${row.fullName} received?`,
            message: `${missing.join(', ')} will be recorded as submitted (original), received today. `
                + 'You can still change a paper or its date afterwards.',
            confirmLabel: `Mark ${missing.length} received`
        });
        if (!ok) return;
        setReceivingId(row.registrationId);
        setAlert(null);
        try {
            const result = await receiveAllDocuments(row.registrationId);
            notifySuccess(`${result.received} paper${result.received === 1 ? '' : 's'} of ${row.fullName} marked received `
                + `(${result.submittedCount}/${result.totalCount}).`);
            setReload(v => v + 1);
        } catch (err) {
            setAlert({ kind: 'error', text: err.message });
            notifyError(err.message);
        } finally {
            setReceivingId(null);
        }
    }

    // Only the date received changes — the status stays as recorded.
    async function setDocDate(row, doc, date) {
        if (!date || date === doc.submittedOn) return;
        setAlert(null);
        try {
            await updateDocumentStatus(doc.id, null, date);
            notifySuccess(`${doc.label} of ${row.studentNumber}: received ${formatDay(date)}.`);
            setReload(v => v + 1);
        } catch (err) {
            setAlert({ kind: 'error', text: err.message });
            notifyError(err.message);
        }
    }

    // The board as a workbook, filtered exactly as it is on screen (all pages, not just this one).
    async function exportBoard() {
        setExportBusy(true);
        try {
            const name = await exportChecklists({ completion, search: appliedSearch });
            notifySuccess(`Exported the checklist to ${name}.`);
        } catch (err) {
            if (!err.cancelled) notifyError(err.message);
        } finally {
            setExportBusy(false);
        }
    }

    async function remind(registrationId) {
        // Second thought before a bulk email sweep — it reaches every enrollee with a missing paper
        // and can't be recalled. A single-student reminder (registrationId set) goes straight through.
        if (registrationId == null) {
            if (reminderTargetCount === 0) {
                setAlert({ kind: 'success', text: 'Every enrollee’s checklist is already complete — no reminders to send.' });
                return;
            }
            const ok = !confirmsHeavy() || await confirmAction({
                title: `Send reminders to ${reminderTargetCount} student${reminderTargetCount === 1 ? '' : 's'}?`,
                message: `This emails a document-submission reminder to all ${reminderTargetCount} enrollee`
                    + `${reminderTargetCount === 1 ? '' : 's'} whose admission checklist is still incomplete — `
                    + 'each listing exactly the papers they’re missing. Rejected registrations are skipped, '
                    + 'and the emails can’t be recalled once sent.',
                confirmLabel: `Send ${reminderTargetCount} reminder${reminderTargetCount === 1 ? '' : 's'}`
            });
            if (!ok) return;
        }
        setRemindBusy(true);
        setAlert(null);
        try {
            const result = await sendReminders(registrationId);
            // "Queued", not "sent" — the sweep hands the mail to the outbox and returns, so claiming
            // delivery here would be a promise the response cannot keep. The two extra figures are
            // what stop "0 queued" being ambiguous: it now says whether nobody needed chasing or
            // everybody had already been chased today, and whether a second press has work to do.
            const text = result.queued === 0 && result.skippedRecentlyReminded > 0
                ? `No reminders queued — all ${result.skippedRecentlyReminded} enrollee(s) with `
                    + 'incomplete checklists were already reminded recently.'
                : `Queued reminders for ${result.queued} of ${result.targeted} enrollee(s) with `
                    + 'incomplete checklists.'
                    + (result.skippedRecentlyReminded > 0
                        ? ` ${result.skippedRecentlyReminded} skipped as recently reminded.` : '')
                    + (result.remaining > 0
                        ? ` ${result.remaining} still to chase — press again to continue.` : '');
            setAlert({ kind: 'success', text });
            notifySuccess(text);
        } catch (err) {
            setAlert({ kind: 'error', text: err.message });
            notifyError(err.message);
        } finally {
            setRemindBusy(false);
        }
    }

    return (
        <>
            <header className="reg-head">
                <div>
                    <h2>Document requirements</h2>
                    <p className="reg-sub">
                        Per-enrollee admission checklist — record each paper as it arrives, track completion,
                        and remind students with missing requirements.
                    </p>
                </div>
                <div className="reg-controls">
                    <form onSubmit={e => { e.preventDefault(); setAppliedSearch(search); }} className="reg-search">
                        <input aria-label="Search name, registration no., or Student ID"
                            type="search" placeholder="Search name, registration no., or Student ID" size={42}
                            value={search} onChange={e => setSearch(e.target.value)}
                        />
                    </form>
                    <label className="reg-filter">
                        <span>Checklist</span>
                        <select value={completion} onChange={e => setCompletion(e.target.value)}>
                            {['All', 'Complete', 'Incomplete'].map(s => <option key={s} value={s}>{s}</option>)}
                        </select>
                    </label>
                    <button
                        className="btn" type="button"
                        onClick={() => setManageOpen(true)}
                        title="Add, edit, or archive admission requirements and choose which programs they apply to"
                    >
                        Manage requirements
                    </button>
                    <button
                        className="btn" type="button"
                        onClick={() => setImportOpen(true)}
                        title="Update checklists from the admission office's .xlsx or .csv — you review the matches before anything is saved"
                    >
                        Import
                    </button>
                    <button
                        className="btn" type="button" disabled={exportBusy}
                        onClick={exportBoard}
                        title="Download the checklists shown (every page, current filter) as an .xlsx you can edit and import back"
                    >
                        {exportBusy ? 'Exporting…' : 'Export'}
                    </button>
                    <button
                        className="btn btn-primary" type="button" disabled={remindBusy}
                        onClick={() => remind(null)}
                        title="Email every enrollee whose checklist is incomplete"
                    >
                        {remindBusy ? 'Sending…' : 'Send reminders'}
                    </button>
                </div>
            </header>

            {manageOpen && <RequirementsModal onClose={() => setManageOpen(false)} />}
            {importOpen && (
                <ChecklistImportModal
                    onClose={() => setImportOpen(false)}
                    onImported={text => { setAlert({ kind: 'success', text }); setReload(v => v + 1); }}
                />
            )}

            {alert && <div className={alert.kind === 'success' ? 'alert alert-success' : 'alert'}
                    role={alert.kind === 'success' ? 'status' : 'alert'}>{alert.text}</div>}

            {loading ? (
                <p className="reg-empty"><span className="loading-later">Loading…</span></p>
            ) : rows.length === 0 ? (
                <EmptyState icon="file" title={appliedSearch.trim() ? 'No enrollees match your search' : 'No enrollees in this view'}>
                    {appliedSearch.trim()
                        ? 'Check the name, registration number or Student ID, or clear the search.'
                        : 'Choose another checklist filter. Students appear here once they register.'}
                </EmptyState>
            ) : (
                <div className="card reg-table-wrap">
                    <table className="reg-table">
                        <thead>
                            <tr>
                                <SortHeader label="Registration no." sortKey="studentNumber" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Student ID" sortKey="officialStudentNumber" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Name" sortKey="fullName" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Program" sortKey="program" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Type" sortKey="studentType" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Requirements" sortKey="submittedCount" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Last received" sortKey="lastSubmittedOn" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="SIS status" sortKey="registrationStatus" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Checklist" sortKey="isComplete" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Clearance" sortKey="clearance" sort={table.sort} onSort={table.toggleSort} />
                            </tr>
                        </thead>
                        <tbody>
                            {table.pageRows.map(row => {
                                const isOpen = expanded === row.registrationId;
                                return (
                                    <Fragment key={row.registrationId}>
                                        <tr
                                            className={`reg-row${isOpen ? ' is-expanded' : ''}`}
                                            onClick={() => setExpanded(isOpen ? null : row.registrationId)}
                                        >
                                            <td className="reg-mono">{row.studentNumber}</td>
                                            <td className="reg-mono">
                                                {row.officialStudentNumber || (
                                                    <span className="doc-no-id" title="No official Student ID recorded yet">—</span>
                                                )}
                                            </td>
                                            <td className="reg-nowrap"><strong>{row.fullName}</strong></td>
                                            <td>{row.program}</td>
                                            <td className="reg-nowrap">{humanize(row.studentType)}</td>
                                            <td>{row.submittedCount}/{row.totalCount}</td>
                                            <td className="doc-last-received">
                                                {row.lastSubmittedOn ? formatDay(row.lastSubmittedOn) : <span className="doc-no-id">—</span>}
                                            </td>
                                            <td>
                                                <span className={row.registrationStatus === 'Confirmed' ? 'chip chip-blue' : 'chip chip-muted'}>
                                                    {row.registrationStatus}
                                                </span>
                                            </td>
                                            <td>
                                                <span className={row.isComplete ? 'chip chip-blue' : 'chip chip-yellow'}>
                                                    {row.isComplete ? 'Complete' : 'Incomplete'}
                                                </span>
                                            </td>
                                            <td>
                                                {(row.missingAuthorizationRequirements?.length ?? 0) === 0 ? (
                                                    <span className="chip chip-blue">Clearable</span>
                                                ) : (
                                                    <span
                                                        className="chip chip-yellow"
                                                        title={`Waiting on: ${row.missingAuthorizationRequirements.join(', ')}`}
                                                    >
                                                        Waiting on {row.missingAuthorizationRequirements.length}
                                                    </span>
                                                )}
                                            </td>
                                        </tr>
                                        <tr className={`doc-expand-row${isOpen ? ' is-open' : ''}`}>
                                            <td colSpan={10}>
                                                <div className="doc-expand-inner">
                                                    <div className="doc-expand-pad" aria-hidden={!isOpen}>
                                                        <div className="doc-grid">
                                                            {row.documents.map(doc => (
                                                                <div
                                                                    className={`doc-grid-item${doc.gatesAuthorization ? ' is-gating' : ''}`}
                                                                    key={doc.id}
                                                                    onClick={e => e.stopPropagation()}
                                                                >
                                                                    <span>
                                                                        {doc.label}
                                                                        {doc.gatesAuthorization && (
                                                                            <span
                                                                                className="doc-gate-tag"
                                                                                title="Must be on file before this student can be pre-authorized"
                                                                            >
                                                                                Gates authorization
                                                                            </span>
                                                                        )}
                                                                    </span>
                                                                    <div className="doc-grid-controls">
                                                                        <select
                                                                            value={doc.status}
                                                                            disabled={!isOpen}
                                                                            aria-label={`${doc.label} status`}
                                                                            onChange={e => setDocStatus(row, doc, e.target.value)}
                                                                        >
                                                                            {statusOptionsFor(doc.statuses).map(o => (
                                                                                <option key={o.value} value={o.value}>{o.label}</option>
                                                                            ))}
                                                                        </select>
                                                                        {/* The day the paper came in — today by default when it
                                                                            is marked received, corrected here when it was
                                                                            handed in earlier than it was encoded. Committed on
                                                                            blur / Enter so a half-typed year is never sent. */}
                                                                        {doc.status !== 'NotSubmitted' && (
                                                                            <input
                                                                                key={`${doc.id}-${doc.submittedOn ?? ''}`}
                                                                                type="date"
                                                                                className="doc-received-input"
                                                                                defaultValue={doc.submittedOn ?? ''}
                                                                                max={todayPHT()}
                                                                                disabled={!isOpen}
                                                                                aria-label={`${doc.label} date received`}
                                                                                title="Date received"
                                                                                onBlur={e => setDocDate(row, doc, e.target.value)}
                                                                                onKeyDown={e => { if (e.key === 'Enter') e.currentTarget.blur(); }}
                                                                            />
                                                                        )}
                                                                    </div>
                                                                    {doc.status !== 'NotSubmitted' && !doc.submittedOn && (
                                                                        <span className="doc-date-missing">Date received not recorded</span>
                                                                    )}
                                                                    {/* FR-DOC-03: who decided this row, and when. Absent until
                                                                        someone has — a freshly seeded checklist has nothing to
                                                                        say here, and inventing a name for it would be worse
                                                                        than the blank. */}
                                                                    {doc.updatedAtUtc && (
                                                                        <span className="doc-provenance">
                                                                            {doc.verifiedBy
                                                                                ? `${doc.verifiedBy} · ${formatPHT(doc.updatedAtUtc)}`
                                                                                : formatPHT(doc.updatedAtUtc)}
                                                                        </span>
                                                                    )}
                                                                </div>
                                                            ))}
                                                        </div>
                                                        {!row.isComplete && (
                                                            <div className="doc-row-actions">
                                                                {row.registrationStatus !== 'Rejected' && (
                                                                    <button
                                                                        className="btn btn-primary" type="button"
                                                                        disabled={receivingId === row.registrationId || !isOpen}
                                                                        onClick={e => { e.stopPropagation(); receiveAll(row); }}
                                                                    >
                                                                        Mark all received
                                                                    </button>
                                                                )}
                                                                <button
                                                                    className="btn" type="button"
                                                                    disabled={remindBusy || !isOpen}
                                                                    onClick={e => { e.stopPropagation(); remind(row.registrationId); }}
                                                                >
                                                                    Email this student a reminder
                                                                </button>
                                                            </div>
                                                        )}
                                                    </div>
                                                </div>
                                            </td>
                                        </tr>
                                    </Fragment>
                                );
                            })}
                        </tbody>
                    </table>
                    <Pagination {...table} />
                </div>
            )}
            <p className="doc-footnote">
                {completeCount} of {rows.length} listed checklists are complete — every paper received as an
                original, a photocopy, or (for the transcript) a certificate of grades. A student only needs
                the papers marked <strong>Gates authorization</strong> to be cleared for enlistment; the rest
                can follow. Each enrollee is asked only for the papers their program and student type call for.
            </p>
        </>
    );
}

function DocumentsPage() {
    const { user } = useAuth();
    return (
        <div className="reg-page">
            {user.role === 'Student' ? (
                <>
                    <header className="reg-head">
                        <div>
                            <h2>Document requirements</h2>
                            <p className="reg-sub">
                                Your admission checklist and its submission status, per your SIS registration.
                            </p>
                        </div>
                    </header>
                    <StudentChecklist />
                </>
            ) : (
                <StaffBoard />
            )}
        </div>
    );
}

export default DocumentsPage;
