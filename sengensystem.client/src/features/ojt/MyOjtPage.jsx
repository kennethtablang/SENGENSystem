import { useCallback, useEffect, useState } from 'react';
import {
    getMyOjt, timeIn, timeOut, undoTime, correctPunch, removePunch, manualTime, getMyDay, saveJournal, submitDay, addJournalImage,
    deleteJournalImage, saveEstablishment, saveMyDutySchedule, requestTermination, getResume, saveResume, downloadResume, downloadDtr,
    uploadOjtDocument, ojtFileUrl, ojtFile, saveResumePhoto, deleteResumePhoto, downloadMyConsent, uploadMyAgencyMoa, uploadMyAgencyTerms
} from './api';
import { notifyError, notifyInfo, notifySuccess } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { StatusChip, Progress, Modal, Drawer, AuthImage, PaceNote } from './shared';
import AgencyMoaModal from './AgencyMoaModal';
import TimeHistory from './TimeHistory';
import { DutyHours, DutyOverlaps, DutyScheduleModal } from './DutySchedule';
import { timeValue, fmtDuration, fmtSpan, endsNextDay, fmtTime, fmtDate, fmtDay, fmtWhen, fmtHours, humanize, todayPHT, openFile } from './format';
import '../registration/registration.css';
import './ojt.css';

/* The OJT student's own page (OJT Monitoring subsystem). Shown only to students enrolled in an OJT
   subject this term (SH-03). Everything here reads the server's clock and the server's totals —
   the page never computes hours itself, so it can't disagree with the Academic Head's monitor. */

const TABS = [
    { key: 'overview', label: 'Overview' },
    { key: 'days', label: 'DTR & journal' },
    { key: 'agency', label: 'Agency & MOA' },
    { key: 'resume', label: 'Resume' },
    { key: 'documents', label: 'Documents' }
];

export default function MyOjtPage() {
    const [data, setData] = useState(null);
    const [error, setError] = useState(null);
    const [tab, setTab] = useState('overview');
    const [reload, setReload] = useState(0);
    const refresh = useCallback(() => setReload(v => v + 1), []);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await getMyOjt();
                // When it arrived, so the undo countdown runs on elapsed time, not on the phone's clock.
                if (active) { setData({ ...result, receivedAt: Date.now() }); setError(null); }
            } catch (err) {
                if (active) setError(err.message);
            }
        })();
        return () => { active = false; };
    }, [reload]);

    if (error) return <div className="reg-page"><header className="reg-head"><div><h2>My OJT</h2></div></header><div className="alert" role="alert">{error}</div></div>;
    if (!data) {
        return (
            <div className="reg-page">
                <header className="reg-head"><div><h2>My OJT</h2></div></header>
                <p className="reg-empty"><span className="loading-later">Loading…</span></p>
            </div>
        );
    }

    if (!data.enrolled) {
        return (
            <div className="reg-page">
                <header className="reg-head"><div><h2>My OJT</h2></div></header>
                <div className="card sx-card sx-empty">
                    OJT Monitoring opens once you are enrolled in your program’s OJT subject for {data.semester?.name ?? 'this term'}.
                </div>
            </div>
        );
    }

    const pendingDays = data.days.filter(d => d.day.status === 'Returned').length;

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>My OJT</h2>
                    <p className="reg-sub">
                        {data.student.programLabel} · {data.semester.name} · <StatusChip status={data.ojt.status} />
                    </p>
                </div>
            </header>

            {data.coordinators.length > 0 && (
                <p className="sx-muted" style={{ marginBottom: '0.8rem' }}>
                    Your OJT Coordinator at school: {data.coordinators.map((c, i) => <span key={c.email}>{i > 0 && ', '}{c.name} (<a href={`mailto:${c.email}`}>{c.email}</a>)</span>)}
                </p>
            )}

            {data.isEarlierTerm && (
                <div className="sx-note">
                    This is your OJT of {data.semester.name}.{data.ojt.status === 'Completed' ? ' It is finished; you can still read and print it.' : ' It stays open until you finish your hours.'}
                </div>
            )}

            <div className="sx-tabs" role="tablist">
                {TABS.map(t => (
                    <button key={t.key} type="button" role="tab" className="sx-tab" aria-selected={tab === t.key} onClick={() => setTab(t.key)}>
                        {t.label}
                        {t.key === 'days' && pendingDays > 0 && <span className="sx-count">{pendingDays}</span>}
                    </button>
                ))}
            </div>

            {tab === 'overview' && <Overview data={data} onChanged={refresh} />}
            {tab === 'days' && <Days data={data} onChanged={refresh} />}
            {tab === 'agency' && <Agency data={data} onChanged={refresh} />}
            {tab === 'resume' && <Resume />}
            {tab === 'documents' && <Documents data={data} onChanged={refresh} />}
        </div>
    );
}

// ------------------------------------------------------------------ overview

function useClock() {
    const [now, setNow] = useState(() => new Date());
    useEffect(() => {
        const timer = setInterval(() => setNow(new Date()), 1000);
        return () => clearInterval(timer);
    }, []);
    return now;
}

function TimeCard({ data, onChanged }) {
    const now = useClock();
    const [busy, setBusy] = useState(false);
    const [entering, setEntering] = useState(false);
    const today = data.today;
    const undoLeft = today.undo
        ? Math.floor(today.undo.secondsLeft - Math.max(0, now.getTime() - data.receivedAt) / 1000)
        : 0;

    // One tap never records a time by itself: the student sees what will be recorded first.
    async function askTimeIn() {
        const ok = await confirmAction({
            title: 'Time in now?',
            message: `Your duty at ${data.live?.establishment?.name || 'your agency'} starts at the school server’s current time, about ${fmtTime(new Date().toISOString())}.`,
            confirmLabel: 'Yes, time in'
        });
        if (ok) punch(timeIn);
    }

    async function askTimeOut() {
        const minutes = (Date.now() - new Date(today.openPunch.timeInUtc).getTime()) / 60000;
        if (minutes < 1) {
            notifyInfo('You timed in less than a minute ago. If that was a wrong click, use Undo.');
            return;
        }
        const short = minutes < 15;
        const ok = await confirmAction({
            title: short ? `Time out after only ${fmtDuration(minutes)}?` : 'Time out now?',
            message: short
                ? `You timed in at ${fmtTime(today.openPunch.timeInUtc)}. If that was a wrong click, choose “Stay timed in” and use Undo. Sessions this short are marked for the Academic Head to check.`
                : `You timed in at ${fmtTime(today.openPunch.timeInUtc)}, ${fmtDuration(minutes)} ago. You can time in again later today, for example after lunch.`,
            confirmLabel: 'Yes, time out',
            cancelLabel: 'Stay timed in'
        });
        if (ok) punch(timeOut);
    }

    async function punch(fn) {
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

    return (
        <section className="sx-timecard" aria-label="Digital DTR">
            <div>
                <h3>{fmtDay(today.date)}</h3>
                <div className="sx-clock" aria-live="off">
                    {now.toLocaleTimeString('en-PH', { timeZone: 'Asia/Manila', hour: 'numeric', minute: '2-digit', second: '2-digit', hour12: true })}
                </div>
                <p>
                    {today.missedTimeOut
                        ? `You did not time out on ${fmtDay(today.missedTimeOut.date)}. Enter that time out first.`
                        : today.openPunch
                            ? `Timed in since ${fmtTime(today.openPunch.timeInUtc)}.`
                            : today.blocker || 'Times are taken from the school server’s clock.'}
                </p>
                {today.sessions.some(s => s.timeOutUtc) && (
                    <p>Today so far: {today.sessions.filter(s => s.timeOutUtc).map(s => fmtSpan(s.timeInUtc, s.timeOutUtc)).join(', ')}</p>
                )}
            </div>
            {today.missedTimeOut ? (
                <button type="button" className="btn btn-primary" onClick={() => setEntering(true)}>Enter the time out</button>
            ) : today.canTimeOut ? (
                <button type="button" className="btn btn-primary" disabled={busy} onClick={askTimeOut}>Time out</button>
            ) : (
                <button type="button" className="btn btn-primary" disabled={busy || !today.canTimeIn} onClick={askTimeIn}>Time in</button>
            )}
            {undoLeft > 0 && (
                <div className="sx-undo">
                    <span>Wrong click?</span>
                    <button type="button" disabled={busy} onClick={() => punch(undoTime)}>
                        Undo {today.undo.action} ({Math.floor(undoLeft / 60)}:{String(undoLeft % 60).padStart(2, '0')})
                    </button>
                </div>
            )}
            {entering && <ManualTimeModal presetDate={today.missedTimeOut?.date} onClose={() => setEntering(false)} onSaved={() => { setEntering(false); onChanged(); }} />}
        </section>
    );
}

function MoaSteps({ placement }) {
    if (!placement) return null;
    const est = placement.establishmentStatus;
    const moa = placement.moa.status;
    const moaRank = { None: 0, Cancelled: 0, Generated: 1, ReleasedAtAdminOffice: 2, AgencyTermsSubmitted: 1, AgencyTermsAccepted: 2, AgencySubmitted: 2.5, Signed: 3, Terminated: 3 }[moa] ?? 0;
    const steps = [
        { label: 'Details sent', done: est !== 'Draft', hold: est === 'Returned', sub: est === 'Returned' ? 'Returned — correct them' : fmtWhen(placement.establishmentSubmittedAtUtc) },
        { label: 'Details confirmed', done: est === 'Confirmed', sub: 'by the school' },
        ...(placement.moa.fromAgency ? [
            { label: 'Agency’s terms sent', done: moaRank >= 1, sub: 'instead of the school’s MOA' },
            { label: 'Terms accepted', done: moaRank >= 2, sub: moaRank >= 2 ? 'by the school' : 'the school is reading them' }
        ] : [
            { label: 'MOA generated', done: moaRank >= 1, sub: placement.moa.moaNo || 'by the Academic Head' },
            { label: 'Released', done: moaRank >= 2, sub: moaRank >= 3 ? 'from the admin office' : 'pick it up at the admin office' }
        ]),
        { label: 'MOA signed', done: moaRank >= 3, sub: placement.moa.fromAgency && moaRank < 3 ? (moaRank > 2 ? 'the Academic Head is checking it' : 'by the agency and the school') : placement.moa.signedOn ? `signed ${fmtDate(placement.moa.signedOn)}` : 'by the agency head' },
        { label: 'Ready for OJT', done: ['Ready', 'Completed'].includes(placement.status), sub: placement.startDate ? `starts ${fmtDate(placement.startDate)}` : 'Academic Head sets the start date' }
    ];
    const currentIndex = steps.findIndex(s => !s.done);
    return (
        <ol className="sx-steps is-grid">
            {steps.map((s, i) => (
                <li key={s.label} className={s.hold ? 'is-hold' : s.done ? 'is-done' : i === currentIndex ? 'is-current' : ''}>
                    <strong>{s.label}</strong>
                    {s.sub}
                </li>
            ))}
        </ol>
    );
}

function Overview({ data, onChanged }) {
    const { hours } = data;
    return (
        <>
            {data.ojt.status !== 'Completed' && <TimeCard data={data} onChanged={onChanged} />}
            {data.ojt.status === 'Completed' && (
                <div className="sx-note is-ok">
                    Your OJT was marked Completed on {fmtWhen(data.ojt.completedAtUtc)}{data.ojt.finalGrade ? ` with a grade of ${data.ojt.finalGrade}` : ''}.
                    Your DTR and journal are now read-only.
                </div>
            )}
            {!data.requirementSet && (
                <div className="sx-note">The required OJT hours for your program have not been set yet. You can prepare your resume and agency details in the meantime.</div>
            )}

            <div className="sx-grid2">
                <section className="card sx-card">
                    <h3>Hours</h3>
                    <div className="sx-stats is-2x2">
                        <div className="sx-stat"><strong>{fmtHours(hours.requiredHours)}</strong><span>Required</span></div>
                        <div className="sx-stat"><strong>{fmtHours(hours.approvedHours)}</strong><span>Approved</span></div>
                        <div className="sx-stat"><strong>{fmtHours(hours.pendingHours)}</strong><span>Waiting for review</span></div>
                        <div className="sx-stat"><strong>{fmtHours(hours.remainingHours)}</strong><span>Remaining</span></div>
                    </div>
                    <Progress percent={hours.progressPercent} />
                    <PaceNote pace={data.pace} mine />
                    <p className="sx-muted" style={{ marginTop: '0.5rem' }}>
                        Only approved days count, up to {data.maxHoursPerDay} h a day.{data.placements.length > 1 && ' Hours from your earlier agency are included.'}
                    </p>
                </section>

                <CurrentAgency data={data} />
            </div>
        </>
    );
}

/* The one agency where the student takes the OJT. An agency that ended is not listed here; its
   approved hours stay in the total, and the Academic Head keeps the full history. */
function CurrentAgency({ data }) {
    const { live } = data;
    const current = live ?? data.placements.findLast(p => p.status === 'Completed');
    if (!current) {
        const ended = data.placements.at(-1)?.termination;
        return (
            <section className="card sx-card">
                <h3>Your agency</h3>
                {ended && (
                    <div className="sx-note">
                        <strong>Your last placement ended: {humanize(ended.reason)}</strong>
                        <div>{ended.details}</div>
                        <div>Your approved hours are kept.</div>
                    </div>
                )}
                <p className="sx-muted">
                    {ended ? 'Enter your new agency under Agency & MOA to continue your remaining hours.' : 'Enter your agency’s details under Agency & MOA to start.'}
                </p>
            </section>
        );
    }

    const e = current.establishment;
    const started = current.status !== 'Preparing';
    return (
        <section className="card sx-card">
            <p className="sx-muted">{!live ? 'You took your OJT at' : started ? 'You are taking your OJT at' : 'You will take your OJT at'}</p>
            <div className="sx-card-head">
                <h3>{e.name || 'Your agency'}</h3>
                <StatusChip status={current.status} />
            </div>
            {started ? (
                <dl className="sx-dl">
                    <dt>Address</dt><dd>{e.address}</dd>
                    {e.headName && <><dt>Head</dt><dd>{e.headName}{e.headTitle ? `, ${e.headTitle}` : ''}</dd></>}
                    {e.contactNo && <><dt>Contact</dt><dd>{e.contactNo}</dd></>}
                    {e.supervisorName && <><dt>Agency coordinator</dt><dd>{e.supervisorName}{e.supervisorContact ? ` · ${e.supervisorContact}` : ''}</dd></>}
                    {current.startDate && <><dt>Dates</dt><dd>{fmtDate(current.startDate)} – {current.endDate ? fmtDate(current.endDate) : 'present'}</dd></>}
                    {current.dutySchedule.length > 0 && <><dt>Duty hours</dt><dd><DutyHours schedule={current.dutySchedule} /></dd></>}
                </dl>
            ) : (
                <>
                    <p className="sx-muted">{e.address}</p>
                    <MoaSteps placement={current} />
                    {current.establishmentRemarks && current.establishmentStatus === 'Returned' && (
                        <div className="sx-note is-danger">{current.establishmentRemarks}</div>
                    )}
                </>
            )}
        </section>
    );
}

// ------------------------------------------------------------------ DTR & journal

function Days({ data, onChanged }) {
    const [openDay, setOpenDay] = useState(null);
    const [manual, setManual] = useState(false);
    const [month, setMonth] = useState(todayPHT().slice(0, 7));

    async function printDtr() {
        try {
            await downloadDtr(month);
        } catch (err) {
            notifyError(err.message);
        }
    }

    return (
        <>
            <div className="sx-actions" style={{ marginTop: 0, marginBottom: '0.8rem' }}>
                {data.ojt.status !== 'Completed' && (
                    <button type="button" className="btn btn-sm" onClick={() => setManual(true)}>Enter a missed time</button>
                )}
                <label className="reg-filter">
                    <span>Monthly DTR</span>
                    <input type="month" value={month} onChange={e => setMonth(e.target.value)} />
                </label>
                <button type="button" className="btn btn-sm btn-ghost" onClick={printDtr}>Print for coordinator</button>
            </div>

            {data.days.length === 0 ? (
                <div className="card sx-card sx-empty">No duty days yet. Time in on the Overview tab once you are marked ready.</div>
            ) : (
                <div className="card reg-table-wrap">
                    <table className="reg-table sx-stack is-compact">
                        <thead>
                            <tr><th>Date</th><th>Hours</th><th>Journal</th><th>Status</th><th /></tr>
                        </thead>
                        <tbody>
                            {data.days.map(({ day, canEdit }) => (
                                <tr key={day.id}>
                                    <td>
                                        <strong>{fmtDay(day.workDate)}</strong>
                                    </td>
                                    <td data-label="Hours">
                                        {fmtHours(day.status === 'Approved' ? day.approvedHours : day.workedHours)}
                                        {day.hasOpenPunch && <span className="reg-when">{day.missedTimeOut ? 'no time out' : 'timed in'}</span>}
                                        {day.hasManual && <span className="reg-when">has manual entry</span>}
                                    </td>
                                    <td data-label="Journal">{day.hasJournal ? `Written${day.imageCount ? ` · ${day.imageCount} photo${day.imageCount > 1 ? 's' : ''}` : ''}` : <span className="sx-muted">Not yet</span>}</td>
                                    <td data-label="Status">
                                        <StatusChip status={day.status} />
                                        {day.alerts.map(a => <span key={a} className="sx-flag">{a}</span>)}
                                        {day.remarks && <span className="reg-when sx-wrap">{day.remarks}</span>}
                                    </td>
                                    <td className="reg-actions">
                                        <button type="button" className="btn btn-sm" onClick={() => setOpenDay(day.id)}>
                                            {canEdit ? 'Open' : 'View'}
                                        </button>
                                    </td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            )}

            {openDay && <DayDrawer dayId={openDay} onClose={() => setOpenDay(null)} onChanged={onChanged} />}
            {manual && <ManualTimeModal onClose={() => setManual(false)} onSaved={() => { setManual(false); onChanged(); }} />}
        </>
    );
}

function ManualTimeModal({ onClose, onSaved, presetDate }) {
    const [form, setForm] = useState({ date: presetDate || todayPHT(), timeIn: '', timeOut: '', reason: '' });
    const [busy, setBusy] = useState(false);
    const set = (k) => (e) => setForm(f => ({ ...f, [k]: e.target.value }));

    async function save() {
        setBusy(true);
        try {
            const result = await manualTime(form);
            notifySuccess(result.message);
            onSaved();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <Modal title="Enter a missed time" onClose={onClose}
            footer={<>
                <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
                <button type="button" className="btn btn-primary" disabled={busy} onClick={save}>Save entry</button>
            </>}>
            <p className="modal-hint">
                Manual entries are marked for the reviewer. Leave the time in blank to close a time in you forgot to time out of.
            </p>
            <div className="field">
                <label htmlFor="mt-date">Duty date</label>
                <input id="mt-date" type="date" max={todayPHT()} value={form.date} onChange={set('date')} />
            </div>
            <div className="field-row">
                <div className="field">
                    <label htmlFor="mt-in">Time in (optional)</label>
                    <input id="mt-in" type="time" value={form.timeIn} onChange={set('timeIn')} />
                </div>
                <div className="field">
                    <label htmlFor="mt-out">Time out</label>
                    <input id="mt-out" type="time" value={form.timeOut} onChange={set('timeOut')} />
                </div>
            </div>
            {endsNextDay(form.timeIn, form.timeOut) && <p className="sx-muted">Night shift: the time out is the next morning, and the hours count for the day it started.</p>}
            <div className="field">
                <label htmlFor="mt-reason">Reason</label>
                <textarea id="mt-reason" value={form.reason} onChange={set('reason')} placeholder="e.g. Phone battery died; coordinator can confirm." />
            </div>
        </Modal>
    );
}

/* Fix a wrong time, or remove a session that never happened. Either way the reason and the time first
   recorded stay in the day's history. */
function FixTimeModal({ punch, remove, onClose, onSaved }) {
    const [form, setForm] = useState({ timeIn: timeValue(punch.timeInUtc), timeOut: timeValue(punch.timeOutUtc), reason: '' });
    const [busy, setBusy] = useState(false);
    const set = (k) => (e) => setForm(f => ({ ...f, [k]: e.target.value }));
    const ready = form.reason.trim().length >= 5 && (remove || form.timeIn);

    async function save() {
        setBusy(true);
        try {
            const result = remove ? await removePunch(punch.id, form.reason) : await correctPunch(punch.id, form);
            notifySuccess(result.message);
            onSaved();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <Modal title={remove ? 'Remove this time' : 'Correct this time'} onClose={onClose}
            footer={<>
                <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
                <button type="button" className={remove ? 'btn btn-danger' : 'btn btn-primary'} disabled={busy || !ready} onClick={save}>
                    {remove ? 'Remove time' : 'Save correction'}
                </button>
            </>}>
            <p className="modal-hint">
                Recorded: {fmtSpan(punch.timeInUtc, punch.timeOutUtc, 'still timed in')}.
                {' '}The reviewer sees this original time and your reason.
            </p>
            {!remove && (
                <div className="field-row">
                    <div className="field">
                        <label htmlFor="fx-in">Correct time in</label>
                        <input id="fx-in" type="time" value={form.timeIn} onChange={set('timeIn')} />
                    </div>
                    <div className="field">
                        <label htmlFor="fx-out">Correct time out{punch.timeOutUtc ? '' : ' (blank if still on duty)'}</label>
                        <input id="fx-out" type="time" value={form.timeOut} onChange={set('timeOut')} />
                    </div>
                </div>
            )}
            {!remove && endsNextDay(form.timeIn, form.timeOut) && <p className="sx-muted">Night shift: the time out is the next morning, and the hours count for the day it started.</p>}
            <div className="field">
                <label htmlFor="fx-reason">Reason</label>
                <textarea id="fx-reason" maxLength={300} value={form.reason} onChange={set('reason')}
                    placeholder={remove ? 'e.g. I tapped Time in at home by accident.' : 'e.g. I tapped Time out by accident at 10:15.'} />
            </div>
        </Modal>
    );
}

function DayDrawer({ dayId, onClose, onChanged }) {
    const [detail, setDetail] = useState(null);
    const [journal, setJournal] = useState({ activities: '', reflection: '' });
    const [upload, setUpload] = useState({ file: null, caption: '', allowed: false });
    const [fixing, setFixing] = useState(null);
    const [busy, setBusy] = useState(false);
    const [reload, setReload] = useState(0);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await getMyDay(dayId);
                if (!active) return;
                setDetail(result);
                // Fixing a time reloads the day; keep whatever is being written in the journal.
                if (reload === 0) setJournal({ activities: result.day.activities, reflection: result.day.reflection });
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [dayId, reload]);

    async function run(fn, after) {
        setBusy(true);
        try {
            const result = await fn();
            if (result?.message) notifySuccess(result.message);
            setReload(v => v + 1);
            onChanged();
            after?.();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    if (!detail) return <Drawer title="Duty day" onClose={onClose}><p className="reg-empty"><span className="loading-later">Loading…</span></p></Drawer>;
    const { day, canEdit, maxImages } = detail;
    const s = day.summary;

    return (
        <Drawer title={fmtDay(s.workDate)} subtitle={<><StatusChip status={s.status} /> · {fmtHours(s.workedHours)} worked</>} onClose={onClose}>
            {s.remarks && <div className={`sx-note${s.status === 'Returned' ? ' is-danger' : ''}`}>{s.remarks}</div>}

            <h4>Time record</h4>
            {day.punches.length === 0 ? <p className="sx-muted">No times recorded.</p> : (
                <ul className="sx-punches">
                    {day.punches.map(p => (
                        <li key={p.id}>
                            <span className="sx-mono">{fmtSpan(p.timeInUtc, p.timeOutUtc)}</span>
                            <span>
                                {p.minutes != null && <span className="sx-muted">{(p.minutes / 60).toFixed(2)} h </span>}
                                {p.isManual && <span className="chip chip-yellow" title={p.manualReason}>Manual</span>}
                                {canEdit && (
                                    <span className="sx-punch-actions">
                                        <button type="button" className="link-btn" disabled={busy} onClick={() => setFixing({ punch: p })}>Correct</button>
                                        <button type="button" className="link-btn" disabled={busy} onClick={() => setFixing({ punch: p, remove: true })}>Remove</button>
                                    </span>
                                )}
                            </span>
                        </li>
                    ))}
                </ul>
            )}

            {s.alerts.map(a => <span key={a} className="sx-flag">{a}</span>)}
            <TimeHistory log={detail.log} />

            <h4 style={{ marginTop: '1rem' }}>Daily journal</h4>
            <div className="field">
                <label htmlFor="j-act">Activities</label>
                <textarea id="j-act" disabled={!canEdit} value={journal.activities}
                    onChange={e => setJournal(j => ({ ...j, activities: e.target.value }))}
                    placeholder="What did you work on today?" />
            </div>
            <div className="field">
                <label htmlFor="j-ref">Reflection</label>
                <textarea id="j-ref" disabled={!canEdit} value={journal.reflection}
                    onChange={e => setJournal(j => ({ ...j, reflection: e.target.value }))}
                    placeholder="What did you learn?" />
            </div>
            {canEdit && (
                <button type="button" className="btn btn-sm" disabled={busy} onClick={() => run(() => saveJournal(dayId, journal))}>Save draft</button>
            )}

            <h4 style={{ marginTop: '1.2rem' }}>Photos ({day.images.length}/{maxImages})</h4>
            <div className="sx-thumbs">
                {day.images.map(img => (
                    <figure key={img.id} className="sx-thumb" style={{ margin: 0 }}>
                        <AuthImage fileId={img.fileId} loadUrl={ojtFileUrl} alt={img.caption} />
                        <figcaption>
                            <span>{img.caption || '—'}</span>
                            {canEdit && <button type="button" className="link-btn" disabled={busy} onClick={() => run(() => deleteJournalImage(img.id))}>×</button>}
                        </figcaption>
                    </figure>
                ))}
            </div>
            {canEdit && day.images.length < maxImages && (
                <div className="card sx-card" style={{ background: 'var(--bg-wash)' }}>
                    <div className="field">
                        <label htmlFor="img-file">Photo (JPG or PNG; large photos are made smaller for you)</label>
                        <input key={day.images.length} id="img-file" type="file" accept="image/jpeg,image/png" onChange={e => setUpload(u => ({ ...u, file: e.target.files?.[0] || null }))} />
                    </div>
                    <div className="field">
                        <label htmlFor="img-cap">Caption</label>
                        <input id="img-cap" value={upload.caption} onChange={e => setUpload(u => ({ ...u, caption: e.target.value }))} />
                    </div>
                    <label className="sx-check">
                        <input type="checkbox" checked={upload.allowed} onChange={e => setUpload(u => ({ ...u, allowed: e.target.checked }))} />
                        The company allows this photo to be taken and shared with the school. It is visible only to me, the Academic Head and my program’s OJT Coordinator.
                    </label>
                    <button type="button" className="btn btn-sm" disabled={busy || !upload.file || !upload.allowed}
                        onClick={() => run(() => addJournalImage(dayId, upload.file, upload.caption, upload.allowed),
                            () => setUpload({ file: null, caption: '', allowed: false }))}>
                        Attach photo
                    </button>
                </div>
            )}

            {canEdit && (
                <div className="sx-actions" style={{ borderTop: '1px solid var(--line)', paddingTop: '0.9rem' }}>
                    <button type="button" className="btn btn-primary" disabled={busy}
                        onClick={async () => {
                            const ok = await confirmAction({
                                title: 'Send this day for review?',
                                message: 'Your journal is saved first. You cannot change the day while it is being reviewed.',
                                confirmLabel: 'Send for review'
                            });
                            if (!ok) return;
                            await run(async () => { await saveJournal(dayId, journal); return submitDay(dayId); });
                        }}>
                        Send day for review
                    </button>
                    <span className="sx-muted">Needs a complete time record and the day’s activities.</span>
                </div>
            )}
            {fixing && <FixTimeModal {...fixing} onClose={() => setFixing(null)} onSaved={() => { setFixing(null); setReload(v => v + 1); onChanged(); }} />}
        </Drawer>
    );
}

// ------------------------------------------------------------------ agency & MOA

const EMPTY_EST = { name: '', address: '', headName: '', headTitle: '', contactNo: '', supervisorName: '', supervisorContact: '' };

function Agency({ data, onChanged }) {
    const live = data.live;
    const [form, setForm] = useState(() => live ? { ...EMPTY_EST, ...live.establishment } : EMPTY_EST);
    const [busy, setBusy] = useState(false);
    const [reason, setReason] = useState('');
    const [scheduling, setScheduling] = useState(false);
    const [uploadingMoa, setUploadingMoa] = useState(false);
    const canSendMoa = live?.status === 'Preparing' && live.establishmentStatus === 'Confirmed' && live.moa.status !== 'Signed';
    const termsAccepted = ['AgencyTermsAccepted', 'AgencySubmitted'].includes(live?.moa.status);
    const editable = data.canEditEstablishment;
    const set = (k) => (e) => setForm(f => ({ ...f, [k]: e.target.value }));

    async function save(submit) {
        setBusy(true);
        try {
            const result = await saveEstablishment({ ...form, submit });
            notifySuccess(result.message);
            onChanged();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    async function askTermination() {
        const ok = await confirmAction({
            title: 'Ask to end this placement?',
            message: 'The Academic Head decides. If it is ended, your approved hours carry over and you continue at a new agency.',
            confirmLabel: 'Send request'
        });
        if (!ok) return;
        setBusy(true);
        try {
            const result = await requestTermination(reason);
            notifySuccess(result.message);
            setReason('');
            onChanged();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    const fields = [
        ['name', 'Establishment name', true], ['address', 'Address', true],
        ['headName', 'Name of its president or head'], ['headTitle', 'Head’s title (e.g. General Manager)'],
        ['contactNo', 'Contact number'], ['supervisorName', 'Coordinator (optional)'], ['supervisorContact', 'Coordinator’s phone number (optional)']
    ];

    const moaCard = live && (
        <section className="card sx-card">
            <h3>MOA status</h3>
            <MoaSteps placement={live} />
            {live.moa.remarks && <div className="sx-note is-danger">The Academic Head returned {live.moa.fromAgency ? 'the signed MOA' : 'your agency’s terms'}: {live.moa.remarks}</div>}
            {canSendMoa && (
                <p className="sx-muted" style={{ marginTop: '0.8rem' }}>
                    {termsAccepted
                        ? live.moa.status === 'AgencySubmitted'
                            ? 'You sent the signed MOA. You can replace it until the Academic Head accepts it.'
                            : 'The school accepted your agency’s terms. Have the agency’s MOA signed by both the agency and the school, then scan it and upload it here.'
                        : live.moa.status === 'AgencyTermsSubmitted'
                            ? 'The school is reading your agency’s terms. Do not have the MOA signed until they are accepted.'
                            : 'Does your agency use its own MOA and terms instead of the school’s? Upload them first. The school must accept the terms before anyone signs.'}
                </p>
            )}
            <div className="sx-actions">
                {canSendMoa && (
                    <button type="button" className="btn btn-sm" onClick={() => setUploadingMoa(true)}>
                        {live.moa.status === 'AgencySubmitted' ? 'Replace the signed MOA' : termsAccepted ? 'Upload the signed MOA'
                            : live.moa.status === 'AgencyTermsSubmitted' ? 'Replace the agency’s terms' : 'Upload the agency’s terms'}
                    </button>
                )}
                {live.moa.termsFileId && (
                    <button type="button" className="btn btn-ghost btn-sm" onClick={() => openFile(ojtFile, live.moa.termsFileId)}>View the agency’s terms</button>
                )}
                {live.moa.signedFileId && (
                    <button type="button" className="btn btn-ghost btn-sm" onClick={() => openFile(ojtFile, live.moa.signedFileId)}>View the uploaded MOA</button>
                )}
            </div>
        </section>
    );
    // Once the details are confirmed the MOA is what is left to do, so it comes before the locked form.
    const moaFirst = live?.establishmentStatus === 'Confirmed';

    return (
        <>
            {moaFirst && moaCard}
            <section className="card sx-card">
                <div className="sx-card-head">
                    <h3>{!live && data.placements.length ? 'Your new agency' : 'Your agency'}</h3>
                    {live && <StatusChip status={live.establishmentStatus} />}
                </div>
                {live?.establishmentStatus === 'Returned' && live.establishmentRemarks && (
                    <div className="sx-note is-danger">Returned by the school: {live.establishmentRemarks}</div>
                )}
                {!editable && live && (
                    <div className="sx-note">
                        {live.establishmentStatus === 'Confirmed' && ['None', 'Cancelled'].includes(live.moa.status)
                            ? 'Confirmed. The Academic Head will generate your MOA next.'
                            : live.moa.fromAgency
                            ? 'These details are locked because your agency’s terms or MOA are on record. Ask the Academic Head if something must be corrected.'
                            : 'These details are locked because your MOA has been generated. Ask the Academic Head if something must be corrected.'}
                    </div>
                )}
                <div className="sx-form-grid">
                    {fields.map(([key, label, wide]) => (
                        <div key={key} className={`field${wide ? ' field-wide' : ''}`}>
                            <label htmlFor={`est-${key}`}>{label}</label>
                            <input id={`est-${key}`} value={form[key] ?? ''} onChange={set(key)} disabled={!editable} />
                        </div>
                    ))}
                </div>
                {editable && (
                    <div className="sx-actions">
                        <button type="button" className="btn btn-ghost" disabled={busy} onClick={() => save(false)}>Save draft</button>
                        <button type="button" className="btn btn-primary" disabled={busy} onClick={() => save(true)}>Send for confirmation</button>
                    </div>
                )}
                <p className="sx-muted" style={{ marginTop: '0.8rem' }}>
                    Only the Academic Head generates the MOA. You receive it in person at the admin office — it cannot be downloaded here.
                </p>
            </section>

            {live && (
                <section className="card sx-card">
                    <div className="sx-card-head">
                        <h3>Duty schedule</h3>
                        {data.canEditDutySchedule && (
                            <button type="button" className="btn btn-sm" onClick={() => setScheduling(true)}>
                                {live.dutySchedule.length ? 'Change' : 'Enter'} duty hours
                            </button>
                        )}
                    </div>
                    <DutyHours schedule={live.dutySchedule} />
                    <DutyOverlaps overlaps={data.dutyOverlaps}>
                        These classes fall in your duty hours. Agree other hours with your agency, or see the Registrar about another section.
                    </DutyOverlaps>
                    <p className="sx-muted" style={{ marginTop: '0.6rem' }}>
                        {data.canEditDutySchedule
                            ? 'The hours you agreed with your agency. You can change them until you are marked ready for OJT.'
                            : 'To change these hours, ask your OJT Coordinator or the Academic Head.'}
                    </p>
                </section>
            )}
            {scheduling && (
                <DutyScheduleModal schedule={live.dutySchedule} save={saveMyDutySchedule}
                    onClose={() => setScheduling(false)} onSaved={() => { setScheduling(false); onChanged(); }} />
            )}

            {!moaFirst && moaCard}
            {uploadingMoa && (
                <AgencyMoaModal onClose={() => setUploadingMoa(false)} {...(termsAccepted ? {
                    title: 'Upload the signed MOA', upload: uploadMyAgencyMoa,
                    hint: 'Every page must be readable, with the signatures of both the agency and the school. The Academic Head checks it before you can start.'
                } : {
                    title: 'Upload the agency’s terms', upload: uploadMyAgencyTerms, askDate: false, filesLabel: 'Agency’s MOA or terms',
                    hint: 'Only for an agency with its own MOA. Upload every page as the agency gave it to you. The school reads the terms first; both sides sign after they are accepted.'
                })}
                    onDone={() => { setUploadingMoa(false); onChanged(); }} />
            )}

            {live?.status === 'Ready' && (
                <section className="card sx-card">
                    <h3>Cannot continue at this agency?</h3>
                    {live.terminationRequest && !live.terminationRequest.remarks ? (
                        <div className="sx-note">You asked on {fmtWhen(live.terminationRequest.requestedAtUtc)}. Waiting for the Academic Head.</div>
                    ) : (
                        <>
                            {live.terminationRequest?.remarks && (
                                <div className="sx-note is-danger">Your last request was declined: {live.terminationRequest.remarks}</div>
                            )}
                            <div className="field">
                                <label htmlFor="term-reason">Reason</label>
                                <textarea id="term-reason" value={reason} onChange={e => setReason(e.target.value)} />
                            </div>
                            <button type="button" className="btn btn-danger btn-sm" disabled={busy || reason.trim().length < 10} onClick={askTermination}>
                                Ask the Academic Head to end this placement
                            </button>
                        </>
                    )}
                </section>
            )}
        </>
    );
}

// ------------------------------------------------------------------ resume

/* The school's resume form, in its own order. A section without a date field keeps any date already saved. */
const SECTIONS = [
    { key: 'Award', label: 'Awards and achievements', title: 'Award', details: 'Contest or event', from: 'Date' },
    { key: 'Skill', label: 'Skills and qualifications', title: 'Skill', details: 'Details (optional)' },
    { key: 'Certification', label: 'Certifications', title: 'Certificate', details: 'Given by (optional)', to: 'Valid until (optional)' },
    { key: 'Training', label: 'Seminars and trainings attended', title: 'Name or title', details: 'Venue', from: 'Date' },
    { key: 'Experience', label: 'Related experience', title: 'Position or work', details: 'Company or office', from: 'From', to: 'To' },
    { key: 'Affiliation', label: 'Affiliations (optional)', title: 'Organization', details: 'Your role', from: 'From', to: 'To' },
    { key: 'Reference', label: 'Character references', title: 'Name', details: 'Position and company, then mobile number on the next line', lines: true },
    { key: 'Education', label: 'Other schooling (optional)', title: 'School', details: 'Course or level', from: 'From', to: 'To' }
];
const SCHOOLING = [
    ['Tertiary', [['tertiaryYears', 'School year (e.g. 2025-2027)']]],
    ['Senior high school', [['seniorHighStrand', 'Strand'], ['seniorHighSchool', 'Name of school'], ['seniorHighAddress', 'School address'], ['seniorHighYears', 'School year']]],
    ['Junior high school', [['juniorHighSchool', 'Name of school'], ['juniorHighAddress', 'School address'], ['juniorHighYears', 'School year']]]
];
const PERSONAL = [['religion', 'Religion (optional)'], ['weight', 'Weight (optional)'], ['height', 'Height (optional)']];

function ResumePhoto({ fileId, onChanged }) {
    const [picture, setPicture] = useState(null);
    const [busy, setBusy] = useState(false);

    useEffect(() => {
        if (!fileId) return undefined;
        let active = true;
        let url;
        (async () => {
            try {
                url = await ojtFileUrl(fileId);
                if (active) setPicture({ fileId, url }); else URL.revokeObjectURL(url);
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; if (url) URL.revokeObjectURL(url); };
    }, [fileId]);

    async function run(action, next) {
        setBusy(true);
        try {
            const result = await action();
            notifySuccess(result.message);
            onChanged(next(result));
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <div className="sx-photo">
            <div className="sx-photo-box">
                {fileId && picture?.fileId === fileId ? <img src={picture.url} alt="Your 2 by 2 for the resume" /> : <span>2 x 2 picture</span>}
            </div>
            <div>
                <p className="sx-muted">A square picture with a white background. Without one, the form prints an empty box for a pasted picture.</p>
                <div className="sx-actions">
                    <label className={`btn btn-sm${busy ? ' is-disabled' : ''}`} style={{ cursor: 'pointer' }}>
                        {fileId ? 'Replace picture' : 'Add picture'}
                        <input type="file" hidden accept="image/jpeg,image/png" disabled={busy}
                            onChange={e => { const f = e.target.files?.[0]; e.target.value = ''; if (f) run(() => saveResumePhoto(f), r => r.photoFileId); }} />
                    </label>
                    {fileId && <button type="button" className="btn btn-ghost btn-sm" disabled={busy} onClick={() => run(deleteResumePhoto, () => null)}>Remove</button>}
                </div>
            </div>
        </div>
    );
}

function Resume() {
    const [data, setData] = useState(null);
    const [objective, setObjective] = useState('');
    const [form, setForm] = useState({});
    const [items, setItems] = useState([]);
    const [busy, setBusy] = useState(false);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await getResume();
                if (!active) return;
                setData(result);
                setObjective(result.objective);
                setForm(result.form);
                setItems(result.items.map((i, n) => ({ ...i, key: n, dateFrom: i.dateFrom || '', dateTo: i.dateTo || '' })));
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, []);

    if (!data) return <p className="reg-empty"><span className="loading-later">Loading…</span></p>;

    const update = (key, change) => setItems(list => list.map(i => i.key === key ? { ...i, ...change } : i));
    const add = (section) => setItems(list => [...list, { key: Date.now(), section, title: '', details: '', dateFrom: '', dateTo: '' }]);
    const remove = (key) => setItems(list => list.filter(i => i.key !== key));
    const field = ([key, label]) => (
        <div key={key} className="field">
            <label htmlFor={`res-${key}`}>{label}</label>
            <input id={`res-${key}`} value={form[key] ?? ''} onChange={e => setForm(f => ({ ...f, [key]: e.target.value }))} />
        </div>
    );

    async function save() {
        setBusy(true);
        try {
            const result = await saveResume({
                objective, form,
                items: items.map(i => ({ section: i.section, title: i.title, details: i.details, dateFrom: i.dateFrom || null, dateTo: i.dateTo || null }))
            });
            notifySuccess(result.message);
            return true;
        } catch (err) {
            notifyError(err.message);
            return false;
        } finally {
            setBusy(false);
        }
    }

    async function pdf() {
        if (!await save()) return; // never hand over a PDF without the changes on screen
        try {
            await downloadResume();
        } catch (err) {
            notifyError(err.message);
        }
    }

    const sis = data.fromSis;
    return (
        <>
            <section className="card sx-card">
                <h3>Picture and SIS details</h3>
                <ResumePhoto fileId={data.photoFileId} onChanged={photoFileId => setData(d => ({ ...d, photoFileId }))} />
                <dl className="sx-dl">
                    <dt>Name</dt><dd>{sis.name}</dd>
                    <dt>Program</dt><dd>{sis.program}</dd>
                    <dt>Contact</dt><dd>{sis.mobile} · {sis.email}</dd>
                    <dt>Address</dt><dd>{sis.address}</dd>
                    <dt>Born</dt><dd>{fmtDate(sis.birthDate)}{sis.birthplace ? `, ${sis.birthplace}` : ''}</dd>
                    <dt>Personal</dt><dd>{[sis.gender, sis.civilStatus, sis.nationality].filter(Boolean).join(' · ')}</dd>
                </dl>
                <p className="sx-muted" style={{ marginTop: '0.5rem' }}>To change these, update your SIS under My SIS.</p>
            </section>

            <section className="card sx-card">
                <p className="sx-muted" style={{ marginBottom: '0.8rem' }}>Your resume prints on the school’s form. Anything left blank is left out.</p>
                <div className="field">
                    <label htmlFor="res-obj">Career objective</label>
                    <textarea id="res-obj" value={objective} onChange={e => setObjective(e.target.value)} />
                </div>
                {SCHOOLING.map(([label, fields]) => (
                    <fieldset key={label} className="sx-fieldset">
                        <legend>{label}</legend>
                        <div className="sx-form-grid">{fields.map(field)}</div>
                    </fieldset>
                ))}
                <fieldset className="sx-fieldset">
                    <legend>Personal data</legend>
                    <div className="sx-form-grid">{PERSONAL.map(field)}</div>
                </fieldset>
                {SECTIONS.map(s => (
                    <div key={s.key} style={{ marginBottom: '1rem' }}>
                        <div className="sx-card-head">
                            <h3>{s.label}</h3>
                            <button type="button" className="btn btn-sm btn-ghost" aria-label={`Add to ${s.label}`} onClick={() => add(s.key)}>Add</button>
                        </div>
                        {items.filter(i => i.section === s.key).map(item => (
                            <div key={item.key} className="sx-form-grid" style={{ borderTop: '1px dashed var(--line)', paddingTop: '0.6rem' }}>
                                <div className="field">
                                    <label htmlFor={`t-${item.key}`}>{s.title}</label>
                                    <input id={`t-${item.key}`} value={item.title} onChange={e => update(item.key, { title: e.target.value })} />
                                </div>
                                <div className="field">
                                    <label htmlFor={`d-${item.key}`}>{s.details}</label>
                                    {s.lines
                                        ? <textarea id={`d-${item.key}`} rows={2} value={item.details} onChange={e => update(item.key, { details: e.target.value })} />
                                        : <input id={`d-${item.key}`} value={item.details} onChange={e => update(item.key, { details: e.target.value })} />}
                                </div>
                                {s.from && (
                                    <div className="field">
                                        <label htmlFor={`f-${item.key}`}>{s.from}</label>
                                        {/* With one date field, an end date saved earlier must not stay behind unseen. */}
                                        <input id={`f-${item.key}`} type="date" value={item.dateFrom}
                                            onChange={e => update(item.key, s.to ? { dateFrom: e.target.value } : { dateFrom: e.target.value, dateTo: '' })} />
                                    </div>
                                )}
                                {s.to && (
                                    <div className="field">
                                        <label htmlFor={`u-${item.key}`}>{s.to}</label>
                                        <input id={`u-${item.key}`} type="date" value={item.dateTo} onChange={e => update(item.key, { dateTo: e.target.value })} />
                                    </div>
                                )}
                                <div className="field-wide" style={{ marginBottom: '0.6rem' }}>
                                    <button type="button" className="link-btn" onClick={() => remove(item.key)}>Remove</button>
                                </div>
                            </div>
                        ))}
                    </div>
                ))}
                <div className="sx-actions">
                    <button type="button" className="btn btn-ghost" disabled={busy} onClick={save}>Save</button>
                    <button type="button" className="btn btn-primary" disabled={busy} onClick={pdf}>Save and download PDF</button>
                </div>
            </section>
        </>
    );
}

// ------------------------------------------------------------------ documents

const DOC_TYPES = [
    { value: 'MedicalCertificate', label: 'Medical certificate' },
    { value: 'ParentalConsent', label: 'Parental consent' },
    { value: 'SignedDtr', label: 'Signed monthly DTR (photo)' },
    { value: 'HteEvaluation', label: 'HTE evaluation' },
    { value: 'CertificateOfCompletion', label: 'Certificate of completion' }
];

function Documents({ data, onChanged }) {
    const [type, setType] = useState('MedicalCertificate');
    const [month, setMonth] = useState(todayPHT().slice(0, 7));
    const [file, setFile] = useState(null);
    const [uploads, setUploads] = useState(0); // remounts the file field, so it never shows a file already sent
    const [busy, setBusy] = useState(false);
    const docs = data.placements.flatMap(p => p.documents);
    const has = (t) => docs.some(d => d.type === t);

    async function upload() {
        setBusy(true);
        try {
            const result = await uploadOjtDocument(type, file, type === 'SignedDtr' ? month : null);
            notifySuccess(result.message);
            setFile(null);
            setUploads(n => n + 1);
            onChanged();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <>
            {(!has('MedicalCertificate') || !has('ParentalConsent')) && (
                <div className="sx-note">
                    Still missing: {[!has('MedicalCertificate') && 'medical certificate', !has('ParentalConsent') && 'parental consent'].filter(Boolean).join(' and ')}.
                </div>
            )}
            <section className="card sx-card">
                <div className="sx-card-head">
                    <h3>Parent or guardian consent form</h3>
                    <button type="button" className="btn btn-sm" onClick={() => downloadMyConsent().catch(e => notifyError(e.message))}>Download form (PDF)</button>
                </div>
                <p className="sx-muted">
                    Filled in from your record. Print it, have your parent or guardian sign it, then upload it below as “Parental consent”.
                    If you are under 18, the school asks for a notarized copy.
                    {data.placements.length === 0 && ' Enter your agency first, or its name prints as a blank line.'}
                </p>
            </section>

            <section className="card sx-card">
                <h3>Upload a document</h3>
                <div className="sx-form-grid">
                    <div className="field">
                        <label htmlFor="doc-type">Document</label>
                        <select id="doc-type" value={type} onChange={e => setType(e.target.value)}>
                            {DOC_TYPES.map(t => <option key={t.value} value={t.value}>{t.label}</option>)}
                        </select>
                    </div>
                    {type === 'SignedDtr' && (
                        <div className="field">
                            <label htmlFor="doc-month">Month covered</label>
                            <input id="doc-month" type="month" value={month} onChange={e => setMonth(e.target.value)} />
                        </div>
                    )}
                    <div className="field">
                        <label htmlFor="doc-file">File (PDF up to 5 MB, or a JPG or PNG photo)</label>
                        <input key={uploads} id="doc-file" type="file" accept="application/pdf,image/jpeg,image/png" onChange={e => setFile(e.target.files?.[0] || null)} />
                    </div>
                </div>
                <button type="button" className="btn btn-primary btn-sm" disabled={busy || !file || data.placements.length === 0} onClick={upload}>Upload</button>
                {data.placements.length === 0 && <p className="sx-muted">Enter your agency first — documents are filed under it.</p>}
            </section>

            <section className="card sx-card">
                <h3>Uploaded</h3>
                {docs.length === 0 ? <p className="sx-muted">Nothing uploaded yet.</p> : (
                    <ul className="sx-punches">
                        {docs.map(d => (
                            <li key={d.id}>
                                <span>
                                    <strong>{DOC_TYPES.find(t => t.value === d.type)?.label || humanize(d.type)}</strong>
                                    {d.coverMonth && ` · ${d.coverMonth}`}
                                    <span className="sx-muted"> · {fmtWhen(d.uploadedAtUtc)}</span>
                                </span>
                                <button type="button" className="link-btn" onClick={() => openFile(ojtFile, d.fileId)}>View</button>
                            </li>
                        ))}
                    </ul>
                )}
            </section>
        </>
    );
}
