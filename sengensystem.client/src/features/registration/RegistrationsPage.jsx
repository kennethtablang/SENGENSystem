import { useEffect, useState } from 'react';
import { createPortal } from 'react-dom';
import { useSearchParams } from 'react-router-dom';
import { listRegistrations, getRegistration, updateRegistration, bulkConfirmRegistrations } from './api';
import { useAuth } from '../auth/useAuth';
import SisDetailsForm from './SisDetailsForm';
import ShiftCourseModal from './ShiftCourseModal';
import { pickDetails, changedDetails } from './sisDetails';
import { notifySuccess, notifyError } from '../shell/notify';
import { statusOptionsFor, humanize, formatPHT } from './options';
import { useServerTable } from '../shell/useServerTable';
import { SortHeader, Pagination } from '../shell/tableControls';
import { confirmAction } from '../shell/confirm';
import { useBulkSelection, namesOf, bulkAlert } from '../shell/useBulkSelection';
import { BulkBar, BulkHeadCell, BulkCell, BulkResult } from '../shell/BulkBar';
import './registration.css';
import EmptyState from '../shell/EmptyState';
import EnrollmentChip from '../enlistment/EnrollmentChip';
import { downloadRegistrationForm } from '../evaluation/api';
import { rowProps } from '../shell/rowProps';
import { useModalFocus } from '../shell/useModalFocus';
import { useGuardedClose } from '../shell/useUnsaved';
import { TableSkeleton } from '../shell/TableSkeleton';

const STATUSES = [['All', 'All (except rejected)'], ['Submitted', 'Submitted'], ['Confirmed', 'Confirmed'], ['Rejected', 'Rejected']];

const statusChip = {
    Submitted: 'chip chip-muted',
    Confirmed: 'chip chip-blue',
    Rejected: 'chip chip-yellow'
};

// A checklist's statuses as one string, to tell whether any select was changed since it was loaded.
const docsKey = record => record.documents.map(d => `${d.requirementCode}:${d.status}`).join('|');

/* One registration, in a dialog centred over the list. Drawn into document.body so it stays where it
   is when the list behind it scrolls: inside the page it would be placed against the page's animated
   container and travel with it. The list does not scroll while the dialog is open. */
function RecordDialog({ label, head, onClose, changed, keepLocked, children, footer }) {
    const guard = useGuardedClose(onClose, { changed });
    const dialogRef = useModalFocus({ onEscape: guard.close });

    // keepLocked changes when a dialog opened from this one (Shift course) closes and unlocks the page.
    useEffect(() => {
        document.body.style.overflow = 'hidden';
        return () => { document.body.style.overflow = ''; };
    }, [keepLocked]);

    return createPortal(
        <div className="modal-overlay" {...guard.overlay} role="presentation">
            <div ref={dialogRef} className="modal reg-record" role="dialog" aria-modal="true" aria-label={label}>
                <header className="modal-head reg-record-head">
                    {head}
                    <button type="button" className="modal-close" onClick={guard.close} aria-label="Close">×</button>
                </header>
                <div className="modal-body reg-record-body">{children}</div>
                <footer className="modal-foot reg-record-foot">{footer}</footer>
            </div>
        </div>,
        document.body
    );
}

// Confirming or rejecting a SIS is the Registrar's decision (the admins reach every function).
// The Admission Officer corrects details and the checklist but does not decide the registration.
const DECIDERS = ['Registrar', 'SchoolAdmin', 'SuperAdmin'];

function RegistrationsPage() {
    const { user } = useAuth();
    const canDecide = DECIDERS.includes(user?.role);
    const [searchParams, setSearchParams] = useSearchParams();
    // The server now owns the filtering, sorting, and paging, so the page holds one page of rows
    // and the total rather than "everything up to 500" — see useServerTable.
    const [rows, setRows] = useState([]);
    const [total, setTotal] = useState(0);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);
    // The dashboard links here with ?status=Submitted, the queue still to confirm.
    const [status, setStatus] = useState(() =>
        STATUSES.some(([value]) => value === searchParams.get('status')) ? searchParams.get('status') : 'All');
    const [search, setSearch] = useState('');
    const [appliedSearch, setAppliedSearch] = useState('');
    const [reload, setReload] = useState(0);
    // FR-SIS-18: rejected registrations are hidden from the queue; this counts them for the
    // "Rejected registrations" button that shows them.
    const [rejectedCount, setRejectedCount] = useState(0);
    const [selected, setSelected] = useState(null); // full detail
    const [savedDocs, setSavedDocs] = useState(''); // the checklist as last loaded or saved
    const [drawerBusy, setDrawerBusy] = useState(false);
    const [corBusy, setCorBusy] = useState(false);
    // FR-SIS-17: editing the student's details in the record dialog.
    const [editing, setEditing] = useState(false);
    const [shifting, setShifting] = useState(false);
    const [details, setDetails] = useState(null);
    const [detailErrors, setDetailErrors] = useState({});
    const [detailsKey, setDetailsKey] = useState(0);
    const table = useServerTable({
        rows,
        total,
        initialSort: { key: 'createdAtUtc', dir: 'desc' },
        search: appliedSearch
    });
    // FR-SIS-19: confirming several at once.
    const bulk = useBulkSelection(table.pageRows, r => r.status === 'Submitted', r => r.fullName);
    const [bulkBusy, setBulkBusy] = useState(false);
    const [bulkResult, setBulkResult] = useState(null);

    useEffect(() => {
        let active = true;
        (async () => {
            setLoading(true);
            setError(null);
            try {
                const data = await listRegistrations({ status, ...table.query });
                if (!active) return;
                setRows(data.registrations);
                setTotal(data.total);
            } catch (err) {
                if (active) setError(err.message);
            } finally {
                if (active) setLoading(false);
            }
        })();
        return () => { active = false; };
    // table.queryKey is a string of page/size/sort/search — depending on table.query itself would
    // refetch every render, since it is a fresh object each time.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [status, table.queryKey, reload]);

    useEffect(() => {
        let active = true;
        listRegistrations({ status: 'Rejected', page: 1, pageSize: 1 })
            .then(data => { if (active) setRejectedCount(data.total); })
            .catch(() => {});
        return () => { active = false; };
    }, [reload]);

    // A notification ("Student updated their SIS") links here with ?open=<id>: open that record.
    const openParam = searchParams.get('open');
    useEffect(() => {
        if (!openParam) return;
        open(openParam);
        setSearchParams(prev => { prev.delete('open'); return prev; }, { replace: true });
    // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [openParam]);

    function close() {
        setSelected(null); setEditing(false); setDetailErrors({});
    }

    // Shows a record as the server returned it, so its checklist counts as saved.
    function show(detail) {
        setSelected(detail);
        setSavedDocs(docsKey(detail));
    }

    // Asked before the dialog closes with a changed checklist or changed details not yet saved.
    const unsaved = !!selected && (docsKey(selected) !== savedDocs
        || (editing && !!details && changedDetails(details, pickDetails(selected, canDecide)).length > 0));

    function startEdit() {
        setDetails(pickDetails(selected, canDecide)); setDetailErrors({}); setDetailsKey(k => k + 1); setEditing(true);
    }

    async function saveDetails() {
        const patch = Object.fromEntries(
            changedDetails(details, pickDetails(selected, canDecide)).map(k => [k, details[k]]));
        if (Object.keys(patch).length === 0) { setEditing(false); return; }
        setDrawerBusy(true); setDetailErrors({});
        try {
            const updated = await updateRegistration(selected.id, patch);
            show(updated);
            setEditing(false);
            setReload(r => r + 1);
            notifySuccess(`Details of ${updated.fullName} updated. The student has been notified.`);
        } catch (err) {
            notifyError(err.message);
            setDetailErrors(err.fieldErrors || {});
        } finally {
            setDrawerBusy(false);
        }
    }

    async function open(id) {
        setEditing(false); setDetailErrors({});
        setDrawerBusy(true);
        try {
            const detail = await getRegistration(id);
            show(detail);
        } catch (err) {
            setError(err.message);
        } finally {
            setDrawerBusy(false);
        }
    }

    function setDoc(requirementCode, value) {
        setSelected(prev => ({
            ...prev,
            documents: prev.documents.map(d => d.requirementCode === requirementCode ? { ...d, status: value } : d)
        }));
    }

    // FR-RPT-06: the staff copy of a student's certificate of registration — the same PDF the
    // student downloads from My subjects, so the Registrar can print or hand it over.
    async function downloadCor() {
        if (!selected) return;
        setCorBusy(true);
        try {
            await downloadRegistrationForm(selected.id, selected.officialStudentNumber || selected.studentNumber);
        } catch (err) {
            notifyError(err.message);
        } finally {
            setCorBusy(false);
        }
    }

    async function save(nextStatus) {
        if (!selected) return;
        setDrawerBusy(true);
        setError(null);
        try {
            const payload = {
                documents: selected.documents.map(d => ({ requirementCode: d.requirementCode, status: d.status }))
            };
            if (nextStatus) payload.status = nextStatus;
            const updated = await updateRegistration(selected.id, payload);
            notifySuccess(nextStatus === 'Submitted'
                ? `Registration of ${updated.fullName} restored to the queue.`
                : nextStatus
                    ? `Registration of ${updated.fullName} marked ${nextStatus}.`
                    : `Registration of ${updated.fullName} saved.`);
            // A rejected registration leaves the queue, so its dialog closes with it
            // (unless the Rejected list is the one being viewed).
            if ((nextStatus === 'Rejected' && status !== 'Rejected')
                || (selected.status === 'Rejected' && status === 'Rejected')) close();
            else show(updated);
            setReload(r => r + 1);
        } catch (err) {
            setError(err.message);
            notifyError(err.message);
        } finally {
            setDrawerBusy(false);
        }
    }

    function startSelecting() {
        setStatus('Submitted');
        setBulkResult(null);
        bulk.start();
    }

    async function confirmSelected() {
        const count = bulk.selected.size;
        if (!(await confirmAction({
            title: `Confirm ${count} registration${count === 1 ? '' : 's'}?`,
            message: `${namesOf(bulk.selected)} will be confirmed and notified. A student with the same name and `
                + 'date of birth as another is skipped, so you can open and compare the two records.',
            confirmLabel: `Confirm ${count}`
        }))) return;

        setBulkBusy(true);
        try {
            const result = bulkAlert(await bulkConfirmRegistrations([...bulk.selected.keys()]), 'Confirmed');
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

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>Registration (SIS)</h2>
                    <p className="reg-sub">
                        {canDecide
                            ? 'Review digital Student Information Sheets, correct student details, verify admission requirements, and confirm registrations.'
                            : 'Review digital Student Information Sheets, correct student details, and verify admission requirements.'}
                    </p>
                </div>
                <div className="reg-controls">
                    <form onSubmit={e => { e.preventDefault(); setAppliedSearch(search); }} className="reg-search">
                        <input aria-label="Search name or student no."
                            type="search" placeholder="Search name or student no."
                            value={search} onChange={e => setSearch(e.target.value)}
                        />
                    </form>
                    <label className="reg-filter">
                        <span>Status</span>
                        <select value={status} onChange={e => setStatus(e.target.value)}>
                            {/* "All" leaves rejected registrations out; the Rejected filter still finds them. */}
                            {STATUSES.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
                        </select>
                    </label>
                    {canDecide && !bulk.selecting && (
                        <button className="btn btn-primary" type="button" onClick={startSelecting}
                            title="Tick the registrations you have checked, then confirm them all at once">
                            Select several
                        </button>
                    )}
                </div>
            </header>

            {bulk.selecting && (
                <BulkBar bulk={bulk} label="Confirm several registrations" action="Confirm" busyLabel="Confirming…"
                    hint="Only submitted registrations can be ticked. Click a row to open its record first."
                    busy={bulkBusy} onRun={confirmSelected} />
            )}
            <BulkResult result={bulkResult} />

            {status === 'Rejected' ? (
                <div className="reg-rejected-bar" role="status">
                    <span>
                        Showing <strong>rejected registrations</strong>. They are hidden from the queue.
                        {canDecide ? ' Open one and choose Restore to send it back for review.' : ''}
                    </span>
                    <button type="button" className="btn btn-ghost" onClick={() => setStatus('All')}>Back to the queue</button>
                </div>
            ) : rejectedCount > 0 && (
                <div className="reg-rejected-bar reg-rejected-bar-quiet">
                    <span>{rejectedCount === 1 ? '1 rejected registration is' : `${rejectedCount} rejected registrations are`} hidden from this list.</span>
                    <button type="button" className="btn btn-ghost" onClick={() => setStatus('Rejected')}>View rejected</button>
                </div>
            )}

            {error && <div className="alert" role="alert">{error}</div>}

            {/* Refreshing keeps the rows on screen; only a list with nothing to show yet waits. */}
            {loading && rows.length === 0 ? (
                <TableSkeleton columns={7} />
            ) : rows.length === 0 ? (
                <EmptyState icon="idcard" title={appliedSearch.trim() ? 'No registrations match your search' : 'No registrations in this view'}>
                    {appliedSearch.trim()
                        ? 'Check the name or number, or clear the search.'
                        : 'Choose another status, or wait for students to submit their Student Information Sheet.'}
                </EmptyState>
            ) : (
                <div className="card reg-table-wrap" aria-busy={loading || undefined}>
                    <table className="reg-table">
                        <thead>
                            <tr>
                                <BulkHeadCell bulk={bulk} busy={bulkBusy} label="Select every submitted registration on this page" />
                                <SortHeader label="Student no." sortKey="studentNumber" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Name" sortKey="fullName" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Program" sortKey="program" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Type" sortKey="studentType" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Requirements" sortKey="documentsSubmitted" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Submitted" sortKey="createdAtUtc" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Status" sortKey="status" sort={table.sort} onSort={table.toggleSort} />
                                <th scope="col">Enlistment</th>
                            </tr>
                        </thead>
                        <tbody>
                            {table.pageRows.map(r => (
                                <tr key={r.id} {...rowProps(() => open(r.id), `reg-row${bulk.selected.has(r.id) ? ' is-selected' : ''}`)}>
                                    <BulkCell bulk={bulk} busy={bulkBusy} row={r} name={r.fullName}
                                        blocked={r.status === 'Submitted' ? null : `Already ${r.status.toLowerCase()}`} />
                                    <td className="reg-mono">{r.studentNumber}</td>
                                    <td className="reg-nowrap">
                                        <strong>{r.fullName}</strong>
                                    </td>
                                    <td>{r.program}</td>
                                    <td className="reg-nowrap">{humanize(r.studentType)}</td>
                                    <td>{r.documentsSubmitted}/{r.documentsTotal}</td>
                                    <td className="reg-when">{formatPHT(r.createdAtUtc)}</td>
                                    <td><span className={statusChip[r.status] || 'chip chip-muted'}>{r.status}</span></td>
                                    <td><EnrollmentChip completion={r.enrollment} /></td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                    <Pagination {...table} />
                </div>
            )}

            {selected && shifting && (
                <ShiftCourseModal
                    registration={selected}
                    onClose={() => setShifting(false)}
                    onShifted={updated => { show(updated); setShifting(false); setReload(r => r + 1); }}
                />
            )}

            {selected && (
                <RecordDialog
                    label={`Registration of ${selected.fullName}`}
                    onClose={close}
                    changed={unsaved}
                    keepLocked={shifting}
                    head={(
                        <div>
                            <h2>{selected.fullName}</h2>
                            <span className="reg-mono">{selected.studentNumber}</span>
                            <span className={statusChip[selected.status] || 'chip chip-muted'}>{selected.status}</span>
                        </div>
                    )}
                    footer={editing ? (<>
                            <button className="btn btn-ghost" disabled={drawerBusy} onClick={() => { setEditing(false); setDetailErrors({}); }}>
                                Cancel
                            </button>
                            <div className="reg-record-foot-right">
                                <button className="btn btn-primary" disabled={drawerBusy} onClick={saveDetails}>
                                    {drawerBusy ? 'Saving…' : 'Save details'}
                                </button>
                            </div>
                        </>) : (<>
                            <button className="btn btn-ghost" disabled={drawerBusy} onClick={() => save(null)}>
                                Save checklist
                            </button>
                            {canDecide && (
                            <div className="reg-record-foot-right">
                                {selected.status !== 'Rejected' ? (
                                    <button className="btn btn-ghost" disabled={drawerBusy} onClick={() => save('Rejected')}>
                                        Reject
                                    </button>
                                ) : (
                                    <button className="btn btn-ghost" disabled={drawerBusy} onClick={() => save('Submitted')}>
                                        Restore to queue
                                    </button>
                                )}
                                {selected.status !== 'Confirmed' && (
                                    <button className="btn btn-primary" disabled={drawerBusy} onClick={() => save('Confirmed')}>
                                        {drawerBusy ? 'Saving…' : 'Confirm registration'}
                                    </button>
                                )}
                            </div>
                            )}
                        </>)}
                >
                            {editing ? (
                                <section className="reg-edit">
                                    <p className="reg-edit-hint">
                                        {canDecide
                                            ? 'Change the program or student type here only to correct a mistake. A student moving to another course is moved with Shift course, which carries their passed subjects over.'
                                            : 'Only the Registrar can change the program, the student type and the email.'} The student is
                                        notified of the fields you change, and each old and new value is
                                        recorded in the audit trail.
                                    </p>
                                    <SisDetailsForm key={detailsKey} form={details} setForm={setDetails}
                                        err={(name) => detailErrors[name]?.[0]} idPrefix="staff" showEmail={canDecide} />
                                </section>
                            ) : (<>
                            <div className="reg-edit-bar">
                                <button type="button" className="btn btn-ghost btn-sm" onClick={startEdit} disabled={drawerBusy}>
                                    Edit details
                                </button>
                                {canDecide && selected.status === 'Confirmed' && (
                                    <button type="button" className="btn btn-ghost btn-sm" onClick={() => setShifting(true)} disabled={drawerBusy}>
                                        Shift course
                                    </button>
                                )}
                            </div>
                            <section className="reg-detail-grid">
                                <div><span>Type</span><strong>{humanize(selected.studentType)}</strong></div>
                                <div><span>Program</span><strong>{selected.program}{selected.shiftedFrom && <span className="reg-when reg-wrap">Shifted from {selected.shiftedFrom}</span>}</strong></div>
                                <div><span>Email</span><strong>{selected.email}</strong></div>
                                <div><span>Mobile</span><strong>{selected.mobileNumber}</strong></div>
                                <div><span>Date of birth</span><strong>{selected.dateOfBirth}</strong></div>
                                <div><span>Gender</span><strong>{selected.gender}</strong></div>
                                <div className="reg-detail-wide"><span>Address</span><strong>
                                    {[selected.addressLine, selected.barangay, selected.cityMunicipality, selected.province, selected.zipCode].filter(Boolean).join(', ')}
                                </strong></div>
                                <div className="reg-detail-wide"><span>Last school</span><strong>
                                    {selected.schoolName} · {humanize(selected.lastSchoolLevel)}{selected.schoolYear ? ` · ${selected.schoolYear}` : ''}
                                </strong></div>
                                <div className="reg-detail-wide"><span>Guardian</span><strong>
                                    {selected.guardianName} ({humanize(selected.guardianRelationship)}) · {selected.guardianMobile}
                                </strong></div>
                                <div><span>Submitted</span><strong>{formatPHT(selected.createdAtUtc)}</strong></div>
                                <div><span>Terms accepted</span><strong>{formatPHT(selected.termsAcceptedAtUtc)}</strong></div>
                            </section>

                            <section>
                                <h4 className="reg-detail-title">Admission requirements</h4>
                                {selected.documents.length === 0 ? (
                                    <p className="reg-empty">No requirements apply to this student's program.</p>
                                ) : (
                                    <ul className="reg-doc-list">
                                        {selected.documents.map(doc => (
                                            <li key={doc.requirementCode}>
                                                <span className="reg-doc-label">{doc.label}</span>
                                                <select
                                                    value={doc.status}
                                                    onChange={e => setDoc(doc.requirementCode, e.target.value)}
                                                >
                                                    {statusOptionsFor(doc.statuses).map(o => (
                                                        <option key={o.value} value={o.value}>{o.label}</option>
                                                    ))}
                                                </select>
                                            </li>
                                        ))}
                                    </ul>
                                )}
                            </section>

                            {/* Only a confirmed registration can hold seats, so only it has a COR. */}
                            {selected.status === 'Confirmed' && (
                                <section>
                                    <h4 className="reg-detail-title">Certificate of registration</h4>
                                    <p className="reg-cor-hint">
                                        The subjects this student holds approved seats in for the term, with
                                        day, time, room, faculty, and total units.
                                    </p>
                                    <button type="button" className="btn btn-ghost btn-sm"
                                        disabled={corBusy} onClick={downloadCor}>
                                        {corBusy ? 'Preparing…' : 'Download COR (PDF)'}
                                    </button>
                                </section>
                            )}
                            </>)}
                </RecordDialog>
            )}
        </div>
    );
}

export default RegistrationsPage;
