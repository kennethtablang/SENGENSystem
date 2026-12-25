import { useEffect, useState } from 'react';
import { apiFetch } from '../shell/apiClient';
import { checkForAppUpdate, inStudentApp, installedApp } from '../shell/studentApp';
import { fmtDate } from '../ojt/format';
import './studentApp.css';

/* The student app: download it (in a browser), or see the installed version and check for an update
   (inside the app). Shown on the public /get-app page and on the student's own "SEN-GEN app" page. */

const STEPS = [
    <>On your Android phone, tap <strong>Download for Android</strong>.</>,
    <>Open the downloaded file. If Android asks, allow your browser to install apps from this source.</>,
    <>Tap <strong>Install</strong>, open SEN-GEN, and sign in with your student account.</>
];

const size = (bytes) => `${(bytes / 1024 / 1024).toFixed(1)} MB`;

export default function StudentAppReleases() {
    const [data, setData] = useState(null);
    const [error, setError] = useState(null);
    const installed = installedApp();

    useEffect(() => {
        let active = true;
        apiFetch('/api/student-app/releases', { auth: false })
            .then(result => { if (active) setData(result); })
            .catch(err => { if (active) setError(err.message); });
        return () => { active = false; };
    }, []);

    if (error) return <div className="alert" role="alert">{error}</div>;
    if (!data) return <p className="reg-empty"><span className="loading-later">Loading…</span></p>;

    const { latest, releases } = data;
    const updateReady = installed && latest && latest.build > installed.build;

    return (
        <div className="sapp">
            <section className="card sapp-main">
                {inStudentApp() ? (
                    <>
                        <h3>Version {installed?.version ?? 'unknown'}</h3>
                        <p>{updateReady ? `Version ${latest.version} is available.` : 'You have the latest version.'} The app looks for updates each time you open it.</p>
                        <button type="button" className="btn btn-primary" onClick={checkForAppUpdate}>
                            {updateReady ? 'Update now' : 'Check for updates'}
                        </button>
                    </>
                ) : latest ? (
                    <>
                        <h3>SEN-GEN for students</h3>
                        <p>Enlist, see your schedule, time in and out of your OJT, and follow your clearance from your phone. The app updates itself when there is a new version.</p>
                        <a className="btn btn-primary" href={`/api/student-app/releases/${latest.build}/download`} download>Download for Android</a>
                        <p className="sapp-fine">Version {latest.version} · {size(latest.size)} · Android 10 or newer · student accounts only</p>
                    </>
                ) : (
                    <>
                        <h3>SEN-GEN for students</h3>
                        <p>The app is not available to download yet. You can use SEN-GEN in your phone’s browser in the meantime.</p>
                    </>
                )}
            </section>

            {!inStudentApp() && latest && (
                <section className="card sapp-card">
                    <h3>How to install</h3>
                    <ol className="sapp-steps">{STEPS.map((step, i) => <li key={i}>{step}</li>)}</ol>
                    <p className="sapp-fine">Using an iPhone or an older Android phone? Use SEN-GEN in your browser. It has the same functions.</p>
                </section>
            )}

            {releases.length > 0 && (
                <section className="card sapp-card">
                    <h3>What’s new</h3>
                    <ul className="sapp-releases">
                        {releases.map(r => (
                            <li key={r.build}>
                                <div className="sapp-release-head">
                                    <strong>Version {r.version}</strong>
                                    <span>{fmtDate(r.releasedOn)}</span>
                                    {installed?.build === r.build && <span className="chip chip-blue">Installed</span>}
                                </div>
                                <ul>{r.notes.map(note => <li key={note}>{note}</li>)}</ul>
                            </li>
                        ))}
                    </ul>
                </section>
            )}
        </div>
    );
}
