import { useEffect, useMemo, useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { version } from '../../../package.json';
import { useAuth } from '../auth/useAuth';
import { searchableItems } from '../shell/nav';
import { notifyError } from '../shell/notify';
import { formatPHT } from '../registration/options';
import { submitFeedback, listMyFeedback, fetchScreenshot } from './api';
import { openBlob } from '../shell/download';
import { KINDS, SEVERITIES, statusLabel, statusChip, kindLabel, STEPS } from './meta';
import '../registration/registration.css';
import './feedback.css';

/* Report a problem or send feedback (any signed-in user).

   The page has two jobs. The form takes a report with enough context to act on: which page, what
   happened, how badly it gets in the way, and an optional screenshot. Then the page thanks the
   reporter and keeps them informed. The "Your reports" list shows each report's status and the
   team's reply; the server also sends a bell notice and an email when a report is fixed. */

const TITLE_MAX = 150;
const DESCRIPTION_MAX = 4000;
const SHOT_MAX_EDGE = 1600;

const EMPTY = { kind: 'Bug', pagePath: '', title: '', description: '', severity: '' };

/* Re-encodes a picture as a JPEG no wider or taller than SHOT_MAX_EDGE. That keeps uploads small,
   and redrawing on a canvas drops the photo's metadata (a phone picture's location among it). */
function downscale(file) {
    return new Promise((resolve, reject) => {
        const url = URL.createObjectURL(file);
        const img = new Image();
        img.onload = () => {
            const scale = Math.min(1, SHOT_MAX_EDGE / Math.max(img.width, img.height));
            const canvas = document.createElement('canvas');
            canvas.width = Math.round(img.width * scale);
            canvas.height = Math.round(img.height * scale);
            const ctx = canvas.getContext('2d');
            ctx.fillStyle = '#ffffff';
            ctx.fillRect(0, 0, canvas.width, canvas.height);
            ctx.drawImage(img, 0, 0, canvas.width, canvas.height);
            URL.revokeObjectURL(url);
            canvas.toBlob(blob => (blob ? resolve(blob) : reject(new Error('Could not read that picture.'))),
                'image/jpeg', 0.85);
        };
        img.onerror = () => {
            URL.revokeObjectURL(url);
            reject(new Error('That file is not a picture SEN-GEN can read.'));
        };
        img.src = url;
    });
}

function browserInfo() {
    const s = window.screen;
    return `SEN-GEN ${version} | ${navigator.userAgent} | screen ${s.width}x${s.height} | window ${window.innerWidth}x${window.innerHeight}`;
}

export default function FeedbackPage() {
    const { user } = useAuth();
    const location = useLocation();
    const navigate = useNavigate();
    const from = location.state?.from || new URLSearchParams(location.search).get('from') || '';

    // The pages this user can open, so "Where did it happen?" names things they recognise.
    const pages = useMemo(
        () => searchableItems(user.role).filter(i => i.to !== '/feedback'),
        [user.role]
    );

    const [form, setForm] = useState(() => ({
        ...EMPTY,
        pagePath: pages.some(p => p.to === from) ? from : ''
    }));
    const [shot, setShot] = useState(null); // { blob, url }
    const [errors, setErrors] = useState({});
    const [busy, setBusy] = useState(false);
    const [thanks, setThanks] = useState(null);
    const [reports, setReports] = useState([]);
    const [loadingReports, setLoadingReports] = useState(true);
    const [reload, setReload] = useState(0);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const data = await listMyFeedback();
                if (active) setReports(data.reports);
            } catch (err) {
                if (active) notifyError(err.message);
            } finally {
                if (active) setLoadingReports(false);
            }
        })();
        return () => { active = false; };
    }, [reload]);

    // Release the preview when it is replaced or the page closes.
    useEffect(() => () => { if (shot?.url) URL.revokeObjectURL(shot.url); }, [shot]);

    const set = (key, value) => {
        setForm(f => ({ ...f, [key]: value }));
        setErrors(e => ({ ...e, [key]: undefined }));
    };

    async function attach(file) {
        if (!file) return;
        if (!file.type.startsWith('image/')) {
            setErrors(e => ({ ...e, screenshot: 'Attach a picture (PNG or JPEG).' }));
            return;
        }
        try {
            const blob = await downscale(file);
            setShot({ blob, url: URL.createObjectURL(blob) });
            setErrors(e => ({ ...e, screenshot: undefined }));
        } catch (err) {
            setErrors(e => ({ ...e, screenshot: err.message }));
        }
    }

    // A screenshot pasted anywhere on the form (Print Screen, then Ctrl+V) is attached directly.
    function onPaste(e) {
        const item = [...(e.clipboardData?.items || [])].find(i => i.type.startsWith('image/'));
        if (item) {
            e.preventDefault();
            attach(item.getAsFile());
        }
    }

    function validate() {
        const next = {};
        if (!form.title.trim()) next.title = 'Give your report a short title.';
        if (form.description.trim().length < 10) next.description = 'Describe what happened in a sentence or two.';
        if (form.kind === 'Bug' && !form.severity) next.severity = 'Say how much the problem affects your work.';
        setErrors(next);
        return Object.keys(next).length === 0;
    }

    async function submit(e) {
        e.preventDefault();
        if (!validate()) return;
        setBusy(true);
        try {
            const result = await submitFeedback({
                kind: form.kind,
                title: form.title.trim(),
                description: form.description.trim(),
                severity: form.kind === 'Bug' ? form.severity : null,
                pagePath: form.pagePath,
                browserInfo: browserInfo(),
                screenshot: shot?.blob
            });
            setThanks({ reference: result.reference, kind: form.kind });
            setForm({ ...EMPTY });
            setShot(null);
            setReload(v => v + 1);
            window.scrollTo({ top: 0, behavior: 'smooth' });
        } catch (err) {
            const fieldErrors = Object.fromEntries(
                Object.entries(err.fieldErrors || {}).map(([k, v]) => [k, Array.isArray(v) ? v[0] : v]));
            setErrors(fieldErrors);
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    const kind = KINDS.find(k => k.key === form.kind);

    return (
        <div className="reg-page fb-page">
            <header className="reg-head">
                <div>
                    <h2>Report a problem or send feedback</h2>
                    <p className="reg-sub">
                        Found something that doesn't work, or have an idea that would make SEN-GEN better?
                        Tell us here. Every report is read by the system administrators, and we'll let you
                        know, in the app and by email, when it has been taken care of.
                    </p>
                </div>
            </header>

            {thanks ? (
                <section className="card fb-thanks" role="status" aria-live="polite">
                    <div className="fb-thanks-mark" aria-hidden="true">
                        <svg viewBox="0 0 24 24" width="34" height="34" fill="none" stroke="currentColor"
                            strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round">
                            <path d="M20 6 9 17l-5-5" />
                        </svg>
                    </div>
                    <div>
                        <h3>Thank you, {user.firstName}!</h3>
                        <p>
                            Your {kindLabel(thanks.kind)} was received as{' '}
                            <strong className="fb-ref">{thanks.reference}</strong>. We appreciate you taking the
                            time. Reports like yours are how SEN-GEN gets better for everyone.
                        </p>
                        <p className="fb-thanks-next">
                            A confirmation is on its way to <strong>{user.email}</strong>.{' '}
                            {thanks.kind === 'Bug'
                                ? "We'll email you again as soon as the problem is fixed."
                                : "We'll email you again once it has been reviewed."}
                        </p>
                        <div className="fb-thanks-actions">
                            <button type="button" className="btn btn-primary" onClick={() => setThanks(null)}>
                                Send another report
                            </button>
                            {from && (
                                <button type="button" className="btn btn-ghost" onClick={() => navigate(from)}>
                                    Go back to where I was
                                </button>
                            )}
                        </div>
                    </div>
                </section>
            ) : (
                <form className="card fb-form" onSubmit={submit} onPaste={onPaste} noValidate>
                    <fieldset className="fb-kinds">
                        <legend>What would you like to tell us?</legend>
                        {KINDS.map(k => (
                            <label key={k.key} className={`fb-kind${form.kind === k.key ? ' is-on' : ''}`}>
                                <input
                                    type="radio" name="kind" value={k.key}
                                    checked={form.kind === k.key}
                                    onChange={() => set('kind', k.key)}
                                />
                                <strong>{k.label}</strong>
                                <span>{k.hint}</span>
                            </label>
                        ))}
                    </fieldset>

                    <div className="field">
                        <label htmlFor="fb-page">Where in SEN-GEN?</label>
                        <select id="fb-page" value={form.pagePath} onChange={e => set('pagePath', e.target.value)}>
                            <option value="">Not sure / everywhere</option>
                            {pages.map(p => <option key={p.to} value={p.to}>{p.label}</option>)}
                        </select>
                    </div>

                    <div className="field">
                        <label htmlFor="fb-title">Title</label>
                        <input
                            id="fb-title" type="text" maxLength={TITLE_MAX}
                            placeholder={kind.titlePlaceholder}
                            value={form.title} onChange={e => set('title', e.target.value)}
                            aria-invalid={!!errors.title}
                        />
                        {errors.title
                            ? <span className="field-error">{errors.title}</span>
                            : <span className="field-hint">{form.title.length}/{TITLE_MAX}</span>}
                    </div>

                    <div className="field">
                        <label htmlFor="fb-desc">{kind.descriptionLabel}</label>
                        <textarea
                            id="fb-desc" rows={6} maxLength={DESCRIPTION_MAX}
                            placeholder={kind.descriptionPlaceholder}
                            value={form.description} onChange={e => set('description', e.target.value)}
                            aria-invalid={!!errors.description}
                        />
                        {errors.description
                            ? <span className="field-error">{errors.description}</span>
                            : <span className="field-hint">{form.description.length}/{DESCRIPTION_MAX}</span>}
                    </div>

                    {form.kind === 'Bug' && (
                        <fieldset className="fb-severity">
                            <legend>How much does it affect your work?</legend>
                            {SEVERITIES.map(s => (
                                <label key={s.key} className={`fb-sev fb-sev-${s.key.toLowerCase()}${form.severity === s.key ? ' is-on' : ''}`}>
                                    <input
                                        type="radio" name="severity" value={s.key}
                                        checked={form.severity === s.key}
                                        onChange={() => set('severity', s.key)}
                                    />
                                    <strong>{s.label}</strong>
                                    <span>{s.hint}</span>
                                </label>
                            ))}
                            {errors.severity && <span className="field-error">{errors.severity}</span>}
                        </fieldset>
                    )}

                    <div className="fb-shot">
                        <span className="fb-shot-label">Screenshot <em>(optional)</em></span>
                        {shot ? (
                            <div className="fb-shot-preview">
                                <img src={shot.url} alt="Attached screenshot" />
                                <button type="button" className="btn btn-sm btn-ghost" onClick={() => setShot(null)}>
                                    Remove
                                </button>
                            </div>
                        ) : (
                            <label className="fb-shot-drop">
                                <input
                                    type="file" accept="image/png,image/jpeg,image/webp"
                                    onChange={e => { attach(e.target.files?.[0]); e.target.value = ''; }}
                                />
                                <span>
                                    <strong>Choose a picture</strong>, or press <kbd>PrtSc</kbd> then <kbd>Ctrl</kbd>+<kbd>V</kbd> here
                                    to paste a screenshot.
                                </span>
                            </label>
                        )}
                        {errors.screenshot && <span className="field-error">{errors.screenshot}</span>}
                        <span className="field-hint">
                            Please make sure the picture shows no one else's personal information.
                        </span>
                    </div>

                    <div className="fb-submit">
                        <button type="submit" className="btn btn-primary" disabled={busy}>
                            {busy ? 'Sending…' : 'Send report'}
                        </button>
                        <span className="field-hint">
                            Your name, role, and browser details are sent with the report so we can follow up.
                        </span>
                    </div>
                </form>
            )}

            <section className="fb-mine">
                <h3>Your reports</h3>
                {loadingReports ? (
                    <p className="reg-empty"><span className="loading-later">Loading…</span></p>
                ) : reports.length === 0 ? (
                    <p className="reg-empty">You haven't sent any reports yet.</p>
                ) : (
                    <ul className="fb-list">
                        {reports.map(r => <MyReport key={r.id} report={r} pages={pages} />)}
                    </ul>
                )}
            </section>
        </div>
    );
}

function MyReport({ report: r, pages }) {
    const [open, setOpen] = useState(false);
    const page = pages.find(p => p.to === r.pagePath)?.label ?? r.pagePath;
    const current = STEPS.indexOf(r.status);

    async function viewShot() {
        try {
            const blob = await fetchScreenshot(r.id);
            if (blob) await openBlob(blob);
            else notifyError('The screenshot could not be loaded.');
        } catch (err) {
            notifyError(err.message);
        }
    }

    return (
        <li className={`card fb-item fb-item-${r.status.toLowerCase()}`}>
            <button type="button" className="fb-item-head" onClick={() => setOpen(o => !o)} aria-expanded={open}>
                <span className="fb-ref">{r.reference}</span>
                <span className="fb-item-title">{r.title}</span>
                <span className="chip chip-muted">{kindLabel(r.kind, true)}</span>
                <span className={statusChip(r.status)}>{statusLabel(r.status, r.kind)}</span>
            </button>

            {r.status === 'Closed' ? null : (
                <ol className="fb-steps" aria-label="Progress">
                    {STEPS.map((step, i) => (
                        <li key={step} className={i < current ? 'done' : i === current ? 'now' : ''}>
                            {statusLabel(step, r.kind)}
                        </li>
                    ))}
                </ol>
            )}

            {r.responseToReporter && (
                <div className="fb-reply">
                    <strong>Reply from the SEN-GEN team</strong>
                    <p>{r.responseToReporter}</p>
                </div>
            )}

            {open && (
                <div className="fb-item-body">
                    <p className="fb-desc">{r.description}</p>
                    <dl className="fb-meta">
                        {page && <><dt>Page</dt><dd>{page}</dd></>}
                        {r.severity && <><dt>Impact</dt><dd>{r.severity}</dd></>}
                        <dt>Sent</dt><dd>{formatPHT(r.createdAtUtc)}</dd>
                        {r.closedAtUtc && <><dt>{r.status === 'Resolved' ? 'Resolved' : 'Closed'}</dt><dd>{formatPHT(r.closedAtUtc)}</dd></>}
                    </dl>
                    {r.hasScreenshot && (
                        <button type="button" className="btn btn-sm" onClick={viewShot}>View screenshot</button>
                    )}
                </div>
            )}
            <span className="reg-when">Sent {formatPHT(r.createdAtUtc)}{open ? '' : ' · click to see details'}</span>
        </li>
    );
}
