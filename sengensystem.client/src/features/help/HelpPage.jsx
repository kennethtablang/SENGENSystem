import { Icon } from '../shell/AppLayout';
import { version } from '../../../package.json';
import logo from '../../assets/SENGENlogo.webp';
import { LegalLinks } from '../legal/ConsentNotice';
import { useAuth } from '../auth/useAuth';
import { releases } from './changelog';
import './help.css';

/* The enrollment-to-scheduling journey, in order. */
const steps = [
    {
        icon: 'idcard',
        title: 'Register',
        text: 'New students and transferees fill out the digital Student Information Sheet — no account needed — and receive a student number. The Admission Office assigns the official Student ID later. Returning students simply request term activation with their student number.'
    },
    {
        icon: 'file',
        title: 'Hand in & track documents',
        text: 'Bring the papers on your checklist, such as your Form 138 and PSA birth certificate, to the Admission Office in person — nothing is uploaded online. Staff record each paper as it arrives, so you can track your checklist here and get reminders for anything still missing.'
    },
    {
        icon: 'check',
        title: 'Get pre-authorized',
        text: 'Once the Registrar confirms your registration, you are cleared for online slot selection, by staff or automatically if the school has turned that on. Papers still missing from your checklist do not hold this up, but hand them in as soon as you can.'
    },
    {
        icon: 'listcheck',
        title: 'Enlist in subjects',
        text: 'The page recommends the subjects your curriculum asks for this term, each with a class that does not overlap the others. Enroll in all of them in one click, or reserve seats one by one. Every request is conflict-checked, and seats are first-come, first-served. The Registrar approves requests, or the system does at once if the school has turned that on.'
    },
    {
        icon: 'bolt',
        title: 'Schedules are generated',
        text: 'The Academic Head allocates subjects to faculty first — the engine places that allocation, it never invents one. It then builds a timetable with zero room, faculty, or class-block conflicts, within capacity and unit-load limits, while optimizing time preferences and idle gaps. Manual fine-tuning happens on a drag-and-drop board.'
    },
    {
        icon: 'send',
        title: 'Schedules are published',
        text: 'The Registrar publishes the finalized timetable. Students and faculty are notified by email the moment it goes live.'
    },
    {
        icon: 'calendar',
        title: 'See your week',
        text: 'Your personal weekly timetable appears under My schedule — every approved subject with its room, time, and instructor.'
    }
];

/* The two subsystems beside enrollment, each in the order the student meets it. */
const subsystems = [
    {
        title: 'OJT monitoring',
        sub: 'For students enrolled in an OJT subject.',
        steps: [
            'Enter your agency’s details under My OJT and submit them. The Academic Head or your OJT Coordinator confirms or returns them.',
            'The Academic Head generates the MOA. Pick it up at the admin office and have your agency sign it. If your agency uses its own MOA and terms, upload them under My OJT first. The school must accept the terms; then the agency and the school sign, and you upload the signed copy.',
            'Once the Academic Head marks you ready, time in and time out each duty day, write the day’s journal, and submit the day for review.',
            'Approved hours add up until you reach the required total. An OJT not finished this term stays open next term.'
        ]
    },
    {
        title: 'Student clearance',
        sub: 'While the clearance period is open.',
        steps: [
            'Request your clearance under My clearance. The Academic Head approves or declines it.',
            'Request each office’s signature in order, starting with the Cashier. The page shows your number in the queue.',
            'If an office puts you on hold, the page says what is missing. Settle it, upload the proof if you have one, and request the signature again.',
            'After the School Admin’s final approval, download your certificate. Anyone can check it with its QR code.',
            'Finish the clearance before the next term. With an unfinished clearance you cannot activate or enlist, unless the Academic Head allows it for that term. You can still finish it after the period closes.'
        ]
    }
];

const roles = [
    {
        name: 'Student',
        text: 'Registers, tracks document requirements, enlists in published sections, and views their weekly schedule. Records their OJT and requests their clearance.'
    },
    {
        name: 'Faculty Member',
        text: 'Sets time preferences, and views their assigned teaching load and weekly schedule once published. If the Academic Head makes you an OJT Coordinator, you also review the attendance, duty days and journals of your program’s OJT students.'
    },
    {
        name: 'Admission Officer',
        text: 'Validates term activations, manages document checklists, pre-authorizes students for enlistment, and records or imports official student numbers.'
    },
    {
        name: 'Registrar',
        text: 'Reviews registrations, imports pre-enrollment lists, approves slot requests, publishes schedules, records the term’s results, and runs reports.'
    },
    {
        name: 'Academic Head',
        text: 'Maintains curricula and class sections, allocates faculty load, and generates and refines the class schedule. Reviews OJT students, decides clearance requests, and downloads the backups of uploaded files.'
    },
    {
        name: 'Cashier',
        text: 'Signs first on every student clearance: checks balances, posts deficiencies, and records promissory notes.'
    },
    {
        name: 'School Admin',
        text: 'Oversees everything: school years, buildings and rooms, curricula, schedules, reports, the audit trail, and the clearance’s final approval. User accounts, system parameters, and the rating survey belong to the Super Admin; OJT Monitoring to the Academic Head, the OJT Coordinators and the Super Admin.'
    }
];

const faqs = [
    {
        q: 'My agency has its own MOA. Do we still sign the school’s?',
        a: 'No, but the school must accept the agency’s terms first. Once the agency’s details are confirmed, upload the terms under My OJT. After they are accepted, have the agency’s own MOA signed by both sides and upload it: one PDF from a scanner, or a clear photo of every page. The Academic Head checks it, then accepts it or tells you what to correct.'
    },
    {
        q: 'I timed in or out by mistake. Can I fix it?',
        a: 'Yes. You can undo it right after, or correct the time with a reason until the day is submitted. Corrections stay visible to the Academic Head.'
    },
    {
        q: 'The clearance period closed and mine is not finished. What now?',
        a: 'It stays open and is marked late. Keep requesting the remaining signatures, even after the next term starts.'
    },
    {
        q: 'I’m a new student — do I need an account to register?',
        a: 'No. The digital Student Information Sheet is open to everyone. Submitting it issues your student number, starts your document checklist and makes your SEN-GEN sign-in: the login and a temporary password are emailed to you, and you choose your own password the first time you sign in.'
    },
    {
        q: 'I studied here before — how do I enroll for the new term?',
        a: 'Use the term activation request with your student number and last name. The Admission Office validates it and you’ll get a confirmation email once you’re active for the semester.'
    },
    {
        q: 'How do I know which subjects to take?',
        a: 'Open Subject enlistment. Your recommended subjects come from your curriculum, for your year level and the current term, plus any subject you have to take again. Subjects you have passed are left out, and one that needs another subject first says which. My subjects shows your whole curriculum.'
    },
    {
        q: 'Am I a regular or an irregular student?',
        a: 'You are irregular if you transferred from another school or moved to another course here. The Registrar evaluates your previous subjects, credits the ones that count in your course, and you take the rest. Your list can then mix subjects and blocks of different years. Every other student is regular. The enlistment page says which one you are.'
    },
    {
        q: 'Why can’t I request a slot in a section?',
        a: 'Common reasons: you’re not yet pre-authorized (your registration is not confirmed yet), your credit evaluation is not finished (transferees and students who moved to another course), an earlier clearance is unfinished, the section is full, it overlaps a slot you already hold, or it is not one of your subjects. The enlistment page tells you which one applies.'
    },
    {
        q: 'I want to move to another course. What happens?',
        a: 'Ask the Registrar, who moves you with Shift course. Subjects you passed that the new course also has carry over; the Registrar rules on the rest, as for a transferee, and you enlist once that is done. Your results in the old course stay on file.'
    },
    {
        q: 'For staff: can I do the same thing for many students at once?',
        a: 'Yes. Choose Select several on Registration (SIS) or Term activations, tick the students, then confirm or approve them together. Start selecting students does the same on Pre-authorization. Anyone who needs your own decision is skipped and listed with the reason. On Document requirements, open a student and choose Mark all received when they hand in a complete folder. On Assign student number, import the records system’s list.'
    },
    {
        q: 'For staff: where do I see what is waiting for me?',
        a: 'On your dashboard, under Your work today. Each line opens the page where it is done. OJT and clearance work is on their own overviews instead: OJT overview at the top of OJT Monitoring, and Clearance overview at the top of Student Clearance.'
    },
    {
        q: 'For the Registrar: where is Close the term?',
        a: 'On Academic records, if the Super Admin has turned it on in System parameters. It records every approved subject with no result as passed, so you enter only the failures and drops. While it is off, record the results on each student’s sheet or by Excel import.'
    },
    {
        q: 'When will my class schedule appear?',
        a: 'Under My schedule, as soon as the Registrar publishes the semester’s timetable and your slot requests are approved. Until then, faculty may see a draft preview of their own load.'
    },
    {
        q: 'How are schedules guaranteed conflict-free?',
        a: 'Generation is a constraint-satisfaction search built on six hard constraints it can never violate: no room double-booking, no faculty double-assignment, room capacity (and laboratory requirement) met, faculty load within the STI unit ceiling, faculty only ever on subjects they were allocated, and no student block scheduled twice at once. On top of those guarantees it optimizes three soft constraints — preferred teaching windows, minimal idle gaps for students and staff, and equitable load — and reports how it did on each, so the Academic Head can see the trade-offs rather than take them on trust. A soft constraint is never traded for a hard one.'
    },
    {
        q: 'Why does generation ask me to allocate faculty load first?',
        a: 'The engine does not decide who teaches what — you do, on the Faculty load page. It takes your allocation and places it into rooms and time slots. That is what makes "faculty only teach subjects they were allocated" a structural guarantee rather than a rule that might be missed. The trade-off is that a section with no allocation stops generation, naming exactly what is missing. It also means the engine cannot rebalance an uneven load: it measures the spread and flags it for you to correct.'
    },
    {
        q: 'Why don’t I see a module someone else has?',
        a: 'Navigation is role-based — you only see the functions your role is allowed to use. If you believe you’re missing something, ask the School Admin, who sets what each role can use on the Role access page.'
    },
    {
        q: 'I forgot my password. What do I do?',
        a: 'On the sign-in page, choose “Forgot password?” and enter your email. A link to set a new password arrives in your inbox and works for 60 minutes. If you no longer have that email account, ask the Super Admin to reset your password.'
    }
];

/* "**Clearance:** request..." with the bold part as bold. */
function Change({ text }) {
    const bold = text.match(/^\*\*(.+?)\*\*(.*)$/);
    return <li>{bold ? <><strong>{bold[1]}</strong>{bold[2]}</> : text}</li>;
}

function HelpPage() {
    const { user } = useAuth();
    // A student has no use for a list of staff functions.
    const history = releases.map(release => ({
        ...release,
        groups: release.groups.filter(g => g.title !== 'Staff' || user?.role !== 'Student')
    }));

    return (
        <div className="help-page">
            <section className="card help-hero rise">
                <img src={logo} alt="" className="help-logo" />
                <div className="help-hero-main">
                    <h2>
                        SEN-GEN
                        <span className="chip chip-yellow">v{version}</span>
                    </h2>
                    <p className="help-tagline">
                        Automated class scheduling and online enrollment for STI College Alaminos —
                        from your first registration form to your finished weekly timetable.
                    </p>
                </div>
            </section>

            <section className="help-section rise rise-1">
                <h3>How enrollment works</h3>
                <p className="help-section-sub">The whole journey, from sign-up to schedule.</p>
                <ol className="help-steps">
                    {steps.map((step, i) => (
                        <li className="card help-step" key={step.title}>
                            <span className="help-step-num" aria-hidden="true">{i + 1}</span>
                            <span className="help-step-icon">
                                <Icon name={step.icon} />
                            </span>
                            <div>
                                <h4>{step.title}</h4>
                                <p>{step.text}</p>
                            </div>
                        </li>
                    ))}
                </ol>
            </section>

            <section className="help-section rise rise-2">
                <h3>OJT Monitoring and Student Clearance</h3>
                <p className="help-section-sub">Two subsystems beside enrollment, each with its own pages in the sidebar. What to do, in order.</p>
                <div className="help-roles">
                    {subsystems.map(s => (
                        <div className="card help-role" key={s.title}>
                            <span className="chip chip-blue">{s.title}</span>
                            <p>{s.sub}</p>
                            <ol className="help-substeps">
                                {s.steps.map(step => <li key={step}>{step}</li>)}
                            </ol>
                        </div>
                    ))}
                </div>
            </section>

            <section className="help-section rise rise-2">
                <h3>Who does what</h3>
                <p className="help-section-sub">Every account has one role; your sidebar shows only your functions.</p>
                <div className="help-roles">
                    {roles.map(role => (
                        <div className="card help-role" key={role.name}>
                            <span className="chip chip-blue">{role.name}</span>
                            <p>{role.text}</p>
                        </div>
                    ))}
                </div>
            </section>

            <section className="help-section rise rise-3">
                <h3>Frequently asked questions</h3>
                <div className="card help-faq">
                    {faqs.map(faq => (
                        <details key={faq.q}>
                            <summary>
                                {faq.q}
                                <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor"
                                    strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                                    <path d="m6 9 6 6 6-6" />
                                </svg>
                            </summary>
                            <p>{faq.a}</p>
                        </details>
                    ))}
                </div>
            </section>

            <section className="help-section rise rise-3" id="whats-new">
                <h3>What’s new</h3>
                <p className="help-section-sub">What changed in each version of SEN-GEN.</p>
                <div className="card help-faq">
                    {history.map((release, i) => (
                        <details key={release.version} open={i === 0}>
                            <summary>
                                <span>
                                    Version {release.version}
                                    <span className="help-release-date">{release.date}</span>
                                </span>
                                <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor"
                                    strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                                    <path d="m6 9 6 6 6-6" />
                                </svg>
                            </summary>
                            {release.groups.map(group => (
                                <div className="help-release-group" key={group.title}>
                                    <h4>{group.title}</h4>
                                    <ul>{group.changes.map(text => <Change key={text} text={text} />)}</ul>
                                </div>
                            ))}
                        </details>
                    ))}
                </div>
            </section>

            <section className="card help-about rise rise-4">
                <h3>About this system</h3>
                <p>
                    SEN-GEN was built as a Master&rsquo;s capstone project for STI College Alaminos to replace
                    manual, spreadsheet-based scheduling and paper enrollment with a single conflict-free,
                    auditable workflow. For questions about your enrollment, visit the Registrar&rsquo;s or
                    Admission Office on campus.
                </p>
                <div className="help-tech" aria-label="Technology">
                    <span className="chip chip-muted">React</span>
                    <span className="chip chip-muted">.NET minimal APIs</span>
                    <span className="chip chip-muted">SQL Server</span>
                    <span className="chip chip-muted">FullCalendar</span>
                    <span className="chip chip-muted">CSP scheduling engine</span>
                </div>
                <p className="help-legal">
                    Using SEN-GEN means agreeing to its Terms and Conditions. How your personal data is
                    collected, used, and protected under the Data Privacy Act of 2012 is set out in the
                    Privacy Policy.
                </p>
                <LegalLinks className="help-legal-links" />
            </section>
        </div>
    );
}

export default HelpPage;
