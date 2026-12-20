import { useRef, useState } from 'react';
import { importStudentNumbers, downloadStudentNumberTemplate } from './api';
import { notifySuccess, notifyError } from '../shell/notify';
import '../academic-records/academic-records.css'; // the shared import card

/* FR-SIS-21: the records system's list, loaded instead of typed. Choosing a file only checks it;
   nothing is recorded until the officer has seen every number beside its student. */

const RESULT = {
    Ready: { label: 'Ready', chip: 'chip chip-blue' },
    OnFile: { label: 'Already recorded', chip: 'chip chip-muted' },
    Skipped: { label: 'Not recorded', chip: 'chip chip-yellow' }
};
const ORDER = ['Skipped', 'Ready', 'OnFile'];

export default function ImportNumbersPanel({ onImported }) {
    const [open, setOpen] = useState(false);
    const [busy, setBusy] = useState(false);
    const [file, setFile] = useState(null);
    const [report, setReport] = useState(null);
    const fileRef = useRef(null);

    async function send(chosen, preview) {
        if (!chosen) return;
        setBusy(true);
        if (preview) { setFile(chosen); setReport(null); }
        try {
            const data = await importStudentNumbers(chosen, preview);
            setReport(data);
            if (!preview) {
                notifySuccess(data.message);
                onImported();
            }
        } catch (err) {
            setReport({ error: err.message });
            notifyError(err.message);
        } finally {
            setBusy(false);
            if (fileRef.current) fileRef.current.value = '';
        }
    }

    const rows = report?.rows
        ? [...report.rows].sort((a, b) => ORDER.indexOf(a.result) - ORDER.indexOf(b.result) || a.number - b.number)
        : [];

    return (
        <section className="card arec-import">
            <header>
                <div>
                    <h3>Import from the records system&rsquo;s list</h3>
                    <p>
                        An Excel or CSV file with the student number beside the SEN-GEN registration number or the
                        student&rsquo;s name. You see every match before anything is recorded, and a number already on
                        file is never changed.
                    </p>
                </div>
                <button type="button" className="btn btn-sm btn-ghost" aria-expanded={open} onClick={() => setOpen(o => !o)}>
                    {open ? 'Hide' : 'Import'}
                </button>
            </header>

            {open && (
                <div className="arec-import-body">
                    <button type="button" className="btn btn-sm btn-ghost" disabled={busy}
                        onClick={() => downloadStudentNumberTemplate().catch(err => notifyError(err.message))}>
                        Download template (.xlsx)
                    </button>
                    <input ref={fileRef} type="file" accept=".xlsx,.csv" aria-label="Student number list" disabled={busy}
                        onChange={e => send(e.target.files?.[0], true)} />
                    {busy && <span className="reg-when">Reading the file…</span>}

                    {report?.error && <div className="alert" role="alert">{report.error}</div>}
                    {report && !report.error && (
                        <div className="arec-report">
                            <p>
                                <strong>{file?.name}</strong>: {report.message}
                                {report.onFile > 0 && ` ${report.onFile} already recorded.`}
                            </p>
                            {report.preview && report.ready > 0 && (
                                <p>Check that the numbers are complete. Excel can drop the zeros a number starts with.</p>
                            )}
                            <div className="reg-table-wrap reg-import-rows">
                                <table className="reg-table">
                                    <thead>
                                        <tr><th>Row</th><th>Student number</th><th>In the file</th><th>Student</th><th>Result</th></tr>
                                    </thead>
                                    <tbody>
                                        {rows.map(r => (
                                            <tr key={r.number}>
                                                <td>{r.number}</td>
                                                <td className="reg-mono">{r.studentNumber || '—'}</td>
                                                <td>{r.name || r.registrationNumber || '—'}</td>
                                                <td>
                                                    {r.student ?? '—'}
                                                    {r.student && <span className="reg-when">{r.registrationNumber}</span>}
                                                </td>
                                                <td>
                                                    <span className={RESULT[r.result].chip}>
                                                        {!report.preview && r.result === 'Ready' ? 'Recorded' : RESULT[r.result].label}
                                                    </span>
                                                    {r.reason && <span className="reg-when reg-wrap">{r.reason}</span>}
                                                </td>
                                            </tr>
                                        ))}
                                    </tbody>
                                </table>
                            </div>
                            {report.preview && (
                                <button type="button" className="btn btn-primary" disabled={busy || report.ready === 0}
                                    onClick={() => send(file, false)}>
                                    {report.ready === 0 ? 'Nothing to record' : `Record ${report.ready} student number${report.ready === 1 ? '' : 's'}`}
                                </button>
                            )}
                        </div>
                    )}
                </div>
            )}
        </section>
    );
}
