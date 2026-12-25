import { useCallback, useEffect, useState } from 'react';
import {
    discardBackup, downloadBackup, findBackedUpFile, getFileBackups, keepBackupFiles, prepareBackup, removeBackupFiles, saveBackupSettings
} from './api';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { fmtDate, fmtWhen } from '../ojt/format';
import '../registration/registration.css';
import '../ojt/ojt.css';

const size = bytes => bytes >= 1073741824 ? `${(bytes / 1073741824).toFixed(2)} GB`
    : bytes >= 1048576 ? `${(bytes / 1048576).toFixed(1)} MB` : `${Math.round(bytes / 1024)} KB`;
const plural = (n, word) => `${n.toLocaleString('en-US')} ${word}${n === 1 ? '' : 's'}`;

const HOW_OFTEN = [['Daily', 'Every day'], ['Weekly', 'Every week, on Monday'], ['Monthly', 'Every month, on the 1st'], ['Off', 'Only when I ask']];
const REMOVE_AFTER = [1, 3, 7, 14, 30];
const STATUS = {
    Ready: ['chip chip-yellow', 'Ready to download'], Downloaded: ['chip chip-blue', 'Downloaded'], Cleared: ['chip chip-green', 'Files removed']
};

/* The system's storage is small, so finished files leave it: they are gathered into a ZIP on a schedule,
   the Academic Head downloads it, and the files are then removed. Nothing is removed before a download. */
export default function FileBackupsPage() {
    const [data, setData] = useState(null);
    const [error, setError] = useState(null);
    const [busy, setBusy] = useState(null);
    const [reload, setReload] = useState(0);
    const refresh = useCallback(() => setReload(v => v + 1), []);

    useEffect(() => {
        let active = true;
        getFileBackups().then(d => { if (active) { setData(d); setError(null); } }).catch(err => { if (active) setError(err.message); });
        return () => { active = false; };
    }, [reload]);

    async function run(key, action) {
        setBusy(key);
        try {
            const result = await action();
            if (result?.message) notifySuccess(result.message);
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(null);
            refresh();
        }
    }

    async function remove(b) {
        const ok = await confirmAction({
            title: `Remove ${plural(b.files, 'file')} now?`,
            message: `They will be only in ${b.name}.zip. Open the ZIP first and check that you can read it, and keep a second copy somewhere else. This cannot be undone.`,
            confirmLabel: 'Remove from the system', danger: true
        });
        if (ok) run(b.id, () => removeBackupFiles(b.id));
    }

    async function discard(b) {
        const ok = await confirmAction({
            title: `Discard ${b.name}?`, message: 'The files stay in the system and join the next backup.', confirmLabel: 'Discard'
        });
        if (ok) run(b.id, () => discardBackup(b.id));
    }

    if (error) return <div className="reg-page"><div className="alert" role="alert">{error}</div></div>;
    if (!data) {
        return (
            <div className="reg-page">
                <header className="reg-head"><div><h2>File backups</h2></div></header>
                <p className="reg-empty"><span className="loading-later">Loading…</span></p>
            </div>
        );
    }

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>File backups</h2>
                    <p className="reg-sub">Finished OJT and clearance files are gathered into a ZIP for you to keep. After you download it, the system removes them to free its storage.</p>
                </div>
                <button type="button" className="btn btn-primary" disabled={busy !== null || data.waitingFiles === 0} onClick={() => run('prepare', prepareBackup)}>
                    {busy === 'prepare' ? 'Preparing…' : 'Back up now'}
                </button>
            </header>

            <div className="sx-stats">
                <div className="sx-stat"><strong>{size(data.stored.bytes)}</strong><span>in the system, {plural(data.stored.files, 'file')}</span></div>
                <div className="sx-stat"><strong>{data.waitingFiles.toLocaleString('en-US')}</strong><span>finished, not in a backup yet</span></div>
                <div className="sx-stat"><strong>{size(data.moved.bytes)}</strong><span>freed so far, {plural(data.moved.files, 'file')}</span></div>
            </div>

            <section className="card sx-card">
                <h3>Backups</h3>
                {data.backups.length === 0 ? (
                    <p className="sx-muted">None yet. Files join a backup once no one still has to act on them: photos of approved days, agency papers after the OJT starts, and proofs of settled deficiencies.</p>
                ) : (
                    <div className="reg-table-wrap">
                        <table className="reg-table sx-stack">
                            <thead><tr><th>Backup</th><th>Contents</th><th>Status</th><th /></tr></thead>
                            <tbody>
                                {data.backups.map(b => (
                                    <tr key={b.id}>
                                        <td data-label="Backup">
                                            <strong className="sx-wrap">{b.name}</strong>
                                            <span className="reg-when">{b.isAutomatic ? 'Automatic' : b.createdBy} · {fmtWhen(b.createdAtUtc)}</span>
                                        </td>
                                        <td data-label="Contents">
                                            {plural(b.files, 'file')}, {plural(b.students, 'student')}
                                            <span className="reg-when">{size(b.bytes)}{b.hasMedical && ' · has medical certificates'}</span>
                                        </td>
                                        <td data-label="Status">
                                            <span className={STATUS[b.status][0]}>{STATUS[b.status][1]}</span>
                                            {b.downloadedAtUtc && <span className="reg-when">by {b.downloadedBy} · {fmtWhen(b.downloadedAtUtc)}</span>}
                                            {b.status === 'Downloaded' && <span className="reg-when">{b.removeAfterUtc ? `Files removed on ${fmtWhen(b.removeAfterUtc)}` : 'Files stay until you remove them'}</span>}
                                            {b.clearedAtUtc && <span className="reg-when">removed {fmtWhen(b.clearedAtUtc)}</span>}
                                        </td>
                                        <td className="reg-actions">
                                            {b.status !== 'Cleared' && (
                                                <button type="button" className={`btn btn-sm${b.status === 'Ready' ? ' btn-primary' : ''}`} disabled={busy !== null} onClick={() => run(b.id, () => downloadBackup(b.id, b.name))}>
                                                    {busy === b.id ? 'Working…' : b.status === 'Ready' ? 'Download ZIP' : 'Download again'}
                                                </button>
                                            )}
                                            {b.status === 'Downloaded' && <>
                                                {b.removeAfterUtc && <button type="button" className="btn btn-ghost btn-sm" disabled={busy !== null} onClick={() => run(b.id, () => keepBackupFiles(b.id))}>Keep the files</button>}
                                                <button type="button" className="btn btn-ghost btn-sm" disabled={busy !== null} onClick={() => remove(b)}>Remove now…</button>
                                            </>}
                                            {b.status === 'Ready' && <button type="button" className="btn btn-ghost btn-sm" disabled={busy !== null} onClick={() => discard(b)}>Discard…</button>}
                                        </td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    </div>
                )}
            </section>

            <div className="sx-grid2 is-even">
                <Settings key={JSON.stringify(data.settings)} settings={data.settings} onSaved={refresh} />
                <Find />
            </div>
        </div>
    );
}

function Settings({ settings, onSaved }) {
    const [form, setForm] = useState(settings);
    const [busy, setBusy] = useState(false);
    const changed = ['frequency', 'removeAfterDays', 'medicalCertificates', 'clearanceProofs'].some(k => form[k] !== settings[k]);
    const days = REMOVE_AFTER.includes(form.removeAfterDays) || form.removeAfterDays === 0 ? REMOVE_AFTER : [...REMOVE_AFTER, form.removeAfterDays].sort((a, b) => a - b);

    async function save() {
        setBusy(true);
        try {
            const result = await saveBackupSettings(form);
            notifySuccess(result.message);
            onSaved();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <section className="card sx-card">
            <h3>Automatic backup</h3>
            <div className="field">
                <label htmlFor="fb-often">Prepare a backup</label>
                <select id="fb-often" value={form.frequency} onChange={e => setForm(f => ({ ...f, frequency: e.target.value }))}>
                    {HOW_OFTEN.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
                </select>
                <p className="field-hint">You get a notification and an email when it is ready.{settings.lastRunOn && ` Last run ${fmtDate(settings.lastRunOn)}.`}</p>
            </div>
            <div className="field">
                <label htmlFor="fb-remove">After I download it, remove the files</label>
                <select id="fb-remove" value={form.removeAfterDays} onChange={e => setForm(f => ({ ...f, removeAfterDays: Number(e.target.value) }))}>
                    {days.map(d => <option key={d} value={d}>{d === 1 ? 'after 1 day' : `after ${d} days`}</option>)}
                    <option value={0}>only when I say so</option>
                </select>
                <p className="field-hint">Use the days to open the ZIP and check it. Files are never removed before a download.</p>
            </div>
            <label className="sx-check">
                <input type="checkbox" checked={form.clearanceProofs} onChange={e => setForm(f => ({ ...f, clearanceProofs: e.target.checked }))} />
                Include proofs of settled clearance deficiencies
            </label>
            <label className="sx-check">
                <input type="checkbox" checked={form.medicalCertificates} onChange={e => setForm(f => ({ ...f, medicalCertificates: e.target.checked }))} />
                Include medical certificates. They are not encrypted inside the ZIP, so keep it somewhere locked.
            </label>
            <div className="sx-actions">
                <button type="button" className="btn btn-primary btn-sm" disabled={busy || !changed} onClick={save}>Save</button>
            </div>
        </section>
    );
}

function Find() {
    const [q, setQ] = useState('');
    const [found, setFound] = useState(null);

    async function search(e) {
        e.preventDefault();
        try {
            setFound(await findBackedUpFile(q));
        } catch (err) {
            notifyError(err.message);
        }
    }

    return (
        <section className="card sx-card">
            <h3>Which ZIP is a file in?</h3>
            <form onSubmit={search} className="field">
                <label htmlFor="fb-find">Student name or number</label>
                <div className="sx-inline">
                    <input id="fb-find" value={q} onChange={e => setQ(e.target.value)} />
                    <button type="submit" className="btn btn-sm" disabled={q.trim().length < 2}>Find</button>
                </div>
            </form>
            {found && (found.files.length === 0 ? <p className="sx-muted">No file of this student is in a backup.</p> : (
                <ul className="sx-punches sx-scroll">
                    {found.files.map(f => (
                        <li key={f.id}>
                            <span className="sx-wrap">{f.path.split('/').pop()}<span className="reg-when sx-wrap">{f.backup}.zip › {f.path.split('/').slice(0, -1).join(' › ')}</span></span>
                        </li>
                    ))}
                    {found.more && <li className="sx-muted">Only the first 200 are shown. Type the student number.</li>}
                </ul>
            ))}
        </section>
    );
}
