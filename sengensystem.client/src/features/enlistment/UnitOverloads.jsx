import { useEffect, useState } from 'react';
import { listOverloads, grantOverload, removeOverload } from './api';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { Modal } from '../ojt/shared';
import { formatPHT } from '../registration/options';
import QuickReasons from '../shell/QuickReasons';

/* FR-ENL-09/26: every student may hold up to the unit limit on the Parameters page (25 by default)
   each term. Going over it needs the Registrar: this card lists who has an overload this term,
   and "Allow an overload…" finds a student and sets their limit with a reason. Each change is
   audited and the student is notified. */
export default function UnitOverloads({ refreshKey }) {
    const [data, setData] = useState(null);
    const [reload, setReload] = useState(0);
    const [editing, setEditing] = useState(null);   // null | 'new' | a student row

    useEffect(() => {
        let active = true;
        listOverloads()
            .then(r => { if (active) setData(r); })
            .catch(() => { /* Advisory card: a failure must not take the approvals queue down with it. */ });
        return () => { active = false; };
    }, [refreshKey, reload]);

    if (!data || !data.semester) return null;

    async function remove(o) {
        const ok = await confirmAction({
            title: `Remove ${o.name}’s overload?`,
            message: data.limit > 0
                ? `Their limit goes back to ${data.limit} units. Subjects they already have stay, but they can't add more while they hold ${o.heldUnits}.`
                : 'Subjects they already have stay.',
            confirmLabel: 'Remove overload', danger: true
        });
        if (!ok) return;
        try {
            notifySuccess((await removeOverload(o.registrationId)).message);
            setReload(v => v + 1);
        } catch (ex) {
            notifyError(ex.message);
        }
    }

    return (
        <section className="card enl-overloads">
            <div className="enl-overloads-head">
                <div>
                    <h3>Unit overloads</h3>
                    <p className="reg-sub">
                        {data.limit > 0
                            ? <>Each student may take up to <strong>{data.limit} units</strong> in {data.semester}. Only you can let a student take more.</>
                            : <>There is no unit limit in {data.semester} (Parameters sets it to 0).</>}
                    </p>
                </div>
                <button type="button" className="btn" onClick={() => setEditing('new')}>Allow an overload…</button>
            </div>

            {data.overloads.length > 0 && (
                <div className="reg-table-wrap">
                    <table className="reg-table">
                        <thead><tr><th>Student</th><th>Units</th><th>Reason</th><th>Allowed by</th><th aria-label="Actions" /></tr></thead>
                        <tbody>
                            {data.overloads.map(o => (
                                <tr key={o.registrationId}>
                                    <td><strong>{o.name}</strong><span className="reg-when">{o.studentNumber} · {o.program} {o.yearLevel}</span></td>
                                    <td className="enl-overload-units"><strong>{o.heldUnits}</strong> of {o.maxUnits}</td>
                                    <td>{o.reason}</td>
                                    <td>{o.grantedBy}<span className="reg-when">{formatPHT(o.grantedAtUtc)}</span></td>
                                    <td className="enl-overload-actions">
                                        <button type="button" className="link-btn" onClick={() => setEditing({ ...o, overloadUnits: o.maxUnits })}>Change</button>
                                        <button type="button" className="link-btn link-btn-danger" onClick={() => remove(o)}>Remove</button>
                                    </td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            )}

            {editing && (
                <OverloadDialog
                    student={editing === 'new' ? null : editing}
                    limit={data.limit}
                    max={data.maxOverloadUnits}
                    onClose={() => setEditing(null)}
                    onSaved={() => { setEditing(null); setReload(v => v + 1); }} />
            )}
        </section>
    );
}

function OverloadDialog({ student: initial, limit, max, onClose, onSaved }) {
    const [student, setStudent] = useState(initial);
    const [q, setQ] = useState('');
    const [found, setFound] = useState(null);   // { q, matches } for the last search that answered
    const [units, setUnits] = useState(initial?.overloadUnits ? String(initial.overloadUnits) : '');
    const [reason, setReason] = useState(initial?.reason ?? '');
    const [errors, setErrors] = useState({});
    const [busy, setBusy] = useState(false);

    useEffect(() => {
        const term = q.trim();
        if (student || term.length < 2) return;
        let active = true;
        const timer = setTimeout(() => {
            listOverloads(term)
                .then(r => { if (active) setFound({ q: term, matches: r.matches }); })
                .catch(ex => notifyError(ex.message));
        }, 250);
        return () => { active = false; clearTimeout(timer); };
    }, [q, student]);

    function choose(m) {
        setStudent(m);
        setUnits(String(m.overloadUnits ?? (limit > 0 ? Math.min(max, limit + 3) : '')));
    }

    async function save() {
        setBusy(true);
        setErrors({});
        try {
            const result = await grantOverload(student.registrationId, units === '' ? null : Number(units), reason);
            notifySuccess(result.message);
            onSaved();
        } catch (ex) {
            setErrors(ex.fieldErrors || {});
            notifyError(ex.message);
        } finally {
            setBusy(false);
        }
    }

    // Shown only for what is typed now, so an older answer never lists the wrong students.
    const matches = !student && found && found.q === q.trim() ? found.matches : null;
    const min = Math.max(limit > 0 ? limit + 1 : 1, student?.heldUnits ?? 0);
    const changed = !!student && (units !== String(initial?.overloadUnits ?? '') || reason !== (initial?.reason ?? ''));

    return (
        <Modal title={initial ? `Change ${initial.name}’s overload` : 'Allow a unit overload'} onClose={onClose} changed={changed}
            footer={student && <>
                <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
                <button type="button" className="btn btn-primary" disabled={busy || units === '' || reason.trim().length < 5} onClick={save}>
                    {initial ? 'Save overload' : 'Allow overload'}
                </button>
            </>}>
            {!student ? (
                <>
                    <div className="field">
                        <label htmlFor="ov-search">Student</label>
                        <input id="ov-search" type="search" autoFocus autoComplete="off" value={q} onChange={e => setQ(e.target.value)}
                            placeholder="Name or student number" />
                    </div>
                    {matches && matches.length === 0 && <p className="reg-sub">No student matches “{q.trim()}”.</p>}
                    {matches && matches.length > 0 && (
                        <ul className="enl-overload-matches">
                            {matches.map(m => (
                                <li key={m.registrationId}>
                                    <button type="button" onClick={() => choose(m)}>
                                        <span><strong>{m.name}</strong><span className="reg-when">{m.studentNumber} · {m.program} {m.yearLevel}</span></span>
                                        <span className="enl-overload-held">
                                            {m.heldUnits} units held{m.overloadUnits ? ` · overload ${m.overloadUnits}` : ''}
                                        </span>
                                    </button>
                                </li>
                            ))}
                        </ul>
                    )}
                </>
            ) : (
                <>
                    <p className="enl-overload-who">
                        <strong>{student.name}</strong> <span className="reg-when">{student.studentNumber} · {student.program} {student.yearLevel} · {student.heldUnits} units held this term</span>
                        {!initial && <button type="button" className="link-btn" onClick={() => { setStudent(null); setErrors({}); }}>Choose another student</button>}
                    </p>
                    <div className="field">
                        <label htmlFor="ov-units">Units they may take this term</label>
                        <input id="ov-units" type="number" inputMode="numeric" min={min} max={max} step={1}
                            value={units} onChange={e => setUnits(e.target.value)} />
                        <p className="field-hint">
                            {limit > 0 ? `More than the ${limit}-unit limit, up to ${max}.` : `Up to ${max}.`}
                        </p>
                        {errors.maxUnits && <p className="field-error">{errors.maxUnits[0]}</p>}
                    </div>
                    <div className="field">
                        <label htmlFor="ov-reason">Reason</label>
                        <QuickReasons kind="overload" value={reason} onChange={setReason} />
                        <textarea id="ov-reason" rows={3} value={reason} onChange={e => setReason(e.target.value)}
                            placeholder="For example: graduating this term and needs the back subject" />
                        <p className="field-hint">Recorded in the audit trail. The student is told they may take more units.</p>
                        {errors.reason && <p className="field-error">{errors.reason[0]}</p>}
                    </div>
                </>
            )}
        </Modal>
    );
}
