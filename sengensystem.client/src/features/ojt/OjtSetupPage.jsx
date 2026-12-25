import { useEffect, useMemo, useRef, useState } from 'react';
import { getOjtSetup, saveRequirement, flagSubject, getMoaTemplate, saveMoaTemplate, previewMoaTemplate, getPaperDetails, savePaperDetails } from './api';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { fmtWhen } from './format';
import CoordinatorsCard from './CoordinatorsCard';
import PdfPreviewModal from '../shell/PdfPreviewModal';
import '../registration/registration.css';
import './ojt.css';

/* The Academic Head's OJT setup: required hours and the daily limit for each program this term
   (OJT-01..04), which subjects count as OJT subjects (SH-03), and the school's MOA wording (OJT-11). */

export default function OjtSetupPage() {
    const [data, setData] = useState(null);
    const [reload, setReload] = useState(0);
    const [subjectQuery, setSubjectQuery] = useState('');
    const [onlyFlagged, setOnlyFlagged] = useState(false);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await getOjtSetup();
                if (active) setData(result);
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [reload]);

    const subjects = useMemo(() => {
        if (!data) return [];
        const q = subjectQuery.trim().toLowerCase();
        return data.subjects.filter(s => (!onlyFlagged || s.isInternship)
            && (!q || `${s.code} ${s.title} ${s.programCode}`.toLowerCase().includes(q)));
    }, [data, subjectQuery, onlyFlagged]);

    if (!data) {
        return (
            <div className="reg-page">
                <header className="reg-head"><div><h2>OJT hours &amp; subjects</h2></div></header>
                <p className="reg-empty"><span className="loading-later">Loading…</span></p>
            </div>
        );
    }
    if (!data.semester) {
        return <div className="reg-page"><div className="alert">Activate a term first. OJT hours are set per term.</div></div>;
    }

    async function toggle(subject) {
        try {
            const result = await flagSubject(subject.id, !subject.isInternship);
            notifySuccess(result.message);
            setReload(v => v + 1);
        } catch (err) {
            notifyError(err.message);
        }
    }

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>OJT hours &amp; subjects</h2>
                    <p className="reg-sub">{data.semester.name}. Students enrolled in an OJT subject see OJT Monitoring.</p>
                </div>
            </header>

            {(data.todo ?? []).length > 0 && (
                <div className="sx-note is-danger" role="status">
                    <strong>Still to set up:</strong>
                    <ul className="sx-todo">{data.todo.map(x => <li key={x}>{x}</li>)}</ul>
                </div>
            )}

            <div className="sx-grid2 is-even">
                {data.programs.map(p => (
                    <RequirementCard key={p.program} program={p} bsitMinimum={data.bsitMinimumHours} onSaved={() => setReload(v => v + 1)} />
                ))}
            </div>

            <CoordinatorsCard />

            <section className="card sx-card">
                <div className="sx-card-head">
                    <h3>OJT subjects</h3>
                    <div className="reg-controls" style={{ margin: 0 }}>
                        <div className="reg-search">
                            <input type="search" placeholder="Search code or title" value={subjectQuery}
                                onChange={e => setSubjectQuery(e.target.value)} aria-label="Search subjects" />
                        </div>
                        <label className="sx-check" style={{ margin: 0 }}>
                            <input type="checkbox" checked={onlyFlagged} onChange={e => setOnlyFlagged(e.target.checked)} /> OJT subjects only
                        </label>
                    </div>
                </div>
                <div className="reg-table-wrap sx-scroll">
                    <table className="reg-table">
                        <thead><tr><th>Code</th><th>Title</th><th>Program</th><th>Year</th><th>OJT subject</th></tr></thead>
                        <tbody>
                            {subjects.length === 0 && <tr><td colSpan={5} className="reg-empty">No subjects match.</td></tr>}
                            {subjects.map(s => (
                                <tr key={s.id}>
                                    <td><strong>{s.code}</strong>{s.offeredThisTerm && <span className="reg-when">offered this term</span>}</td>
                                    <td>{s.title}</td>
                                    <td>{s.programCode}</td>
                                    <td>{s.yearLevel}</td>
                                    <td>
                                        <label className="sx-check" style={{ margin: 0 }}>
                                            <input type="checkbox" checked={s.isInternship} onChange={() => toggle(s)} />
                                            {s.isInternship ? 'Yes' : 'No'}
                                        </label>
                                    </td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            </section>

            <PaperDetailsCard />
            <MoaTemplateCard />
        </div>
    );
}

/* The names and contacts that the MOA and the endorsement letter print. Each MOA keeps the ones it was made with. */
const PAPER_FIELDS = [
    ['schoolAdministrator', 'School Administrator'], ['academicHead', 'Academic Head'],
    ['programHeadItp', 'Program Head, ITP'], ['programHeadHrs', 'Program Head, HRS'], ['programHeadHra', 'Program Head, HRA'],
    ['contactNumber', 'Contact number on letters'], ['email', 'Email on letters'],
    ['schoolAddress', 'School address'], ['signingPlace', 'Where the MOA is signed']
];

function PaperDetailsCard() {
    const [saved, setSaved] = useState(null);
    const [form, setForm] = useState(null);
    const [busy, setBusy] = useState(false);
    const [reload, setReload] = useState(0);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await getPaperDetails();
                if (active) { setSaved(result); setForm(result); }
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [reload]);

    if (!form) return null;

    async function save() {
        setBusy(true);
        try {
            const result = await savePaperDetails(form);
            notifySuccess(result.message);
            setReload(v => v + 1);
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <section className="card sx-card">
            <div className="sx-card-head">
                <h3>Names on the papers</h3>
                {saved.updatedAtUtc && <span className="sx-muted">Last changed {fmtWhen(saved.updatedAtUtc)}</span>}
            </div>
            <p className="reg-sub" style={{ marginBottom: '0.8rem' }}>Printed on the MOA and the endorsement letter. A blank one prints as a line to fill in by hand.</p>
            <div className="sx-form-grid">
                {PAPER_FIELDS.map(([key, label]) => (
                    <div key={key} className="field">
                        <label htmlFor={`paper-${key}`}>{label}</label>
                        <input id={`paper-${key}`} type={key === 'email' ? 'email' : 'text'} value={form[key]}
                            onChange={e => setForm(f => ({ ...f, [key]: e.target.value }))} />
                    </div>
                ))}
            </div>
            <label className="sx-check">
                <input type="checkbox" checked={form.usesLetterheadPaper} onChange={e => setForm(f => ({ ...f, usesLetterheadPaper: e.target.checked }))} />
                We print letters on STI letterhead paper (leaves the top of the letter empty)
            </label>
            <div className="sx-actions">
                <button type="button" className="btn btn-primary" disabled={busy || form === saved} onClick={save}>Save names</button>
            </div>
        </section>
    );
}

/* OJT-11: the MOA "from the school's template". The wording is plain text with {Placeholders};
   {Signatures} and {Acknowledgment} print the paper's signature and notary blocks. An MOA already generated
   keeps the wording it was generated with. */
function MoaTemplateCard() {
    const [template, setTemplate] = useState(null);
    const [text, setText] = useState('');
    const [busy, setBusy] = useState(false);
    const [reload, setReload] = useState(0);
    // The sample MOA built from the wording on screen (saved or not), shown before any download.
    const [preview, setPreview] = useState(null);
    const area = useRef(null);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await getMoaTemplate();
                if (active) { setTemplate(result); setText(result.text); }
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [reload]);

    if (!template) return null;
    const dirty = text !== template.text;

    function insert(key) {
        const el = area.current;
        const token = `{${key}}`;
        const start = el ? el.selectionStart : text.length;
        const end = el ? el.selectionEnd : text.length;
        setText(text.slice(0, start) + token + text.slice(end));
        requestAnimationFrame(() => {
            if (!el) return;
            el.focus();
            el.setSelectionRange(start + token.length, start + token.length);
        });
    }

    async function run(action) {
        setBusy(true);
        try {
            await action();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    const save = () => run(async () => {
        const result = await saveMoaTemplate(text);
        notifySuccess(result.message);
        setReload(v => v + 1);
    });

    const restore = () => run(async () => {
        const ok = await confirmAction({
            title: 'Restore STI’s MOA wording?',
            message: 'Your changes to the wording are removed. MOAs already generated keep the wording they were made with.',
            confirmLabel: 'Restore', danger: true
        });
        if (!ok) return;
        const result = await saveMoaTemplate('');
        notifySuccess(result.message);
        setReload(v => v + 1);
    });

    return (
        <section className="card sx-card">
            <div className="sx-card-head">
                <h3>MOA wording</h3>
                <span className="sx-muted">
                    {template.isDefault ? 'STI’s MOA' : `School's wording, saved ${fmtWhen(template.updatedAtUtc)}`}
                </span>
            </div>
            <p className="reg-sub">
                This is STI’s MOA. Each line is a paragraph. Start a line with <code># </code> for a centered heading, <code>1. </code> for
                a numbered item and <code>1.1 </code> for an item under it, and put <code>**</code> on both sides of words to make them bold.
                Click a field to insert it; it is filled in when the MOA is generated. Keep <code>{'{Signatures}'}</code> and <code>{'{Acknowledgment}'}</code> alone
                on their own lines.
            </p>
            <div className="sx-chips" role="group" aria-label="Insert a field">
                {template.placeholders.map(p => (
                    <button key={p.key} type="button" className="btn btn-ghost btn-sm" title={p.meaning} onClick={() => insert(p.key)}>
                        {`{${p.key}}`}
                    </button>
                ))}
            </div>
            <div className="field">
                <label htmlFor="moa-text">Wording</label>
                <textarea id="moa-text" ref={area} className="sx-template" rows={18} value={text}
                    onChange={e => setText(e.target.value)} spellCheck />
            </div>
            <div className="sx-actions">
                <button type="button" className="btn btn-primary" disabled={busy || !dirty} onClick={save}>Save wording</button>
                <button type="button" className="btn" disabled={busy} onClick={() => run(async () => setPreview(await previewMoaTemplate(text)))}>Preview PDF</button>
                {dirty && <button type="button" className="btn btn-ghost" disabled={busy} onClick={() => setText(template.text)}>Discard changes</button>}
                {!template.isDefault && <button type="button" className="btn btn-ghost" disabled={busy} onClick={restore}>Restore STI’s wording</button>}
            </div>
            {preview && (
                <PdfPreviewModal
                    title={dirty ? 'MOA preview (unsaved wording)' : 'MOA preview'}
                    blob={preview}
                    fileName="moa-preview.pdf"
                    onClose={() => setPreview(null)} />
            )}
        </section>
    );
}

function RequirementCard({ program, bsitMinimum, onSaved }) {
    const [hours, setHours] = useState(program.requiredHours ?? '');
    const [cap, setCap] = useState(program.maxHoursPerDay ?? 8);
    const [applyToExisting, setApplyToExisting] = useState(false);
    const [busy, setBusy] = useState(false);
    const isBsit = program.program === 'BSIT';

    async function save() {
        setBusy(true);
        try {
            const result = await saveRequirement(program.program, {
                requiredHours: Number(hours), maxHoursPerDay: Number(cap), applyToExisting
            });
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
            <div className="sx-card-head">
                <h3>{program.label}</h3>
                <span className="sx-actions" style={{ margin: 0, gap: '0.35rem' }}>
                    {program.requiredHours == null && <span className="chip chip-yellow">Not set this term</span>}
                    <span className="chip chip-muted">{program.studentsOnOjt} on OJT</span>
                </span>
            </div>
            <div className="field-row">
                <div className="field">
                    <label htmlFor={`h-${program.program}`}>Required hours</label>
                    <input id={`h-${program.program}`} type="number" min={isBsit ? bsitMinimum : 1} value={hours} onChange={e => setHours(e.target.value)} />
                    {isBsit && <p className="field-hint">At least {bsitMinimum} hours for BSIT.</p>}
                </div>
                <div className="field">
                    <label htmlFor={`c-${program.program}`}>Most hours a day</label>
                    <input id={`c-${program.program}`} type="number" min={1} max={24} value={cap} onChange={e => setCap(e.target.value)} />
                </div>
            </div>
            {program.studentsOnOjt > 0 && (
                <label className="sx-check">
                    <input type="checkbox" checked={applyToExisting} onChange={e => setApplyToExisting(e.target.checked)} />
                    Also change it for the {program.studentsOnOjt} student(s) already on OJT
                </label>
            )}
            <div className="sx-actions">
                <button type="button" className="btn btn-primary btn-sm" disabled={busy || !hours} onClick={save}>Save</button>
                {program.updatedAtUtc && <span className="sx-muted">Last changed {fmtWhen(program.updatedAtUtc)}</span>}
            </div>
        </section>
    );
}
