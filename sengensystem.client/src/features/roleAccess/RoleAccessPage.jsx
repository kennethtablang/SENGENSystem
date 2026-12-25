import { Fragment, useEffect, useMemo, useState } from 'react';
import { getRoleAccess, saveRoleAccess } from './api';
import { useUnsavedWarning } from '../shell/useUnsaved';
import { notifyError, notifySuccess } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { TableSearch } from '../shell/tableControls';
import '../registration/registration.css';
import './roleAccess.css';

const ROLES = [
    ['SuperAdmin', 'Super Admin'], ['SchoolAdmin', 'School Admin'], ['AcademicHead', 'Academic Head'], ['Registrar', 'Registrar'],
    ['AdmissionOfficer', 'Admission Officer'], ['Cashier', 'Cashier'], ['FacultyMember', 'Faculty Member'], ['Student', 'Student']
];
const label = role => ROLES.find(([key]) => key === role)[1];

/* Every function against every role. The ticks take effect on the server as well as in the sidebar.
   `draft` holds only the ticks that differ from what is saved, keyed "page|role". */
export default function RoleAccessPage() {
    const [functions, setFunctions] = useState(null);
    const [error, setError] = useState(null);
    const [draft, setDraft] = useState({});
    const [search, setSearch] = useState('');
    const [busy, setBusy] = useState(false);
    const [reload, setReload] = useState(0);
    useUnsavedWarning(Object.keys(draft).length > 0);

    useEffect(() => {
        let active = true;
        getRoleAccess().then(d => { if (active) { setFunctions(d.functions); setDraft({}); } }).catch(err => { if (active) setError(err.message); });
        return () => { active = false; };
    }, [reload]);

    const groups = useMemo(() => {
        const wanted = search.trim().toLowerCase();
        const out = new Map();
        for (const f of functions ?? []) {
            if (wanted && !`${f.label} ${f.group}`.toLowerCase().includes(wanted)) continue;
            out.set(f.group, [...(out.get(f.group) ?? []), f]);
        }
        return [...out];
    }, [functions, search]);

    if (error) return <div className="reg-page"><div className="alert" role="alert">{error}</div></div>;
    if (!functions) {
        return (
            <div className="reg-page">
                <header className="reg-head"><div><h2>Role access</h2></div></header>
                <p className="reg-empty"><span className="loading-later">Loading…</span></p>
            </div>
        );
    }

    const isOn = (f, role) => draft[`${f.key}|${role}`] ?? f.roles[role].allowed;
    const set = (next, f, role, on) => {
        const key = `${f.key}|${role}`;
        if (on === f.roles[role].allowed) delete next[key]; else next[key] = on;
    };
    const toggle = (f, role) => setDraft(d => { const next = { ...d }; set(next, f, role, !isOn(f, role)); return next; });
    const cells = functions.flatMap(f => ROLES.filter(([r]) => f.roles[r].canChange).map(([r]) => [f, r]));
    const custom = cells.filter(([f, r]) => isOn(f, r) !== f.roles[r].byDefault).length;
    const changes = Object.entries(draft).map(([key, allowed]) => {
        const [page, role] = key.split('|');
        return { function: page, role, allowed };
    });

    function restoreDefaults() {
        setDraft(d => {
            const next = { ...d };
            for (const [f, r] of cells) set(next, f, r, f.roles[r].byDefault);
            return next;
        });
    }

    async function save() {
        const name = c => `${functions.find(f => f.key === c.function).label} (${label(c.role)})`;
        const list = on => changes.filter(c => c.allowed === on).map(name).join(', ');
        const ok = await confirmAction({
            title: `Save ${changes.length} change${changes.length === 1 ? '' : 's'}?`,
            message: [list(true) && `Turn on: ${list(true)}.`, list(false) && `Turn off: ${list(false)}.`, 'This applies to everyone with the role, right away.'].filter(Boolean).join(' '),
            confirmLabel: 'Save'
        });
        if (!ok) return;
        setBusy(true);
        try {
            notifySuccess((await saveRoleAccess(changes)).message);
            setReload(v => v + 1);
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>Role access</h2>
                    <p className="reg-sub">Tick a function to give it to a role. Clear the tick to take it away.</p>
                </div>
            </header>

            <div className="ra-bar">
                <TableSearch value={search} onChange={setSearch} placeholder="Function name" label="Find a function" />
                <span className="ra-count">{changes.length > 0 ? `${changes.length} not saved` : custom > 0 ? `${custom} changed from the defaults` : 'All defaults'}</span>
                <button type="button" className="btn btn-ghost btn-sm" disabled={busy || custom === 0} onClick={restoreDefaults}>Restore defaults</button>
                <button type="button" className="btn btn-sm" disabled={busy || changes.length === 0} onClick={() => setDraft({})}>Undo</button>
                <button type="button" className="btn btn-primary btn-sm" disabled={busy || changes.length === 0} onClick={save}>Save</button>
            </div>

            <div className="card ra-wrap">
                <table className="ra-table">
                    <thead>
                        <tr><th>Function</th>{ROLES.map(([key, name]) => <th key={key}>{name}</th>)}</tr>
                    </thead>
                    <tbody>
                        {groups.length === 0 && <tr><td colSpan={ROLES.length + 1} className="reg-empty">No function matches.</td></tr>}
                        {groups.map(([group, items]) => (
                            <Fragment key={group}>
                                <tr className="ra-group"><th colSpan={ROLES.length + 1} scope="colgroup"><span>{group}</span></th></tr>
                                {items.map(f => (
                                    <tr key={f.key}>
                                        <th scope="row">{f.label}</th>
                                        {ROLES.map(([role, name]) => {
                                            const cell = f.roles[role];
                                            const on = isOn(f, role);
                                            if (!cell.canChange) {
                                                return <td key={role}><span className={on ? 'ra-fixed' : 'ra-none'} aria-label={on ? 'Always on' : 'Not available'}>{on ? '✓' : '–'}</span></td>;
                                            }
                                            const unsaved = `${f.key}|${role}` in draft;
                                            return (
                                                <td key={role} className={unsaved ? 'is-unsaved' : on !== cell.byDefault ? 'is-custom' : undefined}>
                                                    <label title={on !== cell.byDefault ? `Default: ${cell.byDefault ? 'on' : 'off'}` : undefined}>
                                                        <input type="checkbox" checked={on} disabled={busy} aria-label={`${f.label} for ${name}`} onChange={() => toggle(f, role)} />
                                                    </label>
                                                </td>
                                            );
                                        })}
                                    </tr>
                                ))}
                            </Fragment>
                        ))}
                    </tbody>
                </table>
            </div>
            <p className="ra-legend">
                ✓ always on. – cannot be given to that role. Students never get an office function. OJT monitoring, OJT hours &amp; subjects and File backups
                stay with the Academic Head because they open medical certificates.
            </p>
        </div>
    );
}
