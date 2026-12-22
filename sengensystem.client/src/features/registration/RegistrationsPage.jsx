import { useEffect, useState } from 'react';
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
import EnrollmentChip from '../enlistment/EnrollmentChip';
import { downloadRegistrationForm } from '../evaluation/api';
import { rowProps } from '../shell/rowProps';

const STATUSES = [['All', 'All (except rejected)'], ['Submitted', 'Submitted'], ['Confirmed', 'Confirmed'], ['Rejected', 'Rejected']];

const statusChip = {
    Submitted: 'chip chip-muted',
    Confirmed: 'chip chip-blue',
    Rejected: 'chip chip-yellow'
};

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
    const [drawerBusy, setDrawerBusy] = useState(false);
    const [corBusy, setCorBusy] = useState(false);
    // FR-SIS-17: editing the student's details in the drawer.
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
            setSelected(updated);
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
            setSelected(detail);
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
            // A rejected registration leaves the queue, so its drawer closes with it
            // (unless the Rejected list is the one being viewed).
            if ((nextStatus === 'Rejected' && status !== 'Rejected')
                || (selected.status === 'Rejected' && status === 'Rejected')) close();
            else setSelected(updated);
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
                        <input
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

            {loading ? (
                <p className="reg-empty">Loading…</p>
            ) : rows.length === 0 ? (
                <p className="reg-empty">No registrations found.</p>
            ) : (
                <div className="card reg-table-wrap">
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
                                    <td>
                                        <strong>{r.fullName}</strong>
                                    </td>
                                    <td>{r.program}</td>
                                    <td>{humanize(r.studentType)}</td>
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
                    onShifted={updated => { setSelected(updated); setShifting(false); setReload(r => r + 1); }}
                />
            )}

            {selected && (
                <div className="reg-drawer-backdrop" onClick={() => { if (!editing) close(); }}>
                    <aside className="reg-drawer" onClick={e => e.stopPropagation()}>
                        <header className="reg-drawer-head">
                            <div>
                                <h3>{selected.fullName}</h3>
                                <span className="reg-mono">{selected.studentNumber}</span>
                                <span className={statusChip[selected.status] || 'chip chip-muted'}>{selected.status}</span>
                            </div>
                            <button className="reg-drawer-close" onClick={close} aria-label="Close">×</button>
                        </header>

                        <div className="reg-drawer-body">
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
                        </div>

                        {editing ? (
                        <footer className="reg-drawer-foot">
                            <button className="btn btn-ghost" disabled={drawerBusy} onClick={() => { setEditing(false); setDetailErrors({}); }}>
                                Cancel
                            </button>
                            <div className="reg-drawer-foot-right">
                                <button className="btn btn-primary" disabled={drawerBusy} onClick={saveDetails}>
                                    {drawerBusy ? 'Saving…' : 'Save details'}
                                </button>
                            </div>
                        </footer>
                        ) : (
                        <footer className="reg-drawer-foot">
                            <button className="btn btn-ghost" disabled={drawerBusy} onClick={() => save(null)}>
                                Save checklist
                            </button>
                            {canDecide && (
                            <div className="reg-drawer-foot-right">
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
                        </footer>
                        )}
                    </aside>
                </div>
            )}
        </div>
    );
}

export default RegistrationsPage;
