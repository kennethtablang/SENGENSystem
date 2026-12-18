import { fmtSpan, fmtTime, fmtWhen } from './format';

/* A duty day's time history. Entries are never deleted, so a corrected, undone or removed time still
   shows what was first recorded. */

const LABEL = {
    TimedIn: 'Timed in', TimedOut: 'Timed out', TimeInUndone: 'Time in undone', TimeOutUndone: 'Time out undone',
    ManualAdded: 'Time typed in', MissingTimeOutAdded: 'Missing time out typed in', Corrected: 'Corrected', Removed: 'Removed'
};

function describe(e) {
    switch (e.action) {
        case 'TimedIn': return fmtTime(e.afterInUtc);
        case 'TimedOut': return fmtTime(e.afterOutUtc);
        case 'TimeInUndone': return `was ${fmtTime(e.beforeInUtc)}`;
        case 'TimeOutUndone': return `was ${fmtTime(e.beforeOutUtc)}`;
        case 'Removed': return `was ${fmtSpan(e.beforeInUtc, e.beforeOutUtc)}`;
        case 'Corrected': return `${fmtSpan(e.beforeInUtc, e.beforeOutUtc)} changed to ${fmtSpan(e.afterInUtc, e.afterOutUtc)}`;
        default: return fmtSpan(e.afterInUtc, e.afterOutUtc);
    }
}

export default function TimeHistory({ log }) {
    if (!log?.length) return null;
    return (
        <details className="sx-history" open={log.some(e => e.action !== 'TimedIn' && e.action !== 'TimedOut')}>
            <summary>Time history ({log.length})</summary>
            <ol>
                {log.map(e => (
                    <li key={e.id}>
                        <strong>{LABEL[e.action] ?? e.action}</strong> <span>{describe(e)}</span>
                        {e.reason && <span className="sx-history-why">Reason: {e.reason}</span>}
                        <span className="sx-muted">Recorded {fmtWhen(e.atUtc)}</span>
                    </li>
                ))}
            </ol>
        </details>
    );
}
