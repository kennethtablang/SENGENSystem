import { Link } from 'react-router-dom';
import logo from '../../assets/SENGENlogo.webp';
import LandingNav from '../landing/LandingNav';
import SiteFooter from '../landing/SiteFooter';
import PhoneShowcase from './PhoneShowcase';
import AppDownload from './AppDownload';
import StudentAppReleases from './StudentAppReleases';
import { useAppRelease } from './appRelease';
import { inStudentApp } from '../shell/studentApp';
import { fmtDate } from '../ojt/format';
import '../landing/landing.css';
import './appPromo.css';
import './studentApp.css';

/* /get-app: the public download page, the address to give students (posters, the landing page,
   the footer). It wears the landing page's look so a student arriving from either recognises it.
   Inside the app it shows the installed version and the update check instead. */

const STEPS = [
    {
        title: 'Download',
        body: <>On your Android phone, tap <strong>Download for Android</strong> on this page.</>
    },
    {
        title: 'Install',
        body: <>Open the downloaded file and tap <strong>Install</strong>. If Android asks, allow your browser to install apps from this source.</>
    },
    {
        title: 'Sign in',
        body: <>Open SEN-GEN and sign in with your student account, the same email and password you use on the website.</>
    }
];

export default function GetAppPage() {
    const release = useAppRelease();

    if (inStudentApp()) {
        return (
            <main className="sapp-public">
                <div className="sapp-public-inner">
                    <Link to="/" className="sapp-home"><img src={logo} alt="" />SEN-GEN</Link>
                    <h1>SEN-GEN app</h1>
                    <StudentAppReleases />
                </div>
            </main>
        );
    }

    return (
        <div className="landing get-app">
            <header className="landing-hero get-app-hero">
                <img className="landing-hero-mark" src={logo} alt="" aria-hidden="true" />
                <LandingNav appLink={false} />
                <div className="landing-hero-inner get-app-hero-inner">
                    <div className="landing-hero-copy">
                        <h1>The SEN-GEN app for Android</h1>
                        <p className="landing-lede">
                            Your student account on your phone: follow your enrollment, choose your subjects,
                            and see your class schedule. It updates itself when there is a new version.
                        </p>
                        <AppDownload release={release} />
                    </div>
                    <div className="get-app-visual">
                        <PhoneShowcase />
                    </div>
                </div>
            </header>

            <div className="landing-surface">
                <main className="landing-main get-app-main">
                    {release.status !== 'none' && (
                        <section className="landing-section" aria-labelledby="install-title">
                            <h2 id="install-title">How to install</h2>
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
                            <p className="get-app-note">
                                The app comes from this page, not the Play Store, so Android may say it’s from an
                                unknown source. Only install the file you downloaded here.
                            </p>
                        </section>
                    )}

                    <section className="landing-section get-app-split" aria-labelledby="other-title">
                        <div>
                            <h2 id="other-title">No Android phone?</h2>
                            <p className="landing-section-lede">
                                Use SEN-GEN in the browser of any iPhone, older phone or computer. It has the same
                                functions. The app is for student accounts only: faculty and staff sign in on the website.
                            </p>
                            <Link className="btn btn-sm get-app-signin" to="/login">Sign in on the website</Link>
                        </div>

                        {release.releases.length > 0 && (
                            <div className="get-app-releases">
                                <h2 id="news-title">What’s new</h2>
                                <ul>
                                    {release.releases.map(r => (
                                        <li key={r.build}>
                                            <div className="get-app-release-head">
                                                <strong>Version {r.version}</strong>
                                                <span>{fmtDate(r.releasedOn)}</span>
                                            </div>
                                            <ul>{r.notes.map(note => <li key={note}>{note}</li>)}</ul>
                                        </li>
                                    ))}
                                </ul>
                            </div>
                        )}
                    </section>
                </main>
            </div>

            <SiteFooter appLink={false} />
        </div>
    );
}
