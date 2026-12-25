import { useCallback, useEffect, useState } from 'react';
import { getAttendance } from './api';
import { notifyError } from '../shell/notify';
import { pollWhileShown } from '../shell/pollWhileShown';
import { StatusChip } from './shared';
import { fmtSpan, fmtHours, todayPHT } from './format';

/* Daily attendance: everyone expected at their agency on one day — on duty, timed out, not timed in
   or with no time out — and the records worth a second look. Today's view refreshes by itself. */

const FILTERS = [
    { key: 'all', label: 'Everyone', test: () => true },
    { key: 'OnDuty', label: 'On duty', test: r => r.state === 'OnDuty' },
    { key: 'NotTimedIn', label: 'Not timed in', test: r => r.state === 'NotTimedIn' },
    { key: 'TimedOut', label: 'Timed out', test: r => r.state === 'TimedOut' },
    { key: 'check', label: 'To check', test: r => r.state === 'NoTimeOut' || r.alerts.length > 0 || r.changes > 0 }
];

const STATE = {
    OnDuty: ['chip chip-green', 'On duty'],
    TimedOut: ['chip chip-blue', 'Timed out'],
    NotTimedIn: ['chip chip-muted', 'Not timed in'],
    NoTimeOut: ['chip chip-danger', 'No time out']
};

export default function AttendanceView({ onOpenDay, onOpenStudent, version }) {
    const [date, setDate] = useState(todayPHT);
    const [data, setData] = useState(null);
    const [filter, setFilter] = useState('all');

    const load = useCallback(() => getAttendance(date), [date]);
    useEffect(() => {
        let active = true;
        const run = async (quiet) => {
            try {
                const result = await load();
                if (active) setData(result);
            } catch (err) {
                if (!quiet) notifyError(err.message);
            }
        };
        run(false);
        const stopPolling = date === todayPHT() ? pollWhileShown(() => run(true), 60_000) : null;
        return () => { active = false; stopPolling?.(); };
    }, [load, date, version]);

    const rows = data?.rows ?? [];
    const shown = rows.filter(FILTERS.find(f => f.key === filter).test);

    return (
        <>
            <div className="sx-toolbar">
                <div className="sx-tabs" role="tablist" aria-label="Show">
                    {FILTERS.map(f => (
                        <button key={f.key} type="button" role="tab" className="sx-tab" aria-selected={filter === f.key} onClick={() => setFilter(f.key)}>
                            {f.label} {data && <span className="sx-count">{rows.filter(f.test).length}</span>}
                        </button>
                    ))}
                </div>
                <label className="reg-filter sx-push">
                    <span>Date</span>
                    <input type="date" max={todayPHT()} value={date} onChange={e => e.target.value && setDate(e.target.value)} />
                </label>
            </div>

            <div className="card reg-table-wrap">
                <table className="reg-table sx-stack">
                    <thead><tr><th>Student</th><th>Agency</th><th>Times</th><th>Hours</th><th>Status</th><th /></tr></thead>
                    <tbody>
                        {!data && <tr><td colSpan={6} className="reg-empty"><span className="loading-later">Loading…</span></td></tr>}
                        {data && shown.length === 0 && <tr><td colSpan={6} className="reg-empty">{rows.length === 0 ? 'No one is expected on duty on this date.' : 'No students in this view.'}</td></tr>}
                        {shown.map(r => (
                            <tr key={`${r.ojtId}-${r.agency}`}>
                                <td>
                                    <strong>{r.name}</strong>
                                    <span className="reg-when">{r.studentNumber} · {r.program}</span>
                                </td>
                                <td data-label="Agency">{r.agency}</td>
                                <td data-label="Times">
                                    {r.punches.length === 0 ? '—' : r.punches.map(p => (
                                        <div key={p.id} className="sx-session">
                                            <span className="sx-mono">{fmtSpan(p.timeInUtc, p.timeOutUtc)}</span>
                                            {p.isManual && <span className="sx-muted" title={p.manualReason}> typed in</span>}
                                        </div>
                                    ))}
                                </td>
                                <td data-label="Hours">{r.punches.length ? fmtHours(r.workedHours) : '—'}</td>
                                <td data-label="Status">
                                    <StatusChip status={r.state} label={STATE[r.state][1]} className={STATE[r.state][0]} />
                                    <div>
                                        {r.alerts.filter(a => !(a === 'No time out' && r.state === 'NoTimeOut')).map(a => <span key={a} className="sx-flag">{a}</span>)}
                                        {r.changes > 0 && <span className="sx-flag is-info">{r.changes} change{r.changes > 1 ? 's' : ''}</span>}
                                    </div>
                                </td>
                                <td className="reg-actions">
                                    {r.dayId
                                        ? <button type="button" className="btn btn-sm" onClick={() => onOpenDay(r.dayId)}>Open day</button>
                                        : <button type="button" className="btn btn-sm btn-ghost" onClick={() => onOpenStudent(r.ojtId)}>Student</button>}
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>
            <p className="sx-muted" style={{ marginTop: '0.6rem' }}>
                “To check” lists missing time outs, sessions under 15 minutes, and days where a time was undone, typed in, corrected or removed.
                {data?.isToday && ' This view refreshes every minute.'}
            </p>
        </>
    );
}
