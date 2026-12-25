import { useEffect, useState } from 'react';
import { getClearanceSetup, createOffice, updateOffice, addSignatory, removeSignatory, savePeriod, createClearanceType, updateClearanceType } from './api';
import { OfficeWhere } from './OfficeWhere';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { Modal } from '../ojt/shared';
import { fmtDate, humanize } from '../ojt/format';
import '../registration/registration.css';
import '../ojt/ojt.css';

/* The School Admin's clearance setup (CLR-01..03, BR-C8/C9): the signatory offices in signing
   order, who signs for each (with dated substitutes), and each term's clearance period. */

export default function ClearanceSetupPage() {
    const [data, setData] = useState(null);
    const [reload, setReload] = useState(0);
    const [editing, setEditing] = useState(null);
    const [assigning, setAssigning] = useState(null);
    const [editingType, setEditingType] = useState(null);
    const refresh = () => setReload(v => v + 1);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await getClearanceSetup();
                if (active) setData(result);
            } catch (err) {
                notifyError(err.message);
            }
        })();
        return () => { active = false; };
    }, [reload]);

    if (!data) {
        return (
            <div className="reg-page">
                <header className="reg-head"><div><h2>Clearance setup</h2></div></header>
                <p className="reg-empty"><span className="loading-later">Loading…</span></p>
            </div>
        );
    }

    async function unassign(s) {
        const ok = await confirmAction({ title: `Remove ${s.name}?`, message: 'They stop seeing this office’s queue.', confirmLabel: 'Remove', danger: true });
        if (!ok) return;
        try {
            await removeSignatory(s.id);
            notifySuccess(`${s.name} removed.`);
            refresh();
        } catch (err) {
            notifyError(err.message);
        }
    }

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>Clearance setup</h2>
                    <p className="reg-sub">Offices sign in this order. The School Admin office gives final approval and must be last.</p>
                </div>
                <button type="button" className="btn btn-primary btn-sm" onClick={() => setEditing({})}>Add office</button>
            </header>

            {data.todo.length > 0 && (
                <div className="sx-note is-danger" role="status">
                    <strong>Before students can finish their clearance:</strong>
                    <ul className="sx-todo">{data.todo.map(t => <li key={t}>{t}</li>)}</ul>
                </div>
            )}

            <PeriodCard semesters={data.semesters} types={data.types.filter(t => t.isActive)} onSaved={refresh} />

            <section className="card sx-card">
                <div className="sx-card-head">
                    <h3>Clearances offered</h3>
                    <button type="button" className="btn btn-sm" onClick={() => setEditingType({})}>Add a clearance</button>
                </div>
                <p className="reg-sub">Most terms need only the semester clearance. Add another, such as one for graduating students, if it has its own dates or offices.</p>
                <ul className="sx-punches">
                    {data.types.map(t => (
                        <li key={t.id}>
                            <span>
                                <strong>{t.name}</strong>{!t.isActive && <span className="chip chip-muted" style={{ marginLeft: '0.4rem' }}>Inactive</span>}
                                <span className="reg-when sx-wrap">{data.offices.filter(o => o.isActive && t.officeIds.includes(o.id)).map(o => o.name).join(' → ') || 'No offices'}</span>
                            </span>
                            <span className="sx-row-actions"><button type="button" className="link-btn" onClick={() => setEditingType(t)}>Edit</button></span>
                        </li>
                    ))}
                </ul>
            </section>

            {data.offices.map(o => (
                <section key={o.id} className="card sx-card" style={{ opacity: o.isActive ? 1 : 0.65 }}>
                    <div className="sx-card-head">
                        <h3 className="sx-office-title"><span className="sx-queue-no">{o.signOrder}</span>{o.name}</h3>
                        <div className="sx-actions" style={{ margin: 0 }}>
                            <span className="chip chip-muted">{humanize(o.kind)}</span>
                            {!o.isActive && <span className="chip chip-muted">Inactive</span>}
                            <button type="button" className="btn btn-sm btn-ghost" onClick={() => setEditing(o)}>Edit</button>
                            <button type="button" className="btn btn-sm" onClick={() => setAssigning(o)}>Assign signatory</button>
                        </div>
                    </div>
                    <OfficeWhere office={o} empty="No location or office hours yet. Students see them on My clearance; add them with Edit." />
                    {o.signatories.length === 0 ? <div className="sx-note is-danger">No signatory. Students cannot get past this office.</div> : (
                        <ul className="sx-punches">
                            {o.signatories.map(s => (
                                <li key={s.id}>
                                    <span>
                                        <strong>{s.name}</strong> <span className="sx-muted">{humanize(s.role)}</span>
                                        {s.isSubstitute && <span className="chip chip-yellow" style={{ marginLeft: '0.4rem' }}>Substitute</span>}
                                        {(s.validFrom || s.validTo) && <span className="reg-when">{s.validFrom ? fmtDate(s.validFrom) : '…'} – {s.validTo ? fmtDate(s.validTo) : '…'}</span>}
                                    </span>
                                    <span className="sx-row-actions">
                                        {s.activeToday ? <span className="chip chip-green">Signing today</span> : <span className="chip chip-muted">Not today</span>}
                                        <button type="button" className="link-btn" onClick={() => unassign(s)}>Remove</button>
                                    </span>
                                </li>
                            ))}
                        </ul>
                    )}
                </section>
            ))}

            {editing && <OfficeModal office={editing} kinds={data.kinds} nextOrder={data.offices.find(o => o.isActive && o.kind === 'SchoolAdmin')?.signOrder ?? Math.max(0, ...data.offices.map(o => o.signOrder)) + 1}
                onClose={() => setEditing(null)} onSaved={() => { setEditing(null); refresh(); }} />}
            {editingType && <TypeModal type={editingType} offices={data.offices.filter(o => o.isActive)}
                onClose={() => setEditingType(null)} onSaved={() => { setEditingType(null); refresh(); }} />}
            {assigning && <AssignModal office={assigning} staff={data.staff} onClose={() => setAssigning(null)} onSaved={() => { setAssigning(null); refresh(); }} />}
        </div>
    );
}

function TypeModal({ type, offices, onClose, onSaved }) {
    const [form, setForm] = useState({
        name: type.name ?? '', isActive: type.isActive ?? true, officeIds: type.officeIds ?? offices.map(o => o.id)
    });
    const [busy, setBusy] = useState(false);
    const toggle = id => setForm(f => ({ ...f, officeIds: f.officeIds.includes(id) ? f.officeIds.filter(x => x !== id) : [...f.officeIds, id] }));

    async function save() {
        setBusy(true);
        try {
            const result = type.id ? await updateClearanceType(type.id, form) : await createClearanceType(form);
            notifySuccess(result.message);
            onSaved();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <Modal title={type.id ? `Edit ${type.name}` : 'Add a clearance'} onClose={onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="button" className="btn btn-primary" disabled={busy || form.name.trim().length < 2} onClick={save}>Save</button>
        </>}>
            <div className="field">
                <label htmlFor="ct-name">Name</label>
                <input id="ct-name" value={form.name} maxLength={100} placeholder="Graduation clearance" onChange={e => setForm(f => ({ ...f, name: e.target.value }))} />
            </div>
            <fieldset className="sx-fieldset">
                <legend>Offices that sign, in order</legend>
                {offices.map(o => (
                    <label key={o.id} className="sx-check">
                        <input type="checkbox" checked={o.kind === 'SchoolAdmin' || form.officeIds.includes(o.id)} disabled={o.kind === 'SchoolAdmin'} onChange={() => toggle(o.id)} />
                        {o.signOrder}. {o.name}{o.kind === 'SchoolAdmin' && <span className="sx-muted"> always gives the final approval</span>}
                    </label>
                ))}
            </fieldset>
            <label className="sx-check">
                <input type="checkbox" checked={form.isActive} onChange={e => setForm(f => ({ ...f, isActive: e.target.checked }))} /> Offered to students
            </label>
        </Modal>
    );
}

function PeriodCard({ semesters, types, onSaved }) {
    const [typeId, setTypeId] = useState(types[0]?.id ?? '');
    const [semesterId, setSemesterId] = useState(() => (semesters.find(s => s.isActive) ?? semesters[0])?.id ?? '');
    const semester = semesters.find(s => s.id === semesterId);
    const datesOf = (sem, type) => {
        const p = semesters.find(x => x.id === sem)?.periods.find(x => x.typeId === type);
        return { open: p?.openDate ?? '', close: p?.closeDate ?? '' };
    };
    const [dates, setDates] = useState(() => datesOf(semesterId, typeId));
    const [busy, setBusy] = useState(false);

    function pick(id) {
        setSemesterId(id);
        setDates(datesOf(id, typeId));
    }

    function pickType(id) {
        setTypeId(id);
        setDates(datesOf(semesterId, id));
    }

    async function save() {
        setBusy(true);
        try {
            const result = await savePeriod({ semesterId, typeId: typeId || null, openDate: dates.open, closeDate: dates.close });
            notifySuccess(result.message);
            onSaved();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    if (!semester) return <div className="sx-note">Create a term first.</div>;

    return (
        <section className="card sx-card">
            <h3>Clearance period</h3>
            <div className="sx-form-grid">
                {types.length > 1 && (
                    <div className="field">
                        <label htmlFor="cp-type">Clearance</label>
                        <select id="cp-type" value={typeId} onChange={e => pickType(e.target.value)}>
                            {types.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
                        </select>
                    </div>
                )}
                <div className="field">
                    <label htmlFor="cp-sem">Term</label>
                    <select id="cp-sem" value={semesterId} onChange={e => pick(e.target.value)}>
                        {semesters.map(s => <option key={s.id} value={s.id}>{s.name}{s.isActive ? ' (active)' : ''}</option>)}
                    </select>
                </div>
                <div className="field">
                    <label htmlFor="cp-open">Opens</label>
                    <input id="cp-open" type="date" value={dates.open} onChange={e => setDates(d => ({ ...d, open: e.target.value }))} />
                </div>
                <div className="field">
                    <label htmlFor="cp-close">Closes</label>
                    <input id="cp-close" type="date" max={semester.endDate} value={dates.close} onChange={e => setDates(d => ({ ...d, close: e.target.value }))} />
                    <p className="field-hint">No later than the term’s end, {fmtDate(semester.endDate)}.</p>
                </div>
            </div>
            <button type="button" className="btn btn-primary btn-sm" disabled={busy || !dates.open || !dates.close} onClick={save}>Save period</button>
        </section>
    );
}

function OfficeModal({ office, kinds, nextOrder, onClose, onSaved }) {
    const isNew = !office.id;
    const [form, setForm] = useState({
        name: office.name ?? '', kind: office.kind ?? 'Other', signOrder: office.signOrder ?? nextOrder, isActive: office.isActive ?? true,
        location: office.location ?? '', officeHours: office.officeHours ?? ''
    });
    const [busy, setBusy] = useState(false);

    async function save() {
        setBusy(true);
        try {
            const body = { ...form, signOrder: Number(form.signOrder) };
            const result = isNew ? await createOffice(body) : await updateOffice(office.id, body);
            notifySuccess(result.message);
            onSaved();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <Modal title={isNew ? 'Add office' : `Edit ${office.name}`} onClose={onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="button" className="btn btn-primary" disabled={busy || form.name.trim().length < 2} onClick={save}>Save</button>
        </>}>
            {isNew && <p className="modal-hint">The office already at this order, and those after it, move back by one.</p>}
            {!isNew && <p className="modal-hint">Changes apply to clearances opened from now on. Clearances already open keep their offices.</p>}
            <div className="field">
                <label htmlFor="of-name">Name</label>
                <input id="of-name" value={form.name} onChange={e => setForm(f => ({ ...f, name: e.target.value }))} />
            </div>
            <div className="field-row">
                <div className="field">
                    <label htmlFor="of-kind">Kind</label>
                    <select id="of-kind" value={form.kind} onChange={e => setForm(f => ({ ...f, kind: e.target.value }))}>
                        {kinds.map(k => <option key={k} value={k}>{humanize(k)}</option>)}
                    </select>
                </div>
                <div className="field">
                    <label htmlFor="of-order">Signing order</label>
                    <input id="of-order" type="number" min={1} max={50} value={form.signOrder} onChange={e => setForm(f => ({ ...f, signOrder: e.target.value }))} />
                </div>
            </div>
            <div className="field">
                <label htmlFor="of-location">Where students find it (optional)</label>
                <input id="of-location" maxLength={120} placeholder="e.g. Ground floor, beside the lobby" value={form.location} onChange={e => setForm(f => ({ ...f, location: e.target.value }))} />
            </div>
            <div className="field">
                <label htmlFor="of-hours">Office hours (optional)</label>
                <input id="of-hours" maxLength={120} placeholder="e.g. Mon–Fri, 8:00 AM–5:00 PM" value={form.officeHours} onChange={e => setForm(f => ({ ...f, officeHours: e.target.value }))} />
            </div>
            <label className="sx-check">
                <input type="checkbox" checked={form.isActive} onChange={e => setForm(f => ({ ...f, isActive: e.target.checked }))} /> Active
            </label>
        </Modal>
    );
}

function AssignModal({ office, staff, onClose, onSaved }) {
    const [form, setForm] = useState({ userId: '', validFrom: '', validTo: '', isSubstitute: false });
    const [busy, setBusy] = useState(false);

    async function save() {
        setBusy(true);
        try {
            const result = await addSignatory({
                officeId: office.id, userId: form.userId, isSubstitute: form.isSubstitute,
                validFrom: form.validFrom || null, validTo: form.validTo || null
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
        <Modal title={`Assign a signatory — ${office.name}`} onClose={onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="button" className="btn btn-primary" disabled={busy || !form.userId} onClick={save}>Assign</button>
        </>}>
            <div className="field">
                <label htmlFor="as-user">Staff member</label>
                <select id="as-user" value={form.userId} onChange={e => setForm(f => ({ ...f, userId: e.target.value }))}>
                    <option value="">Choose…</option>
                    {staff.map(s => <option key={s.id} value={s.id}>{s.name} — {humanize(s.role)}</option>)}
                </select>
            </div>
            <label className="sx-check">
                <input type="checkbox" checked={form.isSubstitute} onChange={e => setForm(f => ({ ...f, isSubstitute: e.target.checked }))} />
                Substitute (signs only between the dates below)
            </label>
            <div className="field-row">
                <div className="field">
                    <label htmlFor="as-from">From (optional)</label>
                    <input id="as-from" type="date" value={form.validFrom} onChange={e => setForm(f => ({ ...f, validFrom: e.target.value }))} />
                </div>
                <div className="field">
                    <label htmlFor="as-to">To (optional)</label>
                    <input id="as-to" type="date" value={form.validTo} onChange={e => setForm(f => ({ ...f, validTo: e.target.value }))} />
                </div>
            </div>
        </Modal>
    );
}
