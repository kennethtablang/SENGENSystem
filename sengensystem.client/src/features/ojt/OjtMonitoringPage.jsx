import { useCallback, useEffect, useState } from 'react';
import {
    listOjtStudents, getOjtStudent, getOjtDay, reviewDays, reopenDay, decideEstablishment, generateMoa, downloadMoa,
    moaReleased, moaSigned, moaScan, moaCancel, markReady, terminatePlacement, declineTermination, completeOjt,
    saveDutySchedule, downloadOjtReport, downloadJournal, ojtFileUrl, ojtFile, downloadConsent, downloadStudentResume,
    downloadEndorsement, recordAgencyMoa, acceptAgencyMoa, returnAgencyMoa, recordAgencyTerms, acceptAgencyTerms
} from './api';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { StatusChip, Progress, Modal, Drawer, AuthImage, PaceNote } from './shared';
import { OjtQuickNotes, SaveOjtNote } from './OjtQuickNotes';
import { useOjtNotes } from './useOjtNotes';
import { addOjtNote } from './ojtNoteTexts';
import AttendanceView from './AttendanceView';
import AgencyMoaModal from './AgencyMoaModal';
import TimeHistory from './TimeHistory';
import { DutyHours, DutyOverlaps, DutyScheduleModal } from './DutySchedule';
import { fmtSpan, fmtDate, fmtDay, fmtWhen, fmtHours, humanize, todayPHT, openFile } from './format';
import { rowProps } from '../shell/rowProps';
import { SortHeader, Pagination } from '../shell/tableControls';
import { useTableControls } from '../shell/useTableControls';
import '../registration/registration.css';
import './ojt.css';

/* The OJT monitor (OJT-26..41) of the Academic Head, and of an OJT Coordinator for their programs: every OJT student this term with hours, agency,
   MOA and flags; one student's panel for confirming details, the MOA life cycle, marking ready,
   reviewing days, terminating and completing. */

const STATUS_FILTERS = [
    { value: 'All', label: 'All' },
    { value: 'NeedsAction', label: 'Needs action' },
    { value: 'Flagged', label: 'Flagged' },
    { value: 'NotStarted', label: 'Not started' },
    { value: 'InProgress', label: 'In progress' },
    { value: 'Completed', label: 'Completed' }
];

const PROGRAMS = ['All', 'ITP', 'HRS', 'HRA'];

export default function OjtMonitoringPage() {
    const [filters, setFilters] = useState({ program: 'All', block: 'All', status: 'NeedsAction', semesterId: '' });
    const [data, setData] = useState(null);
    const [query, setQuery] = useState('');
    const [openId, setOpenId] = useState(null);
    const [view, setView] = useState('students');
    const [openDay, setOpenDay] = useState(null);
    const [reload, setReload] = useState(0);
    const refresh = useCallback(() => setReload(v => v + 1), []);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await listOjtStudents(filters);
                if (active) setData(result);
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [filters, reload]);

    const table = useTableControls(data?.students, {
        columns: {
            name: r => r.name, block: r => r.block, agency: r => r.agency,
            hours: r => r.hours.progressPercent, pending: r => r.pendingDays, status: r => humanize(r.status)
        },
        search: query,
        searchFields: [r => r.name, r => r.studentNumber, r => r.agency]
    });
    const set = (k) => (e) => setFilters(f => ({ ...f, [k]: e.target.value }));

    async function report() {
        try {
            await downloadOjtReport(filters.semesterId);
        } catch (err) {
            notifyError(err.message);
        }
    }

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>OJT monitoring</h2>
                    <p className="reg-sub">{data?.semester?.name ?? '—'} · {data?.coordinates ? `you coordinate ${data.coordinates.join(', ')}` : 'students enrolled in an OJT subject'}</p>
                </div>
                <button type="button" className="btn btn-ghost btn-sm" onClick={report}>Download report (Excel)</button>
            </header>

            <div className="sx-tabs" role="tablist" aria-label="View">
                <button type="button" role="tab" className="sx-tab" aria-selected={view === 'students'} onClick={() => setView('students')}>Students</button>
                <button type="button" role="tab" className="sx-tab" aria-selected={view === 'attendance'} onClick={() => setView('attendance')}>Daily attendance</button>
            </div>

            {view === 'attendance' && <AttendanceView onOpenDay={setOpenDay} onOpenStudent={setOpenId} version={reload} />}
            {view === 'students' && <>
            <div className="sx-tabs is-sub" role="tablist" aria-label="Show">
                {STATUS_FILTERS.map(s => (
                    <button key={s.value} type="button" role="tab" className="sx-tab" aria-selected={filters.status === s.value}
                        onClick={() => setFilters(f => ({ ...f, status: s.value }))}>{s.label}</button>
                ))}
            </div>

            <div className="sx-toolbar">
                {(data?.terms?.length ?? 0) > 1 && (
                    <label className="reg-filter">
                        <span>Term</span>
                        <select value={filters.semesterId || data.semester.id}
                            onChange={e => setFilters(f => ({ ...f, semesterId: e.target.value, block: 'All', status: 'All' }))}>
                            {data.terms.map(t => <option key={t.id} value={t.id}>{t.name}{t.isActive ? ' (active)' : ''}</option>)}
                        </select>
                    </label>
                )}
                <label className="reg-filter">
                    <span>Program</span>
                    <select value={filters.program} onChange={set('program')}>{PROGRAMS.filter(p => p === 'All' || !data?.coordinates || data.coordinates.includes(p)).map(p => <option key={p}>{p}</option>)}</select>
                </label>
                <label className="reg-filter">
                    <span>Block</span>
                    <select value={filters.block} onChange={set('block')}>
                        <option>All</option>
                        {(data?.blocks ?? []).map(b => <option key={b}>{b}</option>)}
                    </select>
                </label>
                <div className="reg-search">
                    <input type="search" placeholder="Search name, number or agency" value={query}
                        onChange={e => setQuery(e.target.value)} aria-label="Search students" />
                </div>
            </div>

            <div className="card reg-table-wrap">
                <table className="reg-table">
                    <thead>
                        <tr>
                            <SortHeader label="Student" sortKey="name" sort={table.sort} onSort={table.toggleSort} />
                            <SortHeader label="Block" sortKey="block" sort={table.sort} onSort={table.toggleSort} />
                            <SortHeader label="Agency" sortKey="agency" sort={table.sort} onSort={table.toggleSort} />
                            <SortHeader label="Hours" sortKey="hours" sort={table.sort} onSort={table.toggleSort} />
                            <SortHeader label="To review" sortKey="pending" sort={table.sort} onSort={table.toggleSort} />
                            <SortHeader label="Status" sortKey="status" sort={table.sort} onSort={table.toggleSort} />
                        </tr>
                    </thead>
                    <tbody>
                        {!data && <tr><td colSpan={6} className="reg-empty"><span className="loading-later">Loading…</span></td></tr>}
                        {data && table.total === 0 && <tr><td colSpan={6} className="reg-empty">No students in this view.</td></tr>}
                        {table.pageRows.map(r => (
                            <tr key={r.id} {...rowProps(() => setOpenId(r.id))}>
                                <td>
                                    <strong>{r.name}</strong>
                                    <span className="reg-when">{r.studentNumber} · {r.program}</span>
                                    {r.carriedOverFrom && <span className="reg-when">Carried over from {r.carriedOverFrom}</span>}
                                    <div>{r.flags.map(f => <span key={f} className="sx-flag">{f}</span>)}</div>
                                </td>
                                <td>{r.block || '—'}</td>
                                <td>
                                    {r.agency || <span className="sx-muted">Not entered</span>}
                                    {r.moaStatus && r.agency && <span className="reg-when">MOA: {humanize(r.moaStatus)}</span>}
                                </td>
                                <td style={{ minWidth: '9rem' }}>
                                    <span className="sx-mono">{r.hours.approvedHours} / {r.hours.requiredHours} h</span>
                                    <Progress percent={r.hours.progressPercent} />
                                </td>
                                <td>
                                    {r.pendingDays > 0 && <span className="chip chip-yellow">{r.pendingDays} day{r.pendingDays > 1 ? 's' : ''}</span>}
                                    {r.establishmentStatus === 'Submitted' && <span className="chip chip-yellow">Agency details</span>}
                                    {r.moaStatus === 'AgencyTermsSubmitted' && <span className="chip chip-yellow">Agency terms</span>}
                                    {r.moaStatus === 'AgencySubmitted' && <span className="chip chip-yellow">Agency MOA</span>}
                                    {r.terminationRequested && <span className="chip chip-danger">End request</span>}
                                </td>
                                <td style={{ whiteSpace: 'nowrap' }}><StatusChip status={r.status} /></td>
                            </tr>
                        ))}
                    </tbody>
                </table>
                <Pagination {...table} />
            </div>

            </>}

            {openDay && <DayModal dayId={openDay} onClose={() => setOpenDay(null)} onChanged={() => { setOpenDay(null); refresh(); }} />}
            {openId && <StudentDrawer ojtId={openId} onClose={() => setOpenId(null)} onChanged={refresh} />}
        </div>
    );
}

// ------------------------------------------------------------------ one student

function StudentDrawer({ ojtId, onClose, onChanged }) {
    const [data, setData] = useState(null);
    const [reload, setReload] = useState(0);
    const [selected, setSelected] = useState([]);
    const [openDay, setOpenDay] = useState(null);
    const [modal, setModal] = useState(null);
    const [busy, setBusy] = useState(false);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await getOjtStudent(ojtId);
                if (active) { setData(result); setSelected([]); }
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [ojtId, reload]);

    const changed = useCallback(() => { setReload(v => v + 1); onChanged(); }, [onChanged]);

    async function run(fn) {
        setBusy(true);
        try {
            const result = await fn();
            if (result?.message) notifySuccess(result.message);
            changed();
            return true;
        } catch (err) {
            notifyError(err.message);
            return false;
        } finally {
            setBusy(false);
        }
    }

    if (!data) return <Drawer title="OJT student" onClose={onClose}><p className="reg-empty"><span className="loading-later">Loading…</span></p></Drawer>;

    const live = data.placements.find(p => p.status === 'Preparing' || p.status === 'Ready');
    const submittedDays = data.days.filter(d => d.day.status === 'Submitted');
    const toggleDay = (id) => setSelected(s => s.includes(id) ? s.filter(x => x !== id) : [...s, id]);

    return (
        <Drawer title={data.student.name} subtitle={`${data.student.studentNumber} · ${data.student.program} · ${data.student.email}`} onClose={onClose}>
            <div className="sx-stats is-3">
                <div className="sx-stat"><strong>{fmtHours(data.hours.approvedHours)}</strong><span>of {fmtHours(data.hours.requiredHours)} approved</span></div>
                <div className="sx-stat"><strong>{fmtHours(data.hours.pendingHours)}</strong><span>Waiting for review</span></div>
                <div className="sx-stat"><strong>{fmtHours(data.hours.remainingHours)}</strong><span>Remaining</span></div>
            </div>
            <Progress percent={data.hours.progressPercent} />
            <PaceNote pace={data.pace} />
            {data.missingDocuments.length > 0 && <div className="sx-note">Missing: {data.missingDocuments.join(', ')}</div>}

            <div className="sx-actions">
                <StatusChip status={data.status} />
                {data.status === 'Completed'
                    ? <span className="sx-muted">Completed {fmtWhen(data.completedAtUtc)}{data.finalGrade ? ` · grade ${data.finalGrade}` : ''}</span>
                    : data.canDecide && <button type="button" className="btn btn-primary btn-sm" disabled={!data.canComplete || busy} onClick={() => setModal({ kind: 'complete' })}
                        title={data.canComplete ? '' : 'Available once approved hours reach the requirement'}>Mark OJT completed</button>}
                <button type="button" className="btn btn-ghost btn-sm" onClick={() => downloadJournal(data.id).catch(e => notifyError(e.message))}>Journal (PDF)</button>
                <button type="button" className="btn btn-ghost btn-sm" onClick={() => downloadConsent(data.id).catch(e => notifyError(e.message))}>Consent form (PDF)</button>
                {data.hasResume && <button type="button" className="btn btn-ghost btn-sm" onClick={() => downloadStudentResume(data.id).catch(e => notifyError(e.message))}>Resume (PDF)</button>}
            </div>
            {data.canDecide && live && data.blankOnPapers.length > 0 && (
                <div className="sx-note">
                    These print as blank lines on the MOA and endorsement letter: {data.blankOnPapers.join(', ')}.
                    Enter them in OJT hours &amp; subjects, under “Names on the papers”.
                </div>
            )}

            {data.placements.map(p => (
                <PlacementCard key={p.id} placement={p} isLive={p === live} overlaps={p === live ? data.dutyOverlaps : []} busy={busy} run={run} setModal={setModal} canDecide={data.canDecide} />
            ))}

            <section style={{ marginTop: '1.2rem' }}>
                <div className="sx-card-head"><h3>Duty days</h3></div>
                {submittedDays.length > 0 && (
                    <div className="sx-bulkbar">
                        <label className="sx-check" style={{ margin: 0 }}>
                            <input type="checkbox" checked={selected.length === submittedDays.length}
                                onChange={e => setSelected(e.target.checked ? submittedDays.map(d => d.day.id) : [])} />
                            Select all {submittedDays.length} waiting
                        </label>
                        <button type="button" className="btn btn-primary btn-sm" disabled={busy || selected.length === 0}
                            onClick={() => run(() => reviewDays(selected, 'approve'))}>Approve {selected.length || ''}</button>
                        <button type="button" className="btn btn-sm" disabled={busy || selected.length === 0}
                            onClick={() => setModal({ kind: 'return', dayIds: selected })}>Return…</button>
                    </div>
                )}
                {data.days.length === 0 ? <p className="sx-muted">No duty days yet.</p> : (
                    <div className="reg-table-wrap">
                        <table className="reg-table">
                            <thead><tr><th className="sx-table-check" /><th>Date</th><th>Hours</th><th>Journal</th><th>Status</th><th /></tr></thead>
                            <tbody>
                                {data.days.map(({ day, placementNo, changes }) => (
                                    <tr key={day.id}>
                                        <td>{day.status === 'Submitted' && (
                                            <input type="checkbox" aria-label={`Select ${day.workDate}`} checked={selected.includes(day.id)} onChange={() => toggleDay(day.id)} />
                                        )}</td>
                                        <td><strong>{fmtDay(day.workDate)}</strong>{data.placements.length > 1 && <span className="reg-when">Agency {placementNo}</span>}</td>
                                        <td>
                                            {fmtHours(day.status === 'Approved' ? day.approvedHours : day.workedHours)}
                                            {day.hasManual && <span className="reg-when">manual entry</span>}
                                            <div>
                                                {day.alerts.map(a => <span key={a} className="sx-flag">{a}</span>)}
                                                {changes > 0 && <span className="sx-flag is-info">{changes} time change{changes > 1 ? 's' : ''}</span>}
                                            </div>
                                        </td>
                                        <td>{day.hasJournal ? `Yes${day.imageCount ? ` · ${day.imageCount} photo(s)` : ''}` : '—'}</td>
                                        <td><StatusChip status={day.status} /></td>
                                        <td className="reg-actions"><button type="button" className="btn btn-sm" onClick={() => setOpenDay(day.id)}>Open</button></td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    </div>
                )}
            </section>

            {openDay && <DayModal dayId={openDay} onClose={() => setOpenDay(null)} onChanged={() => { setOpenDay(null); changed(); }} />}
            {modal?.kind === 'schedule' && (
                <DutyScheduleModal schedule={modal.placement.dutySchedule} save={days => saveDutySchedule(modal.placement.id, days)}
                    onClose={() => setModal(null)} onSaved={() => { setModal(null); changed(); }} />
            )}
            {modal?.kind === 'agencyMoa' && (
                <AgencyMoaModal title="Upload the signed agency MOA" onClose={() => setModal(null)}
                    upload={(files, signedOn) => recordAgencyMoa(modal.placementId, files, signedOn, true)}
                    confirmText={modal.termsAccepted ? null : 'The school has read and accepts the agency’s terms.'}
                    hint="Check that every page is readable and both the agency and the school have signed. It is recorded as signed."
                    onDone={() => { setModal(null); run(async () => null); }} />
            )}
            {modal?.kind === 'agencyTerms' && (
                <AgencyMoaModal title="Upload the agency’s terms" askDate={false} filesLabel="Agency’s MOA or terms" onClose={() => setModal(null)}
                    upload={files => recordAgencyTerms(modal.placementId, files)}
                    hint="The agency’s own MOA as it gave it to you, before anyone signs. Accept the terms afterwards, when the school agrees."
                    onDone={() => { setModal(null); run(async () => null); }} />
            )}
            {modal?.kind === 'moaScan' && (
                <AgencyMoaModal title="Upload the signed scan" askDate={false} onClose={() => setModal(null)} upload={files => moaScan(modal.placementId, files)}
                    hint="Every page must be readable, with the signatures of both sides."
                    onDone={() => { setModal(null); run(async () => null); }} />
            )}
            {modal && !['schedule', 'agencyMoa', 'agencyTerms', 'moaScan'].includes(modal.kind) && <ActionModal modal={modal} data={data} onClose={() => setModal(null)} run={run} busy={busy} />}
        </Drawer>
    );
}

/* `canDecide` is false for an OJT Coordinator: the MOA, the start and the end are the Academic Head's. */
function PlacementCard({ placement: p, isLive, overlaps, busy, run, setModal, canDecide }) {
    const est = p.establishment;
    const moa = p.moa;
    const canGenerate = canDecide && isLive && p.establishmentStatus === 'Confirmed' && ['None', 'Cancelled'].includes(moa.status);

    const canUseAgencys = canDecide && isLive && p.status === 'Preparing' && p.establishmentStatus === 'Confirmed' && ['None', 'Cancelled', 'Generated', 'ReleasedAtAdminOffice'].includes(moa.status);

    async function generate() {
        setModal(null);
        try {
            await generateMoa(p.id);
            notifySuccess('MOA generated. Print it for the agency head to sign.');
            run(async () => null);
        } catch (err) {
            notifyError(err.message);
        }
    }

    return (
        <section className="card sx-card" style={{ marginTop: '1rem' }}>
            <div className="sx-card-head">
                <h3>Agency {p.placementNo}: {est.name || 'not entered yet'}</h3>
                <StatusChip status={p.status} />
            </div>
            <dl className="sx-dl">
                <dt>Address</dt><dd>{est.address || '—'}</dd>
                <dt>Head</dt><dd>{est.headName ? `${est.headName}, ${est.headTitle}` : '—'}</dd>
                <dt>Contact</dt><dd>{est.contactNo || '—'}</dd>
                <dt>Agency coordinator</dt><dd>{[est.supervisorName, est.supervisorContact].filter(Boolean).join(' · ') || '—'}</dd>
                <dt>Details</dt><dd><StatusChip status={p.establishmentStatus} /> {p.establishmentRemarks && <span className="sx-muted">{p.establishmentRemarks}</span>}</dd>
                <dt>MOA</dt><dd><StatusChip status={moa.status} /> {moa.fromAgency ? <span className="sx-muted">agency’s own MOA</span> : moa.moaNo && <span className="sx-mono">{moa.moaNo}</span>} {moa.signedOn && <span className="sx-muted">signed {fmtDate(moa.signedOn)}</span>}{moa.termsAcceptedAtUtc && <span className="reg-when">Terms accepted by {moa.termsAcceptedBy} · {fmtWhen(moa.termsAcceptedAtUtc)}</span>}</dd>
                <dt>Dates</dt><dd>{p.startDate ? `${fmtDate(p.startDate)} – ${p.endDate ? fmtDate(p.endDate) : 'present'}` : 'Not started'}</dd>
                <dt>Duty hours</dt><dd><DutyHours schedule={p.dutySchedule} /></dd>
                <dt>Approved here</dt><dd>{fmtHours(p.approvedHours)}</dd>
            </dl>

            <DutyOverlaps overlaps={overlaps}>Classes during duty hours:</DutyOverlaps>

            {canDecide && moa.status === 'AgencyTermsAccepted' && isLive && (
                <div className="sx-note">The agency’s own MOA can now be signed by the agency and the school. Upload the signed copy, or wait for the student to send it.{moa.remarks && ` The last copy was returned: ${moa.remarks}`}</div>
            )}
            {p.termination && <div className="sx-note is-danger">Terminated ({humanize(p.termination.reason)}): {p.termination.details}. Last duty {fmtDate(p.termination.lastDutyDate)}.</div>}
            {p.terminationRequest && !p.terminationRequest.remarks && p.status !== 'Terminated' && (
                <div className="sx-note is-danger">
                    The student asked to end this placement on {fmtWhen(p.terminationRequest.requestedAtUtc)}: {p.terminationRequest.reason}
                </div>
            )}

            {isLive && (
                <div className="sx-actions">
                    {p.establishmentStatus === 'Submitted' && <>
                        <button type="button" className="btn btn-primary btn-sm" disabled={busy} onClick={() => run(() => decideEstablishment(p.id, 'confirm'))}>Confirm details</button>
                        <button type="button" className="btn btn-sm" disabled={busy} onClick={() => setModal({ kind: 'returnEst', placementId: p.id })}>Return…</button>
                    </>}
                    {['Submitted', 'Confirmed'].includes(p.establishmentStatus) && (
                        <button type="button" className="btn btn-ghost btn-sm" onClick={() => downloadEndorsement(p.id).catch(e => notifyError(e.message))}>Endorsement letter (PDF)</button>
                    )}
                    {canGenerate && <button type="button" className="btn btn-primary btn-sm" disabled={busy} onClick={generate}>Generate MOA</button>}
                    {canUseAgencys && <>
                        <button type="button" className="btn btn-sm" disabled={busy} onClick={() => setModal({ kind: 'agencyTerms', placementId: p.id })}>Agency has its own terms…</button>
                        <button type="button" className="btn btn-ghost btn-sm" disabled={busy} onClick={() => setModal({ kind: 'agencyMoa', placementId: p.id })}>Agency MOA already signed…</button>
                    </>}
                    {moa.status === 'AgencyTermsSubmitted' && <>
                        <button type="button" className="btn btn-primary btn-sm" onClick={() => openFile(ojtFile, moa.termsFileId)}>Read the agency’s terms</button>
                        {canDecide && <button type="button" className="btn btn-sm" disabled={busy} onClick={() => setModal({ kind: 'acceptTerms', placementId: p.id })}>Accept the terms…</button>}
                        {canDecide && <button type="button" className="btn btn-ghost btn-sm" disabled={busy} onClick={() => setModal({ kind: 'returnTerms', placementId: p.id })}>Return…</button>}
                    </>}
                    {canDecide && moa.status === 'AgencyTermsAccepted' && <>
                        <button type="button" className="btn btn-primary btn-sm" disabled={busy} onClick={() => setModal({ kind: 'agencyMoa', placementId: p.id, termsAccepted: true })}>Upload the signed MOA…</button>
                        <button type="button" className="btn btn-ghost btn-sm" disabled={busy} onClick={() => setModal({ kind: 'withdrawTerms', placementId: p.id })}>Withdraw acceptance…</button>
                    </>}
                    {moa.status === 'AgencySubmitted' && <>
                        <button type="button" className="btn btn-primary btn-sm" onClick={() => openFile(ojtFile, moa.signedFileId)}>View the agency’s MOA</button>
                        {canDecide && <button type="button" className="btn btn-sm" disabled={busy} onClick={() => setModal({ kind: 'acceptMoa', placementId: p.id, date: moa.signedOn })}>Accept…</button>}
                        {canDecide && <button type="button" className="btn btn-ghost btn-sm" disabled={busy} onClick={() => setModal({ kind: 'returnMoa', placementId: p.id })}>Return…</button>}
                    </>}
                    {moa.moaNo && moa.status !== 'Cancelled' && <button type="button" className="btn btn-ghost btn-sm" onClick={() => downloadMoa(p.id, moa.moaNo).catch(e => notifyError(e.message))}>MOA PDF</button>}
                    {canDecide && moa.status === 'Generated' && <button type="button" className="btn btn-sm" disabled={busy} onClick={() => run(() => moaReleased(p.id))}>Released at admin office</button>}
                    {canDecide && ['Generated', 'ReleasedAtAdminOffice'].includes(moa.status) && <>
                        <button type="button" className="btn btn-sm" disabled={busy} onClick={() => setModal({ kind: 'signed', placementId: p.id })}>Record signed…</button>
                        <button type="button" className="btn btn-ghost btn-sm" disabled={busy} onClick={() => setModal({ kind: 'cancelMoa', placementId: p.id })}>Cancel MOA…</button>
                    </>}
                    {canDecide && moa.status === 'Signed' && <>
                        <button type="button" className="btn btn-ghost btn-sm" disabled={busy} onClick={() => setModal({ kind: 'moaScan', placementId: p.id })}>
                            {moa.signedFileId ? 'Replace signed scan…' : 'Upload signed scan…'}
                        </button>
                        {p.status === 'Preparing' && <button type="button" className="btn btn-primary btn-sm" disabled={busy} onClick={() => setModal({ kind: 'ready', placementId: p.id })}>Mark ready…</button>}
                    </>}
                    <button type="button" className="btn btn-sm" disabled={busy} onClick={() => setModal({ kind: 'schedule', placement: p })}>Duty hours…</button>
                    {canDecide && p.status === 'Ready' && <button type="button" className="btn btn-danger btn-sm" disabled={busy} onClick={() => setModal({ kind: 'terminate', placementId: p.id })}>Terminate…</button>}
                    {canDecide && p.terminationRequest && !p.terminationRequest.remarks && <button type="button" className="btn btn-ghost btn-sm" disabled={busy} onClick={() => setModal({ kind: 'declineTerm', placementId: p.id })}>Decline request…</button>}
                </div>
            )}

            {(moa.signedFileId || p.documents.length > 0 || (canDecide && p.termination?.fileId)) && (
                <ul className="sx-punches" style={{ marginTop: '0.8rem' }}>
                    {moa.signedFileId && <li><span>{moa.status === 'AgencySubmitted' ? 'Agency’s MOA, to check' : moa.fromAgency ? 'Agency’s signed MOA' : 'Signed MOA scan'}</span><button type="button" className="link-btn" onClick={() => openFile(ojtFile, moa.signedFileId)}>View</button></li>}
                    {canDecide && p.termination?.fileId && <li><span>Termination support</span><button type="button" className="link-btn" onClick={() => openFile(ojtFile, p.termination.fileId)}>View</button></li>}
                    {p.documents.filter(d => d.fileId !== moa.signedFileId).map(d => (
                        <li key={d.id}>
                            <span>{humanize(d.type)}{d.coverMonth ? ` · ${d.coverMonth}` : ''} <span className="sx-muted">{fmtWhen(d.uploadedAtUtc)}</span></span>
                            {canDecide || d.type !== 'MedicalCertificate'
                                ? <button type="button" className="link-btn" onClick={() => openFile(ojtFile, d.fileId)}>View</button>
                                : <span className="sx-muted">On file. Only the Academic Head opens it.</span>}
                        </li>
                    ))}
                </ul>
            )}
        </section>
    );
}

/* Which quick notes each review box offers (features/ojt/ojtNoteTexts.js). */
const NOTE_USE = { return: 'ReturnDay', returnEst: 'ReturnAgency', cancelMoa: 'CancelMoa', declineTerm: 'DeclineEnd', returnTerms: 'ReturnTerms', returnMoa: 'ReturnMoa', terminate: 'Terminate' };

const TERMINATION_REASONS = ['AgencyClosedOrStopped', 'AgencyRequest', 'StudentRequest', 'Misconduct', 'HealthOrSafety', 'Other'];

function ActionModal({ modal, data, onClose, run, busy }) {
    const [text, setText] = useState('');
    const [date, setDate] = useState(modal.date ?? todayPHT());
    const [reason, setReason] = useState('AgencyClosedOrStopped');
    const [file, setFile] = useState(null);
    const notes = useOjtNotes();
    const use = NOTE_USE[modal.kind];

    const configs = {
        complete: {
            title: 'Mark OJT completed', label: 'Mark completed', textLabel: 'Final grade (optional)', textInput: true,
            hint: `${data.student.name} has ${fmtHours(data.hours.approvedHours)} approved of ${fmtHours(data.hours.requiredHours)}. Their DTR and journal become read-only.`,
            action: () => completeOjt(data.id, text || null)
        },
        return: { title: `Return ${modal.dayIds?.length} day(s)`, label: 'Return to student', textLabel: 'What to correct', action: () => reviewDays(modal.dayIds, 'return', text), needText: true },
        returnEst: { title: 'Return agency details', label: 'Return', textLabel: 'What to correct', action: () => decideEstablishment(modal.placementId, 'return', text), needText: true },
        cancelMoa: { title: 'Cancel this MOA', label: 'Cancel MOA', textLabel: 'Reason', hint: 'The MOA number stays on record. The student can then correct the details and you generate a new one.', action: () => moaCancel(modal.placementId, text), needText: true },
        declineTerm: { title: 'Decline the request', label: 'Decline', textLabel: 'Remarks for the student', action: () => declineTermination(modal.placementId, text), needText: true },
        signed: { title: 'Record the MOA as signed', label: 'Save', dateLabel: 'Signed on', action: () => moaSigned(modal.placementId, date) },
        acceptMoa: { title: 'Accept the agency’s MOA', label: 'Accept', dateLabel: 'Signed on', hint: 'Check that every page is readable and both the agency and the school have signed. The student entered this date.', action: () => acceptAgencyMoa(modal.placementId, date) },
        acceptTerms: { title: 'Accept the agency’s terms', label: 'Accept the terms', hint: 'You accept them for the school. Both the agency and the school then sign the agency’s MOA on paper, and the signed copy is uploaded.', action: () => acceptAgencyTerms(modal.placementId) },
        returnTerms: { title: 'Return the agency’s terms', label: 'Return', textLabel: 'What the school does not accept', hint: 'The student talks to the agency and uploads the terms again. You can also use the school’s own MOA instead.', action: () => returnAgencyMoa(modal.placementId, text), needText: true },
        withdrawTerms: { title: 'Withdraw the acceptance', label: 'Withdraw', textLabel: 'Reason', hint: 'Only before the MOA is signed. The student sends new terms, or you use the school’s MOA.', action: () => returnAgencyMoa(modal.placementId, text), needText: true },
        returnMoa: { title: 'Return the agency’s MOA', label: 'Return', textLabel: 'What to correct', hint: 'The student uploads the signed copy again. The terms stay accepted.', action: () => returnAgencyMoa(modal.placementId, text), needText: true },
        ready: { title: 'Mark ready for OJT', label: 'Mark ready', dateLabel: 'Start date', hint: 'The student can time in from this date. Their duty hours are accepted as shown; only you can change them afterwards.', action: () => markReady(modal.placementId, date) },
        terminate: {
            title: 'Terminate this placement', label: 'Terminate', textLabel: 'Details', dateLabel: 'Last duty date', needText: true, terminate: true,
            hint: 'Approved hours carry over. Pending days stay for review. The student then enters a new agency.',
            action: () => terminatePlacement(modal.placementId, { reason, details: text, lastDutyDate: date, file })
        }
    };
    const c = configs[modal.kind];

    async function go() {
        const ok = await run(c.action);
        if (ok) onClose();
    }

    return (
        <Modal title={c.title} onClose={onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="button" className={`btn ${modal.kind === 'terminate' ? 'btn-danger' : 'btn-primary'}`}
                disabled={busy || (c.needText && text.trim().length < (c.terminate ? 5 : 3))} onClick={go}>{c.label}</button>
        </>}>
            {c.hint && <p className="modal-hint">{c.hint}</p>}
            {c.terminate && (
                <div className="field">
                    <label htmlFor="am-reason">Reason</label>
                    <select id="am-reason" value={reason} onChange={e => setReason(e.target.value)}>
                        {TERMINATION_REASONS.map(r => <option key={r} value={r}>{humanize(r)}</option>)}
                    </select>
                </div>
            )}
            {c.dateLabel && (
                <div className="field">
                    <label htmlFor="am-date">{c.dateLabel}</label>
                    <input id="am-date" type="date" value={date} onChange={e => setDate(e.target.value)} />
                </div>
            )}
            {c.textLabel && (
                <div className="field">
                    <label htmlFor="am-text">{c.textLabel}</label>
                    {!c.textInput && <OjtQuickNotes notes={notes.notesFor(use)} onPick={n => setText(t => addOjtNote(t, n.message))} onChanged={notes.refresh} />}
                    {c.textInput
                        ? <input id="am-text" value={text} onChange={e => setText(e.target.value)} />
                        : <textarea id="am-text" value={text} onChange={e => setText(e.target.value)} />}
                    {!c.textInput && <SaveOjtNote use={use} text={text} onSaved={notes.refresh} />}
                </div>
            )}
            {c.terminate && (
                <div className="field">
                    <label htmlFor="am-file">Supporting file (optional)</label>
                    <input id="am-file" type="file" accept="application/pdf,image/jpeg,image/png" onChange={e => setFile(e.target.files?.[0] || null)} />
                </div>
            )}
        </Modal>
    );
}

function DayModal({ dayId, onClose, onChanged }) {
    const [data, setData] = useState(null);
    const [remarks, setRemarks] = useState('');
    const [busy, setBusy] = useState(false);
    const notes = useOjtNotes();

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await getOjtDay(dayId);
                if (active) setData(result);
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [dayId]);

    async function act(fn) {
        setBusy(true);
        try {
            const result = await fn();
            notifySuccess(result.message);
            onChanged();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    if (!data) return <Modal title="Duty day" onClose={onClose}><p className="reg-empty"><span className="loading-later">Loading…</span></p></Modal>;
    const { day } = data;
    const s = day.summary;

    async function reopen() {
        if (remarks.trim().length < 5) { notifyError('Give the reason for reopening.'); return; }
        const ok = await confirmAction({
            title: 'Reopen this approved day?',
            message: 'Its approved hours are taken off until the student sends it again.',
            confirmLabel: 'Reopen'
        });
        if (ok) act(() => reopenDay(dayId, remarks));
    }

    return (
        <Modal wide title={`${data.studentName} — ${fmtDay(s.workDate)}`} onClose={onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Close</button>
            {s.status === 'Submitted' && <>
                <button type="button" className="btn" disabled={busy || remarks.trim().length < 3} onClick={() => act(() => reviewDays([dayId], 'return', remarks))}>Return</button>
                <button type="button" className="btn btn-primary" disabled={busy} onClick={() => act(() => reviewDays([dayId], 'approve', remarks))}>Approve {fmtHours(s.workedHours)}</button>
            </>}
            {s.status === 'Approved' && <button type="button" className="btn" disabled={busy} onClick={reopen}>Reopen</button>}
        </>}>
            <p><StatusChip status={s.status} /> {s.remarks && <span className="sx-muted">{s.remarks}</span>}</p>
            <h3>Time record</h3>
            <ul className="sx-punches">
                {day.punches.map(p => (
                    <li key={p.id}>
                        <span className="sx-mono">{fmtSpan(p.timeInUtc, p.timeOutUtc, s.missedTimeOut ? 'no time out' : 'still on duty')}</span>
                        <span>
                            {p.minutes != null && <span className="sx-muted">{(p.minutes / 60).toFixed(2)} h </span>}
                            {p.isManual && <span className="chip chip-yellow">Manual: {p.manualReason}</span>}
                        </span>
                    </li>
                ))}
            </ul>
            {s.alerts.map(a => <span key={a} className="sx-flag">{a}</span>)}
            <TimeHistory log={data.log} />
            <h3>Activities</h3>
            <p style={{ whiteSpace: 'pre-wrap' }}>{day.activities || '—'}</p>
            <h3>Reflection</h3>
            <p style={{ whiteSpace: 'pre-wrap' }}>{day.reflection || '—'}</p>
            {day.images.length > 0 && <>
                <h3>Photos</h3>
                <div className="sx-thumbs">
                    {day.images.map(img => (
                        <figure key={img.id} className="sx-thumb" style={{ margin: 0, cursor: 'pointer' }} onClick={() => openFile(ojtFile, img.fileId)}>
                            <AuthImage fileId={img.fileId} loadUrl={ojtFileUrl} alt={img.caption} />
                            <figcaption>{img.caption || '—'}</figcaption>
                        </figure>
                    ))}
                </div>
            </>}
            {(s.status === 'Submitted' || s.status === 'Approved') && (
                <div className="field" style={{ marginTop: '1rem' }}>
                    <label htmlFor="day-remarks">{s.status === 'Approved' ? 'Reason for reopening' : 'Remarks (required to return)'}</label>
                    <OjtQuickNotes notes={notes.notesFor(s.status === 'Approved' ? 'ReopenDay' : 'ReturnDay')} onPick={n => setRemarks(r => addOjtNote(r, n.message))} onChanged={notes.refresh} />
                    <textarea id="day-remarks" value={remarks} onChange={e => setRemarks(e.target.value)} />
                    <SaveOjtNote use={s.status === 'Approved' ? 'ReopenDay' : 'ReturnDay'} text={remarks} onSaved={notes.refresh} />
                </div>
            )}
        </Modal>
    );
}
