import { Link } from 'react-router-dom';
import { downloadUrl, isAndroidBrowser, isAppleMobile, sizeLabel } from './appRelease';

/* The download action and the facts a student checks before tapping it. Shared by the landing
   page's app section and the /get-app page, so both say the same thing in every case: no release
   yet, the list could not be read, an iPhone, or a computer (where the APK is no use). */
export default function AppDownload({ release, installLink = false }) {
    const { status, latest } = release;
    const onComputer = !isAndroidBrowser() && !isAppleMobile();
    const address = typeof window !== 'undefined' ? `${window.location.host}/get-app` : '/get-app';

    if (isAppleMobile()) {
        return (
            <p className="app-dl-note">
                The app is for Android phones. On an iPhone or iPad, use SEN-GEN in Safari. It has the same functions.
            </p>
        );
    }

    if (status === 'none') {
        return (
            <p className="app-dl-note">
                The app isn’t ready to download yet. Until it is, use SEN-GEN in your phone’s browser.
            </p>
        );
    }

    if (status === 'error') {
        return (
            <p className="app-dl-note">
                The download couldn’t be checked just now. <Link to="/get-app">Open the download page</Link> to try again.
            </p>
        );
    }

    return (
        <div className="app-dl">
            <div className="app-dl-actions">
                {status === 'ready' ? (
                    <a className="btn btn-primary app-dl-btn" href={downloadUrl(latest)} download>
                        <AndroidIcon />Download for Android
                    </a>
                ) : (
                    /* Still reading the release list: the same button, pointing to the page that has it. */
                    <Link className="btn btn-primary app-dl-btn" to="/get-app"><AndroidIcon />Download for Android</Link>
                )}
                {installLink && <Link className="app-dl-link" to="/get-app">How to install</Link>}
            </div>
            <p className="app-dl-fine">
                {latest
                    ? <>Version {latest.version}, {sizeLabel(latest.size)}. Needs Android 10 or newer.</>
                    : <>Needs Android 10 or newer.</>}
            </p>
            {onComputer && (
                <p className="app-dl-fine">
                    On a computer? Open <strong className="app-dl-address">{address}</strong> on your Android phone.
                </p>
            )}
        </div>
    );
}

function AndroidIcon() {
    return (
        <svg className="app-dl-icon" viewBox="0 0 24 24" aria-hidden="true" focusable="false">
            <path fill="currentColor" d="M17.6 9.48l1.84-3.18a.38.38 0 0 0-.66-.38l-1.86 3.22a11.4 11.4 0 0 0-9.84 0L5.22 5.92a.38.38 0 0 0-.66.38L6.4 9.48A10.8 10.8 0 0 0 1 18h22a10.8 10.8 0 0 0-5.4-8.52ZM7 15.25a1.25 1.25 0 1 1 0-2.5 1.25 1.25 0 0 1 0 2.5Zm10 0a1.25 1.25 0 1 1 0-2.5 1.25 1.25 0 0 1 0 2.5Z" />
        </svg>
    );
}
