import { Link } from 'react-router-dom';
import logo from '../../assets/SENGENlogo.webp';
import SampleSchedule from './SampleSchedule';
import SiteFooter from './SiteFooter';
import LandingNav from './LandingNav';
import AppSection from './AppSection';
import TermStatus from './TermStatus';
import PrepareChecklist, { NEEDED_TO_ENLIST } from './PrepareChecklist';
import { isAndroidBrowser, offerApp } from '../student-app/appRelease';
import { usePublicEnrollment } from '../enrollment-stage/publicEnrollment';
import './landing.css';

/* The signed-out front door at "/". Students arrive here wanting one of three things: enroll for
   the first time, come back for a new term, or get into the account they already have. Login alone
   only served the last of those (and staff), so the other two were small links under the form.
   This page gives each its own way in and explains the process in plain language. Signed-in users
   never see it: "/" is their dashboard (App.jsx → RequireAuth).

   Visual identity: the timetable grid (the thing the scheduler produces) is the page's base
   surface. It runs white-on-blue under the hero and footer and blue-on-white under the body, the
   same 44px/176px grid as the login column and the sidebar.

   Live parts come from /api/public/enrollment: the term and its stage in the hero, whether each way
   in is open on its card, and "What to prepare" from the Registrar's requirement catalog. Each has
   a fallback, so the page still reads right when that request fails: no term line, no open/closed
   note, and the fixed list below. */

const PATHS = [
    {
        to: '/register-sis',
        tag: 'New student',
        title: 'Start your enrollment',
        body: 'Fill out your Student Information Sheet online. You don’t need an account to start.',
        cta: 'Register now',
        gate: 'registration',
        primary: true
    },
    {
        to: '/term-activation',
        tag: 'Returning student',
        title: 'Activate your new term',
        body: 'Coming back for another semester? Confirm your year level and term with your student number.',
        cta: 'Activate my term',
        gate: 'termActivation'
    },
    {
        to: '/login',
        tag: 'Already have an account',
        title: 'Continue your enrollment',
        body: 'Check your documents, choose your subjects, and see your class schedule.',
        cta: 'Sign in'
    }
];

const STEPS = [
    {
        title: 'Register',
        body: 'Submit your Student Information Sheet. The Registrar reviews it and your login arrives by email. On your first sign-in you’ll choose your own password.'
    },
    {
        title: 'Submit your documents',
        body: 'Hand in the documents listed below at the Admission Office.'
    },
    {
        title: 'Enlist and get your schedule',
        body: 'Choose your subjects and sections. SEN-GEN checks for time conflicts, prerequisites, and your unit load before you confirm.'
    }
];

const PREPARE = [
    {
        who: 'Everyone',
        items: [
            'Form 138 / SF9-SHS (Report Card)',
            'Form 137 / SF10-SHS (Permanent Record)',
            'Certificate of Good Moral Character',
            'PSA Birth Certificate'
        ]
    },
    {
        who: 'Transferees also bring',
        items: [
            'Official Transcript of Records',
            'Certificate of Transfer (Honorable Dismissal)'
        ]
    },
    {
        who: 'HRS and HRA students also bring',
        detail: 'Hospitality and Restaurant Services, Hotel and Restaurant Administration',
        items: [
            'Hepatitis A Vaccination Record',
            'Hepatitis B Vaccination Record',
            'Chest X-ray Result'
        ]
    }
];

const QUESTIONS = [
    {
        q: 'I registered. Where is my login?',
        a: 'Look in your email, including the Spam and Promotions folders, for a message from SEN-GEN. It has your temporary password. If nothing has arrived, ask the Admission Office.'
    },
    {
        q: 'Do I need all my documents before I can enlist?',
        a: 'No. You can choose your subjects once the Registrar confirms your registration and approves you to enlist. Hand in any missing documents as soon as you can.'
    },
    {
        q: 'I’m a transferee. What year level will I be in?',
        a: 'You start in 1st year until the Registrar evaluates the subjects you took at your previous school. After that, your year level and remaining subjects are updated in your account.'
    },
    {
        app: true, // only where the app is offered (not inside it, not on an iPhone)
        q: 'Do I need the app?',
        a: 'No. SEN-GEN works in the browser of any phone or computer. The Android app is quicker to open on your phone, saves the files you download straight to it, and updates itself.'
    }
];

/* The answer to "Do I need all my documents?" names the mark the checklist uses, but only when the
   live checklist is showing and something carries it. */
function documentsAnswer(marked) {
    return marked
        ? `Not all of them. You can choose your subjects once the Registrar confirms your registration and approves you to enlist. Papers marked “${NEEDED_TO_ENLIST}” under What to prepare have to be in first. Hand in the rest as soon as you can.`
        : QUESTIONS[1].a;
}

/* "contact details" scrolls to the footer's contact column, flashes it, and moves focus to the
   first contact link. The href keeps it working without JavaScript. */
function showContact(e) {
    const target = document.getElementById('contact');
    if (!target) return;
    e.preventDefault();
    const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    target.scrollIntoView({ behavior: reduceMotion ? 'auto' : 'smooth', block: 'center' });
    target.classList.remove('is-highlighted');
    void target.offsetWidth; // restart the flash if the link is clicked again
    target.classList.add('is-highlighted');
    target.addEventListener('animationend', () => target.classList.remove('is-highlighted'), { once: true });
    target.querySelector('a')?.focus({ preventScroll: true });
}

function LandingPage() {
    const showApp = offerApp();
    const enrollment = usePublicEnrollment();
    const live = enrollment.status === 'ready' ? enrollment.data : null;
    const liveChecklist = live && live.requirements.length > 0;
    const marked = liveChecklist && live.requirements.some(r => r.neededToEnlist);
    return (
        <div className="landing">
            <header className="landing-hero">
                <img className="landing-hero-mark" src={logo} alt="" aria-hidden="true" />
                {/* On Android the hero's own app button is the way in, so the top bar doesn't repeat it. */}
                <LandingNav appLink={!isAndroidBrowser()} />
                <div className="landing-hero-inner">
                    <div className="landing-hero-copy">
                        <h1>Enroll online and get a class schedule with no time conflicts.</h1>
                        <p className="landing-lede">
                            Register, track your requirements, and choose your subjects in one place.
                            You only go to campus to hand in your documents.
                        </p>
                        <TermStatus enrollment={enrollment} />
                        {/* On an Android phone the app is one tap away, so say so where they start reading. */}
                        {isAndroidBrowser() && (
                            <Link className="btn landing-hero-app" to="/get-app">Get the Android app</Link>
                        )}
                    </div>
                    <SampleSchedule />
                </div>
            </header>

            <div className="landing-surface">
                {/* Faint pills and dots taken from the logo's own geometry, kept to the margins. */}
                <div className="landing-shapes" aria-hidden="true">
                    <span className="shape-pill s1" />
                    <span className="shape-dot s2" />
                    <span className="shape-pill s3" />
                    <span className="shape-dot s4" />
                    <span className="shape-pill s5" />
                    <span className="shape-dot s6" />
                </div>
                <main className="landing-main">
                    <section className="landing-paths" aria-labelledby="paths-title">
                        <h2 id="paths-title" className="sr-only">Where are you in your enrollment?</h2>
                        {PATHS.map(p => (
                            <Link key={p.to} to={p.to} className={`landing-path${p.primary ? ' is-primary' : ''}`}>
                                <span className="landing-path-tag">
                                    {p.tag}
                                    {p.gate && live?.term && (
                                        <span className={`landing-path-state${live[p.gate].open ? ' is-open' : ''}`}>
                                            {live[p.gate].open ? 'Open now' : 'Closed for now'}
                                        </span>
                                    )}
                                </span>
                                <strong>{p.title}</strong>
                                <span className="landing-path-body">{p.body}</span>
                                <span className="landing-path-cta">{p.cta}</span>
                            </Link>
                        ))}
                    </section>

                    <section className="landing-section" aria-labelledby="steps-title">
                        <h2 id="steps-title">How enrollment works</h2>
                        <ol className="landing-steps">
                            {STEPS.map((s, i) => (
                                <li key={s.title}>
                                    <span className="landing-step-num" aria-hidden="true">{i + 1}</span>
                                    <div>
                                        <h3>{s.title}</h3>
                                        <p>{s.body}</p>
                                    </div>
                                </li>
                            ))}
                        </ol>
                    </section>

                    <section className="landing-section" aria-labelledby="prepare-title">
                        <h2 id="prepare-title">What to prepare</h2>
                        <p className="landing-section-lede">
                            {liveChecklist
                                ? 'Pick your student type and program to see the papers to bring. After you register, your account shows the same checklist and what the Admission Office has already received.'
                                : 'This is the usual list. After you register, your account shows the exact checklist for your program and what the Admission Office has already received.'}
                        </p>
                        {liveChecklist ? (
                            <PrepareChecklist programs={live.programs} requirements={live.requirements} />
                        ) : (
                            <div className="landing-prepare">
                                {PREPARE.map(group => (
                                    <div key={group.who} className="landing-prepare-col">
                                        <h3>{group.who}</h3>
                                        {group.detail && <p className="landing-prepare-detail">{group.detail}</p>}
                                        <ul>
                                            {group.items.map(item => <li key={item}>{item}</li>)}
                                        </ul>
                                    </div>
                                ))}
                            </div>
                        )}
                    </section>

                    {showApp && <AppSection />}

                    <section className="landing-section landing-faq" aria-labelledby="faq-title">
                        <div className="landing-faq-intro">
                            <h2 id="faq-title">Questions students ask</h2>
                            <p className="landing-section-lede">
                                Can’t find your answer here? Call or email the campus using
                                the <a href="#contact" onClick={showContact}>contact details</a> at the bottom of this page.
                            </p>
                        </div>
                        <div className="landing-faq-list">
                            {QUESTIONS.filter(item => showApp || !item.app).map(({ q, a }, i) => (
                                <details key={q}>
                                    <summary>{q}</summary>
                                    <p>{i === 1 ? documentsAnswer(marked) : a}</p>
                                </details>
                            ))}
                        </div>
                    </section>
                </main>
            </div>

            <SiteFooter />
        </div>
    );
}

export default LandingPage;
