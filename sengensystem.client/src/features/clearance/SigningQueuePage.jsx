import { useCallback, useEffect, useState } from 'react';
import {
    myOffices, getQueue, openNext, getSigning, openSigning, releaseSigning, signRequest, holdRequest, bulkSign, fullyClear,
    searchStudents, listDeficiencies, postDeficiency, downloadImportTemplate, importDeficiencies, acceptProof, returnProof, settleDeficiency, recordPromissoryNote,
    listTemplates, saveTemplate, deleteTemplate, proofFile
} from './api';
import { QuickNotes, SaveAsQuickNote } from './QuickNotes';
import { useOfficeNotes } from './useOfficeNotes';
import { readyMade, addNote, fillNote } from './noteTexts';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { pollWhileShown } from '../shell/pollWhileShown';
import { useRowGlide } from '../shell/useRowGlide';
import { StatusChip, Modal, Drawer } from '../ojt/shared';
import { fmtDate, fmtWhen, fmtHours, openFile } from '../ojt/format';
import '../registration/registration.css';
import '../ojt/ojt.css';

/* A signatory office's digital queue (CLR-20..30): students in the order they asked, "check next",
   sign or hold with a note, and the office's deficiencies (post, check proof, settle, promissory
   note). The School Admin's office gives final approval, which makes the student Fully Cleared. */

const money = (n) => n == null ? '—' : `₱${Number(n).toLocaleString('en-PH', { minimumFractionDigits: 2 })}`;

export default function SigningQueuePage() {
    const [offices, setOffices] = useState(null);
    const [officeId, setOfficeId] = useState(null);
    const [tab, setTab] = useState('queue');
    const [reload, setReload] = useState(0);
    const refresh = useCallback(() => setReload(v => v + 1), []);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await myOffices();
                if (!active) return;
                setOffices(result);
                setOfficeId(id => id && result.offices.some(o => o.id === id) ? id : result.offices[0]?.id ?? null);
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [reload]);

    if (!offices) {
        return (
            <div className="reg-page">
                <header className="reg-head"><div><h2>Signing queue</h2></div></header>
                <p className="reg-empty"><span className="loading-later">Loading…</span></p>
            </div>
        );
    }
    if (offices.offices.length === 0) {
        return (
            <div className="reg-page">
                <header className="reg-head"><div><h2>Signing queue</h2></div></header>
                <div className="card sx-card sx-empty">You are not assigned as a signatory for any office today. The School Admin assigns signatories under Clearance setup.</div>
            </div>
        );
    }

    const office = offices.offices.find(o => o.id === officeId) ?? offices.offices[0];

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>Signing queue</h2>
                    <p className="reg-sub">
                        {offices.semester ?? '—'}
                        {offices.period ? ` · clearance ${fmtDate(offices.period.openDate)} – ${fmtDate(offices.period.closeDate)}` : ' · clearance period not set'}
                    </p>
                </div>
                {offices.offices.length > 1 && (
                    <label className="reg-filter">
                        <span>Office</span>
                        <select value={office.id} onChange={e => setOfficeId(e.target.value)}>
                            {offices.offices.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}
                        </select>
                    </label>
                )}
            </header>

            <div className="sx-tabs" role="tablist">
                <button type="button" role="tab" className="sx-tab" aria-selected={tab === 'queue'} onClick={() => setTab('queue')}>
                    Queue{office.waiting > 0 && <span className="sx-count">{office.waiting}</span>}
                </button>
                <button type="button" role="tab" className="sx-tab" aria-selected={tab === 'deficiencies'} onClick={() => setTab('deficiencies')}>
                    Deficiencies{office.proofsToCheck > 0 && <span className="sx-count">{office.proofsToCheck}</span>}
                </button>
                <button type="button" role="tab" className="sx-tab" aria-selected={tab === 'notes'} onClick={() => setTab('notes')}>Quick notes</button>
            </div>

            {tab === 'queue' && <Queue key={office.id} office={office} onChanged={refresh} />}
            {tab === 'deficiencies' && <Deficiencies key={office.id} office={office} onChanged={refresh} />}
            {tab === 'notes' && <Templates key={office.id} office={office} />}
        </div>
    );
}

// ------------------------------------------------------------------ queue

function Queue({ office, onChanged }) {
    const rowGlide = useRowGlide(); // the queue moves as offices work: rows glide up, newcomers fade in
    const [data, setData] = useState(null);
    const [openId, setOpenId] = useState(null);
    const [selected, setSelected] = useState([]);
    const [busy, setBusy] = useState(false);
    const [reload, setReload] = useState(0);
    const isFinal = office.kind === 'SchoolAdmin';

    useEffect(() => {
        let active = true;
        const load = async () => {
            try {
                const result = await getQueue(office.id);
                if (active) setData(result);
            } catch (err) {
                if (active) notifyError(err.message);
            }
        };
        load();
        // The queue moves while the office works; refresh it quietly every 20 seconds.
        const stopPolling = pollWhileShown(load, 20_000);
        return () => { active = false; stopPolling(); };
    }, [office.id, reload]);

    const changed = useCallback(() => { setReload(v => v + 1); setSelected([]); onChanged(); }, [onChanged]);

    async function next() {
        setBusy(true);
        try {
            const result = await openNext(office.id);
            if (result.requestId) setOpenId(result.requestId); else notifySuccess(result.message);
            changed();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    async function signSelected() {
        const ok = await confirmAction({
            title: `Sign ${selected.length} clearance(s)?`,
            message: 'Only students with no open deficiency at this office are signed; the rest are skipped.',
            confirmLabel: 'Sign'
        });
        if (!ok) return;
        setBusy(true);
        try {
            const result = await bulkSign(selected);
            notifySuccess(result.message);
            changed();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    const waiting = data?.waiting ?? [];
    const toggle = (id) => setSelected(s => s.includes(id) ? s.filter(x => x !== id) : [...s, id]);

    return (
        <>
            <div className="sx-actions" style={{ marginTop: 0, marginBottom: '0.8rem' }}>
                <button type="button" className="btn btn-primary" disabled={busy || waiting.length === 0} onClick={next}>Check next student</button>
                {!isFinal && selected.length > 0 && (
                    <button type="button" className="btn" disabled={busy} onClick={signSelected}>Sign {selected.length} selected</button>
                )}
                <span className="sx-muted">{waiting.length} in the queue</span>
            </div>

            <div className="card reg-table-wrap">
                <table className="reg-table sx-stack">
                    <thead>
                        <tr>
                            {!isFinal && <th className="sx-table-check" />}
                            <th>No.</th><th>Student</th><th>Asked</th><th>Deficiencies</th><th>Status</th><th />
                        </tr>
                    </thead>
                    <tbody ref={rowGlide}>
                        {!data && <tr><td colSpan={7} className="reg-empty"><span className="loading-later">Loading…</span></td></tr>}
                        {data && waiting.length === 0 && <tr><td colSpan={7} className="reg-empty">No one is waiting.</td></tr>}
                        {waiting.map(r => (
                            <tr key={r.id}>
                                {!isFinal && (
                                    <td>{r.status === 'Waiting' && r.officeDeficiencies === 0 && (
                                        <input type="checkbox" aria-label={`Select no. ${r.queueNo}`} checked={selected.includes(r.id)} onChange={() => toggle(r.id)} />
                                    )}</td>
                                )}
                                <td data-label="No."><span className="sx-queue-no">{r.queueNo}</span></td>
                                <td data-label="Student"><strong>{r.name}</strong><span className="reg-when">{r.studentNumber} · {r.program}{r.type && ` · ${r.type}`}</span></td>
                                <td data-label="Asked">{fmtWhen(r.requestedAtUtc)}</td>
                                <td data-label="Deficiencies">
                                    {r.officeDeficiencies > 0 && <span className="chip chip-danger">{r.officeDeficiencies} here</span>}
                                    {r.allDeficiencies > r.officeDeficiencies && <span className="reg-when">{r.allDeficiencies - r.officeDeficiencies} at other offices</span>}
                                    {r.allDeficiencies === 0 && '—'}
                                </td>
                                <td data-label="Status">
                                    <StatusChip status={r.status} />
                                    {r.status === 'BeingChecked' && <span className="reg-when">{r.openedByMe ? 'by you' : `by ${r.openedBy}`}</span>}
                                </td>
                                <td className="reg-actions">
                                    <button type="button" className="btn btn-sm" disabled={r.status === 'BeingChecked' && !r.openedByMe}
                                        onClick={async () => {
                                            if (r.status === 'Waiting') {
                                                try { await openSigning(r.id); } catch (err) { notifyError(err.message); return; }
                                            }
                                            setOpenId(r.id);
                                        }}>
                                        {r.status === 'BeingChecked' && r.openedByMe ? 'Continue' : 'Check'}
                                    </button>
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>

            {(data?.recent ?? []).length > 0 && (
                <section className="card sx-card" style={{ marginTop: '1rem' }}>
                    <h3>Recently done</h3>
                    <div className="reg-table-wrap">
                        <table className="reg-table sx-stack">
                            <thead><tr><th>No.</th><th>Student</th><th>Result</th><th>When</th><th>Hold email</th></tr></thead>
                            <tbody>
                                {data.recent.map(r => (
                                    <tr key={r.id}>
                                        <td data-label="No.">{r.queueNo}</td>
                                        <td data-label="Student">{r.name}<span className="reg-when">{r.studentNumber}</span></td>
                                        <td data-label="Result"><StatusChip status={r.status} />{r.holdMessage && <span className="reg-when sx-wrap">{r.holdMessage}</span>}</td>
                                        <td data-label="When">{fmtWhen(r.closedAtUtc)}</td>
                                        <td data-label="Hold email">
                                            {r.holdEmailStatus ? <span title={r.holdEmailError || ''}>{r.holdEmailStatus}</span> : '—'}
                                        </td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    </div>
                </section>
            )}

            {openId && <SigningDrawer requestId={openId} office={office} onClose={() => { setOpenId(null); changed(); }} onDone={() => { setOpenId(null); changed(); }} />}
        </>
    );
}

function SigningDrawer({ requestId, office, onClose, onDone }) {
    const [data, setData] = useState(null);
    const [holding, setHolding] = useState(false);
    const [posting, setPosting] = useState(false);
    const [busy, setBusy] = useState(false);
    const [reload, setReload] = useState(0);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await getSigning(requestId);
                if (active) setData(result);
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [requestId, reload]);

    async function act(fn, close = true) {
        setBusy(true);
        try {
            const result = await fn();
            if (result?.message) notifySuccess(result.message);
            if (close) onDone(); else setReload(v => v + 1);
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    async function release() {
        try { await releaseSigning(requestId); } catch { /* already closed */ }
        onClose();
    }

    if (!data) return <Drawer title="Checking" onClose={onClose}><p className="reg-empty"><span className="loading-later">Loading…</span></p></Drawer>;
    const s = data.student;
    const openHere = data.deficiencies.filter(d => (d.status === 'Open' || d.status === 'ProofSubmitted') && d.officeId === data.office.id);

    async function finalApprove() {
        const ok = await confirmAction({
            title: `Give final approval to ${s.name}?`,
            message: 'They become Fully Cleared and their clearance certificate is issued. This cannot be undone here.',
            confirmLabel: 'Approve — Fully Cleared'
        });
        if (ok) act(() => fullyClear(requestId));
    }

    return (
        <Drawer title={`No. ${data.queueNo} · ${s.name}`} subtitle={`${s.studentNumber} · ${s.program} · Year ${s.yearLevel} · ${data.office.name}${data.type ? ` · ${data.type}` : ''}`} onClose={release}>
            <h3>Clearance so far</h3>
            <ol className="sx-steps">
                {data.progress.map(p => (
                    <li key={p.office} className={p.status === 'Signed' || p.status === 'Waived' ? 'is-done' : p.status === 'OnHold' ? 'is-hold' : p.office === data.office.name ? 'is-current' : ''}>
                        <strong>{p.signOrder}. {p.office}</strong>
                        {p.status === 'Signed' && <>{p.signedBy}<br />{fmtWhen(p.signedAtUtc)}</>}
                        {p.status === 'Waived' && <>Waived: {p.waiveReason}</>}
                        {p.status !== 'Signed' && p.status !== 'Waived' && <StatusChip status={p.status} />}
                    </li>
                ))}
            </ol>

            {data.ojt && (
                <div className={`sx-note${data.ojt.status === 'Completed' ? ' is-ok' : ''}`}>
                    OJT: {data.ojt.status === 'Completed' ? 'Completed' : 'not finished yet'}
                    {data.ojt.hours && ` · ${fmtHours(data.ojt.hours.approvedHours)} of ${fmtHours(data.ojt.hours.requiredHours)} approved`}
                    {data.ojt.status !== 'Completed' && '. This does not hold the clearance.'}
                </div>
            )}

            <div className="sx-card-head" style={{ marginTop: '1rem' }}>
                <h3>Deficiencies</h3>
                <button type="button" className="btn btn-sm btn-ghost" onClick={() => setPosting(true)}>Post one</button>
            </div>
            {data.deficiencies.length === 0 ? <p className="sx-muted">None.</p> : (
                <ul className="sx-punches">
                    {data.deficiencies.map(d => (
                        <li key={d.id}>
                            <span>
                                <strong>{d.office}</strong> · {d.category} {d.amount != null && `· ${money(d.amount)}`}
                                <span className="reg-when">{d.details}</span>
                            </span>
                            <StatusChip status={d.status} />
                        </li>
                    ))}
                </ul>
            )}

            {data.isFinal ? (
                data.fullyClearBlockers.length > 0 && <div className="sx-note is-danger">{data.fullyClearBlockers.join('\n')}</div>
            ) : (
                openHere.length > 0 && <div className="sx-note is-danger">{openHere.length} deficiency(ies) at this office must be settled (or covered by a promissory note) before you can sign.</div>
            )}

            {data.history.length > 1 && (
                <>
                    <h3 style={{ marginTop: '1rem' }}>Earlier at this office</h3>
                    <ul className="sx-punches">
                        {data.history.filter(h => h.queueNo !== data.queueNo).map(h => (
                            <li key={h.queueNo}><span>No. {h.queueNo} · {fmtWhen(h.requestedAtUtc)}{h.holdMessage && ` — ${h.holdMessage}`}</span><StatusChip status={h.status} /></li>
                        ))}
                    </ul>
                </>
            )}

            <div className="sx-actions" style={{ borderTop: '1px solid var(--line)', paddingTop: '0.9rem' }}>
                {data.isFinal
                    ? <button type="button" className="btn btn-primary" disabled={busy || !data.canFullyClear} onClick={finalApprove}>Final approval — Fully Cleared</button>
                    : <button type="button" className="btn btn-primary" disabled={busy || !data.canSign} onClick={() => act(() => signRequest(requestId))}>Sign</button>}
                <button type="button" className="btn btn-danger" disabled={busy} onClick={() => setHolding(true)}>Hold…</button>
                <button type="button" className="btn btn-ghost" disabled={busy} onClick={release}>Put back in queue</button>
            </div>

            {holding && <HoldModal office={office} studentName={s.name} onClose={() => setHolding(false)}
                onHold={(message, due) => act(() => holdRequest(requestId, message, due))} busy={busy} />}
            {posting && <PostDeficiencyModal office={office} student={{ id: s.id, name: s.name }} onClose={() => setPosting(false)}
                onPosted={() => { setPosting(false); setReload(v => v + 1); }} />}
        </Drawer>
    );
}

function HoldModal({ office, studentName, onClose, onHold, busy }) {
    const [message, setMessage] = useState('');
    const [due, setDue] = useState('');
    const notes = useOfficeNotes(office);

    return (
        <Modal title={`Hold ${studentName}`} onClose={onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="button" className="btn btn-danger" disabled={busy || message.trim().length < 5} onClick={() => onHold(message, due)}>Hold and email the student</button>
        </>}>
            <p className="modal-hint">The note goes to the student’s account and email. If they have no open deficiency here, one is created from it.</p>
            <div className="field">
                <label htmlFor="hold-msg">Message to the student</label>
                <QuickNotes notes={notes.notesFor('Hold')} values={{ office: office.name }} onPick={n => setMessage(m => addNote(m, n.message))} />
                <textarea id="hold-msg" value={message} onChange={e => setMessage(e.target.value)}
                    placeholder="Click a quick note above, or write what is missing and how to settle it." />
                <SaveAsQuickNote office={office} use="Hold" text={message} onSaved={notes.refresh} />
            </div>
            <div className="field">
                <label htmlFor="hold-due">Settle by (optional)</label>
                <input id="hold-due" type="date" value={due} onChange={e => setDue(e.target.value)} />
            </div>
        </Modal>
    );
}

function PostDeficiencyModal({ office, student: fixedStudent, onClose, onPosted }) {
    const [student, setStudent] = useState(fixedStudent ?? null);
    const [query, setQuery] = useState('');
    const [results, setResults] = useState([]);
    const [form, setForm] = useState({ category: '', details: '', amount: '', dueDate: '', howToSettle: '' });
    const [busy, setBusy] = useState(false);
    const set = (k) => (e) => setForm(f => ({ ...f, [k]: e.target.value }));
    const notes = useOfficeNotes(office);
    // A deficiency note fills the category, the details and how to settle together.
    const pick = (n) => setForm(f => ({ ...f, category: n.title, details: n.message, howToSettle: n.howToSettle ?? f.howToSettle }));

    useEffect(() => {
        if (fixedStudent || query.trim().length < 2) return undefined;
        let active = true;
        const timer = setTimeout(() => {
            searchStudents(query).then(r => { if (active) setResults(r.students); }).catch(() => {});
        }, 250);
        return () => { active = false; clearTimeout(timer); };
    }, [query, fixedStudent]);

    async function post() {
        setBusy(true);
        try {
            const result = await postDeficiency({
                officeId: office.id, studentRegistrationId: student.id, category: form.category, details: form.details,
                amount: form.amount === '' ? null : Number(form.amount), dueDate: form.dueDate || null, howToSettle: form.howToSettle
            });
            notifySuccess(result.message);
            onPosted();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <Modal title={`Post a deficiency — ${office.name}`} onClose={onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="button" className="btn btn-primary" disabled={busy || !student || !form.category.trim() || !form.details.trim()} onClick={post}>Post</button>
        </>}>
            {student ? (
                <p><strong>{student.name}</strong>{!fixedStudent && <> · <button type="button" className="link-btn" onClick={() => setStudent(null)}>change</button></>}</p>
            ) : (
                <div className="field">
                    <label htmlFor="pd-search">Student</label>
                    <input id="pd-search" value={query} onChange={e => setQuery(e.target.value)} placeholder="Name or student number" autoComplete="off" />
                    {query.trim().length >= 2 && (
                        <ul className="sx-punches" style={{ marginTop: '0.4rem' }}>
                            {results.length === 0 && <li className="sx-muted">No match.</li>}
                            {results.map(r => (
                                <li key={r.id}>
                                    <span>{r.name} <span className="sx-muted">{r.studentNumber} · {r.program}</span></span>
                                    <button type="button" className="link-btn" onClick={() => setStudent(r)}>Choose</button>
                                </li>
                            ))}
                        </ul>
                    )}
                </div>
            )}
            <QuickNotes notes={notes.notesFor('Deficiency')} values={{ office: office.name }} onPick={pick} label="Quick deficiencies" />
            <div className="field">
                <label htmlFor="pd-cat">Category</label>
                <input id="pd-cat" value={form.category} onChange={set('category')} placeholder="e.g. Unpaid balance, Missing Form 138" />
            </div>
            <div className="field">
                <label htmlFor="pd-det">Details</label>
                <textarea id="pd-det" value={form.details} onChange={set('details')} />
                <SaveAsQuickNote office={office} use="Deficiency" text={form.details} suggestedTitle={form.category.trim()} onSaved={notes.refresh} />
            </div>
            <div className="field-row">
                <div className="field">
                    <label htmlFor="pd-amt">Amount (₱, optional)</label>
                    <input id="pd-amt" type="number" min="0" step="0.01" value={form.amount} onChange={set('amount')} />
                </div>
                <div className="field">
                    <label htmlFor="pd-due">Due date (optional)</label>
                    <input id="pd-due" type="date" value={form.dueDate} onChange={set('dueDate')} />
                </div>
            </div>
            <div className="field">
                <label htmlFor="pd-how">How to settle (optional)</label>
                <input id="pd-how" value={form.howToSettle} onChange={set('howToSettle')} />
            </div>
        </Modal>
    );
}

// ------------------------------------------------------------------ deficiencies

function Deficiencies({ office, onChanged }) {
    const [status, setStatus] = useState('Open');
    const [rows, setRows] = useState(null);
    const [posting, setPosting] = useState(false);
    const [importing, setImporting] = useState(false);
    const [action, setAction] = useState(null);
    const [reload, setReload] = useState(0);
    const isCashier = office.kind === 'Cashier';

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await listDeficiencies(office.id, status);
                if (active) setRows(result.deficiencies);
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [office.id, status, reload]);

    const changed = () => { setReload(v => v + 1); onChanged(); };

    async function quick(fn) {
        try {
            const result = await fn();
            notifySuccess(result.message);
            changed();
        } catch (err) {
            notifyError(err.message);
        }
    }

    return (
        <>
            <div className="sx-actions" style={{ marginTop: 0, marginBottom: '0.8rem' }}>
                <div className="sx-tabs" role="tablist" style={{ margin: 0 }}>
                    {[['Open', 'Open'], ['ProofSubmitted', 'Proof to check'], ['Resolved', 'Resolved']].map(([v, l]) => (
                        <button key={v} type="button" role="tab" className="sx-tab" aria-selected={status === v} onClick={() => setStatus(v)}>{l}</button>
                    ))}
                </div>
                <button type="button" className="btn btn-primary btn-sm" onClick={() => setPosting(true)}>Post a deficiency</button>
                <button type="button" className="btn btn-ghost btn-sm" onClick={() => setImporting(true)}>Import from Excel</button>
            </div>

            <div className="card reg-table-wrap">
                <table className="reg-table sx-stack">
                    <thead><tr><th>Student</th><th>Deficiency</th><th>Amount</th><th>Due</th><th>Status</th><th /></tr></thead>
                    <tbody>
                        {!rows && <tr><td colSpan={6} className="reg-empty"><span className="loading-later">Loading…</span></td></tr>}
                        {rows && rows.length === 0 && <tr><td colSpan={6} className="reg-empty">No deficiencies with this status.</td></tr>}
                        {(rows ?? []).map(({ deficiency: d, promissoryNote: pn }) => (
                            <tr key={d.id}>
                                <td data-label="Student"><strong>{d.student?.name}</strong><span className="reg-when">{d.student?.studentNumber}</span></td>
                                <td data-label="Deficiency">
                                    <strong>{d.category}</strong>
                                    {d.term && <span className="reg-when">{d.term}</span>}
                                    <span className="reg-when sx-wrap">{d.details}</span>
                                    {d.proofNote && <span className="reg-when sx-wrap">Student: {d.proofNote}</span>}
                                    {pn && <span className="reg-when sx-wrap">Promissory note: {money(pn.amount)} due {fmtDate(pn.dueDate)} ({pn.approvedBy})</span>}
                                </td>
                                <td data-label="Amount">{money(d.amount)}</td>
                                <td data-label="Due">{d.dueDate ? fmtDate(d.dueDate) : '—'}</td>
                                <td data-label="Status"><StatusChip status={d.status} />{d.source !== 'Manual' && <span className="reg-when">{d.source === 'Ojt' ? 'from OJT' : 'from a hold'}</span>}</td>
                                <td className="reg-actions">
                                    {d.proofFileId && <button type="button" className="btn btn-sm btn-ghost" onClick={() => openFile(proofFile, d.proofFileId)}>Proof</button>}
                                    {d.status === 'ProofSubmitted' && <>
                                        <button type="button" className="btn btn-sm" onClick={() => quick(() => acceptProof(d.id))}>Accept</button>
                                        <button type="button" className="btn btn-sm btn-ghost" onClick={() => setAction({ kind: 'return', d })}>Return</button>
                                    </>}
                                    {d.status === 'Open' && d.source !== 'Ojt' && <button type="button" className="btn btn-sm" onClick={() => setAction({ kind: 'settle', d })}>Settle</button>}
                                    {isCashier && (d.status === 'Open' || d.status === 'ProofSubmitted') && d.amount != null && (
                                        <button type="button" className="btn btn-sm btn-ghost" onClick={() => setAction({ kind: 'pn', d })}>Promissory note</button>
                                    )}
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>

            {posting && <PostDeficiencyModal office={office} onClose={() => setPosting(false)} onPosted={() => { setPosting(false); changed(); }} />}
            {importing && <ImportModal office={office} onClose={() => setImporting(false)} onImported={() => { setImporting(false); changed(); }} />}
            {action && <DeficiencyActionModal office={office} action={action} onClose={() => setAction(null)} onDone={() => { setAction(null); changed(); }} />}
        </>
    );
}

/* CLR-06: post many deficiencies from an Excel file. "Check file" runs every check without saving
   and lists the rejected rows; "Import" then posts the rows that passed. */
function ImportModal({ office, onClose, onImported }) {
    const [file, setFile] = useState(null);
    const [result, setResult] = useState(null);
    const [busy, setBusy] = useState(false);

    async function run(preview) {
        setBusy(true);
        try {
            const r = await importDeficiencies(office.id, file, preview);
            setResult(r);
            if (!preview) {
                notifySuccess(r.message);
                if (r.rejected.length === 0) onImported();
            }
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    const imported = result && !result.preview;

    return (
        <Modal wide title={`Import deficiencies — ${office.name}`} changed={!!file && !imported} onClose={imported ? onImported : onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={imported ? onImported : onClose}>{imported ? 'Done' : 'Cancel'}</button>
            {!imported && <>
                <button type="button" className="btn" disabled={busy || !file} onClick={() => run(true)}>Check file</button>
                <button type="button" className="btn btn-primary" disabled={busy || !file || !result?.preview || result.accepted === 0}
                    onClick={() => run(false)}>Import {result?.preview ? result.accepted : ''}</button>
            </>}
        </>}>
            <p className="modal-hint">
                Columns: Student No., Type, Details, Amount, Due date, How to settle.{' '}
                <button type="button" className="link-btn" onClick={() => downloadImportTemplate().catch(e => notifyError(e.message))}>Download the template</button>
            </p>
            {!imported && (
                <div className="field">
                    <label htmlFor="imp-file">Excel file (.xlsx)</label>
                    <input id="imp-file" type="file" accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
                        onChange={e => { setFile(e.target.files?.[0] || null); setResult(null); }} />
                </div>
            )}
            {result && (
                <>
                    <div className={`sx-note${result.accepted > 0 ? ' is-ok' : ' is-danger'}`}>{result.message}</div>
                    {result.rejected.length > 0 && (
                        <div className="reg-table-wrap">
                            <table className="reg-table">
                                <thead><tr><th>Row</th><th>Student No.</th><th>Why it was rejected</th></tr></thead>
                                <tbody>
                                    {result.rejected.map((r, i) => (
                                        <tr key={i}><td>{r.row}</td><td>{r.studentNumber || '—'}</td><td>{r.reason}</td></tr>
                                    ))}
                                </tbody>
                            </table>
                        </div>
                    )}
                </>
            )}
        </Modal>
    );
}

function DeficiencyActionModal({ office, action, onClose, onDone }) {
    const { kind, d } = action;
    const notes = useOfficeNotes(office);
    const use = kind === 'return' ? 'ReturnProof' : 'Settle';
    const [text, setText] = useState('');
    const [amount, setAmount] = useState(d.amount ?? '');
    const [due, setDue] = useState('');
    const [busy, setBusy] = useState(false);

    const conf = {
        return: { title: 'Return the proof', label: 'Return', run: () => returnProof(d.id, text), ok: text.trim().length >= 3 },
        settle: { title: 'Mark settled', label: 'Mark settled', run: () => settleDeficiency(d.id, text), ok: true },
        pn: { title: 'Record a promissory note', label: 'Record', run: () => recordPromissoryNote(d.id, Number(amount), due), ok: Number(amount) > 0 && !!due }
    }[kind];

    async function go() {
        setBusy(true);
        try {
            const result = await conf.run();
            notifySuccess(result.message);
            onDone();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <Modal title={conf.title} onClose={onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="button" className="btn btn-primary" disabled={busy || !conf.ok} onClick={go}>{conf.label}</button>
        </>}>
            <p className="modal-hint">{d.student?.name} — {d.category}</p>
            {kind === 'pn' ? (
                <>
                    <p className="modal-hint">The deficiency stops blocking the Cashier’s signature. The balance stays on record until paid.</p>
                    <div className="field-row">
                        <div className="field">
                            <label htmlFor="pn-amt">Amount (₱)</label>
                            <input id="pn-amt" type="number" min="0" step="0.01" value={amount} onChange={e => setAmount(e.target.value)} />
                        </div>
                        <div className="field">
                            <label htmlFor="pn-due">Pay by</label>
                            <input id="pn-due" type="date" value={due} onChange={e => setDue(e.target.value)} />
                        </div>
                    </div>
                </>
            ) : (
                <div className="field">
                    <label htmlFor="da-text">{kind === 'return' ? 'What is wrong with the proof' : 'Remarks (optional)'}</label>
                    <QuickNotes notes={notes.notesFor(use)} values={{ office: office.name, item: d.category }} onPick={n => setText(t => addNote(t, n.message))} />
                    <textarea id="da-text" value={text} onChange={e => setText(e.target.value)} />
                    <SaveAsQuickNote office={office} use={use} text={text} onSaved={notes.refresh} />
                </div>
            )}
        </Modal>
    );
}

// ------------------------------------------------------------------ quick notes

const USES = [
    { use: 'Hold', label: 'Hold messages' },
    { use: 'Deficiency', label: 'Deficiencies' },
    { use: 'ReturnProof', label: 'Returned proof' },
    { use: 'Settle', label: 'Settled remarks' }
];

/* The office's quick notes: its own (add, delete), what it often writes (save with one click) and the
   ready-made ones every office has. All of them appear as buttons above the matching box. */
function Templates({ office }) {
    const [rows, setRows] = useState(null);
    const [form, setForm] = useState({ use: 'Hold', title: '', message: '' });
    const [reload, setReload] = useState(0);

    useEffect(() => {
        let active = true;
        listTemplates(office.id).then(r => { if (active) setRows(r); }).catch(err => notifyError(err.message));
        return () => { active = false; };
    }, [office.id, reload]);

    async function save(note) {
        try {
            notifySuccess((await saveTemplate({ officeId: office.id, ...note })).message);
            if (note === form) setForm(f => ({ ...f, title: '', message: '' }));
            setReload(v => v + 1);
        } catch (err) {
            notifyError(err.message);
        }
    }

    async function remove(id) {
        try {
            await deleteTemplate(id);
            setReload(v => v + 1);
        } catch (err) {
            notifyError(err.message);
        }
    }

    return (
        <div className="sx-grid2">
            <section className="card sx-card">
                <h3>New quick note</h3>
                <p className="sx-muted">
                    Quick notes appear as buttons above the box they are for, so nobody signing for {office.name} has to type them.
                    Write {'{office}'} for the office&rsquo;s name and {'{item}'} for the deficiency; they are filled in when used.
                </p>
                <div className="field">
                    <label htmlFor="tp-use">For</label>
                    <select id="tp-use" value={form.use} onChange={e => setForm(f => ({ ...f, use: e.target.value }))}>
                        {USES.map(u => <option key={u.use} value={u.use}>{u.label}</option>)}
                    </select>
                </div>
                <div className="field">
                    <label htmlFor="tp-title">{form.use === 'Deficiency' ? 'Category' : 'Title'}</label>
                    <input id="tp-title" maxLength={100} value={form.title} onChange={e => setForm(f => ({ ...f, title: e.target.value }))} />
                </div>
                <div className="field">
                    <label htmlFor="tp-msg">{form.use === 'Deficiency' ? 'Details' : 'Message'}</label>
                    <textarea id="tp-msg" value={form.message} onChange={e => setForm(f => ({ ...f, message: e.target.value }))} />
                </div>
                <button type="button" className="btn btn-primary btn-sm" disabled={!form.title.trim() || form.message.trim().length < 5} onClick={() => save(form)}>Save quick note</button>
            </section>
            <section className="card sx-card">
                <h3>Quick notes for {office.name}</h3>
                {!rows ? <p className="sx-muted"><span className="loading-later">Loading…</span></p> : USES.map(u => {
                    const mine = rows.templates.filter(n => n.use === u.use);
                    const often = (rows.recent ?? []).filter(n => n.use === u.use);
                    const ownTitles = new Set(mine.map(n => n.title.toLowerCase()));
                    const ready = readyMade(office.kind, u.use).filter(n => !ownTitles.has(n.title.toLowerCase())); // the office's own wording replaces it
                    return (
                        <div key={u.use} className="sx-quick-group">
                            <h4>{u.label}</h4>
                            <ul className="sx-punches">
                                {mine.map(n => (
                                    <li key={n.id}>
                                        <span><strong>{n.title}</strong><span className="reg-when sx-wrap">{n.message}</span></span>
                                        <button type="button" className="link-btn" onClick={() => remove(n.id)}>Delete</button>
                                    </li>
                                ))}
                                {often.map(n => (
                                    <li key={`often-${n.message}`}>
                                        <span><strong>{n.title}</strong> <span className="chip chip-muted">Written for {n.times} students</span><span className="reg-when sx-wrap">{n.message}</span></span>
                                        <button type="button" className="link-btn" onClick={() => save({ use: u.use, title: n.title.replace(/…$/, ''), message: n.message })}>Save</button>
                                    </li>
                                ))}
                                {ready.map(n => (
                                    <li key={`ready-${n.title}`}>
                                        <span><strong>{n.title}</strong> <span className="chip chip-muted">Ready-made</span><span className="reg-when sx-wrap">{fillNote(n.message, { office: office.name })}</span></span>
                                    </li>
                                ))}
                            </ul>
                        </div>
                    );
                })}
            </section>
        </div>
    );
}
