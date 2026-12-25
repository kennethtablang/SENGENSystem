import { useEffect, useState } from 'react';
import { downloadMySubjects, downloadMyRegistrationForm } from './api';
import { getMyLink } from '../documents/api';
import { browseSections } from '../enlistment/api';
import { notifySuccess, notifyError } from '../shell/notify';
import { humanize } from '../registration/options';
import '../registration/registration.css';
import './evaluation.css';

/* FR-RPT-05, student side: the two sheets a student actually asks the Registrar's window for —
   "what does my year take?" and "what am I enrolled in?" — as their own downloads. An evaluated
   transferee's curriculum copy comes back with their credited subjects marked, so it reads as
   what they still have to take rather than a generic year plan. */

const yearLabel = (n) => (['1st year', '2nd year', '3rd year', '4th year'][n - 1] ?? `Year ${n}`);

// STU-06: where each subject of this term's list stands.
const planStatus = {
    Approved: ['chip chip-blue', 'Enlisted'],
    Requested: ['chip chip-yellow', 'Awaiting approval'],
    Open: ['chip chip-muted', 'Not requested yet'],
    NoSection: ['chip chip-muted', 'No class yet']
};

export default function MySubjectsPage() {
    const [state, setState] = useState(null);
    const [error, setError] = useState('');
    const [busy, setBusy] = useState(null);
    const [plan, setPlan] = useState(null);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const data = await getMyLink();
                if (active) setState(data);
                // This term's list (STU-06): the curriculum, year level and term, with back subjects and
                // repeats, without what is passed or credited. The same list enlistment works from.
                if (data?.linked) {
                    const browse = await browseSections().catch(() => null);
                    if (active) setPlan(browse?.plan ?? null);
                }
            } catch (err) {
                if (active) setError(err.message);
            }
        })();
        return () => { active = false; };
    }, []);

    async function download(kind) {
        setBusy(kind);
        try {
            if (kind === 'curriculum') {
                await downloadMySubjects();
                notifySuccess('Downloaded your subject list.');
            } else {
                await downloadMyRegistrationForm();
                notifySuccess('Downloaded your certificate of registration.');
            }
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(null);
        }
    }

    const r = state?.registration;

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>My subjects</h2>
                    <p className="reg-sub">
                        What you still take this term, and printable copies of your year&rsquo;s curriculum and of
                        the classes you hold a seat in.
                    </p>
                </div>
            </header>

            {error && <div className="alert" role="alert">{error}</div>}

            {!state ? (
                <p className="reg-empty"><span className="loading-later">Loading…</span></p>
            ) : !state.linked ? (
                <p className="reg-empty">
                    Your account is not linked to a student record yet. Claim it under Document requirements
                    first — these sheets are built from your registration.
                </p>
            ) : (
                <>
                    <div className="card pros-me-head">
                        <div>
                            <h3>{r.fullName}</h3>
                            {r.officialStudentNumber && <><span>Student ID </span><span className="reg-mono">{r.officialStudentNumber}</span> · </>}
                            <span className="reg-mono" title="Registration number">{r.studentNumber}</span> · {r.program} · {humanize(r.studentType)}
                            {r.yearLevel ? <> · {yearLabel(r.yearLevel)}</> : null}
                        </div>
                    </div>

                    {plan?.resolved && (
                        <section className="card pros-term">
                            <header className="pros-card-head">
                                <div>
                                    <h3>This term&rsquo;s subjects</h3>
                                    <p>
                                        {plan.programCode} {plan.yearLevelLabel}, {plan.termLabel}: {plan.subjectCount} subject
                                        {plan.subjectCount === 1 ? '' : 's'}, {plan.units} units. Subjects you passed or were credited
                                        are left out; ones from an earlier term that you still owe are included.
                                    </p>
                                </div>
                            </header>
                            {plan.subjects.length === 0 ? (
                                <p className="reg-empty">{plan.notice || 'Nothing is left for you to take this term.'}</p>
                            ) : (
                                <div className="pros-term-wrap">
                                    <table className="pros-term-table">
                                        <thead>
                                            <tr><th>Subject</th><th>Units</th><th>Status</th></tr>
                                        </thead>
                                        <tbody>
                                            {plan.subjects.map(s => {
                                                const [chip, label] = planStatus[s.status] ?? ['chip chip-muted', s.status];
                                                return (
                                                    <tr key={s.subjectCode}>
                                                        <td>
                                                            <span className="reg-mono">{s.subjectCode}</span>
                                                            {s.isRepeat
                                                                ? <span className="chip chip-yellow pros-tag">Take again</span>
                                                                : s.isBackSubject && <span className="chip chip-muted pros-tag">From {yearLabel(s.yearLevel)}</span>}
                                                            <div className="pros-term-title">{s.subjectTitle}</div>
                                                        </td>
                                                        <td>{s.units}</td>
                                                        <td><span className={chip}>{label}</span></td>
                                                    </tr>
                                                );
                                            })}
                                        </tbody>
                                    </table>
                                </div>
                            )}
                        </section>
                    )}

                    <div className="pros-grid">
                        <section className="card pros-card">
                            <header className="pros-card-head">
                                <div>
                                    <h3>My curriculum</h3>
                                    <p>
                                        Every subject your year level takes, with units, hours, and prerequisites.
                                        {r.shiftedFrom
                                            ? ` Once the Registrar completes your credit evaluation, the subjects credited from your ${r.shiftedFrom} studies are marked.`
                                            : r.studentType === 'Transferee'
                                                ? ' Once the Registrar completes your credit evaluation, the subjects credited from your previous school are marked.'
                                                : ''}
                                    </p>
                                </div>
                            </header>
                            <footer className="pros-card-foot">
                                <button
                                    type="button" className="btn btn-primary btn-sm"
                                    disabled={busy !== null}
                                    onClick={() => download('curriculum')}
                                >
                                    {busy === 'curriculum' ? 'Preparing…' : 'Download PDF'}
                                </button>
                            </footer>
                        </section>

                        <section className="card pros-card">
                            <header className="pros-card-head">
                                <div>
                                    <h3>Certificate of registration</h3>
                                    <p>
                                        The subjects you are enrolled in this term with their schedule — day, time,
                                        room, and faculty. Lists the classes the Registrar has approved.
                                    </p>
                                </div>
                            </header>
                            <footer className="pros-card-foot">
                                <button
                                    type="button" className="btn btn-sm"
                                    disabled={busy !== null}
                                    onClick={() => download('registration')}
                                >
                                    {busy === 'registration' ? 'Preparing…' : 'Download PDF'}
                                </button>
                            </footer>
                        </section>
                    </div>
                </>
            )}
        </div>
    );
}
