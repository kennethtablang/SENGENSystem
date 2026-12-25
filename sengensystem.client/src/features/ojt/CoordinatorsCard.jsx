import { useEffect, useState } from 'react';
import { getCoordinators, saveCoordinator } from './api';
import { notifySuccess, notifyError } from '../shell/notify';

/* The Academic Head puts faculty members in charge of a program's OJT students. A tick saves at once;
   clearing the last one ends the assignment. */
export default function CoordinatorsCard() {
    const [data, setData] = useState(null);
    const [picked, setPicked] = useState([]); // chosen from the list, no program ticked yet
    const [busy, setBusy] = useState(false);
    const [reload, setReload] = useState(0);

    useEffect(() => {
        let active = true;
        getCoordinators().then(d => { if (active) setData(d); }).catch(err => notifyError(err.message));
        return () => { active = false; };
    }, [reload]);

    async function toggle(person, program) {
        const programs = person.programs.includes(program) ? person.programs.filter(p => p !== program) : [...person.programs, program];
        setBusy(true);
        try {
            notifySuccess((await saveCoordinator(person.id, programs)).message);
            setPicked(list => [...new Set([...list, person.id])]); // stays in view until the page is reopened
            setReload(v => v + 1);
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    const shown = (data?.faculty ?? []).filter(f => f.programs.length > 0 || picked.includes(f.id));
    const others = (data?.faculty ?? []).filter(f => !shown.includes(f));

    return (
        <section className="card sx-card">
            <div className="sx-card-head">
                <h3>OJT Coordinators</h3>
                {others.length > 0 && (
                    <select aria-label="Add a faculty member" value="" disabled={busy} onChange={e => setPicked(list => [...list, e.target.value])}>
                        <option value="" disabled>Add a faculty member…</option>
                        {others.map(f => <option key={f.id} value={f.id}>{f.name}</option>)}
                    </select>
                )}
            </div>
            <p className="sx-muted">
                A coordinator sees OJT monitoring for the programs you tick: attendance, duty days, journals, agency details and duty hours.
                The MOA, marking ready, terminating, completing and medical certificates stay with you.
            </p>
            {!data ? <p className="sx-muted"><span className="loading-later">Loading…</span></p> : shown.length === 0 ? <p className="sx-muted">No coordinator yet.</p> : (
                <div className="reg-table-wrap">
                    <table className="reg-table">
                        <thead><tr><th>Faculty member</th>{data.programs.map(p => <th key={p.program} title={p.label}>{p.program}</th>)}</tr></thead>
                        <tbody>
                            {shown.map(f => (
                                <tr key={f.id}>
                                    <td><strong>{f.name}</strong><span className="reg-when">{f.email}</span></td>
                                    {data.programs.map(p => (
                                        <td key={p.program}>
                                            <label className="sx-check" style={{ margin: 0 }}>
                                                <input type="checkbox" checked={f.programs.includes(p.program)} disabled={busy}
                                                    aria-label={`${f.name} coordinates ${p.program}`} onChange={() => toggle(f, p.program)} />
                                                {p.program}
                                            </label>
                                        </td>
                                    ))}
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            )}
        </section>
    );
}
