import '../registration/registration.css'; // .preauth-bulkbar, .preauth-check-col, .preauth-skipped

/* The pieces of a bulk selection (see useBulkSelection): the bar above the table, the checkbox
   cells, and the result. */

export function BulkBar({ bulk, label, hint, action, busyLabel, busy, onRun }) {
    const count = bulk.selected.size;
    return (
        <div className="preauth-bulkbar" role="region" aria-label={label}>
            <span>
                <strong>{count}</strong> student{count === 1 ? '' : 's'} selected
                <span className="preauth-bulkbar-hint"> {hint}</span>
            </span>
            <button className="btn btn-sm btn-ghost" type="button" disabled={busy || bulk.pickableCount === 0} onClick={bulk.togglePage}>
                {bulk.allPicked ? 'Unselect this page' : 'Select all on this page'}
            </button>
            <button className="btn btn-sm btn-ghost" type="button" disabled={busy} onClick={bulk.stop}>Cancel</button>
            <button className="btn btn-sm btn-primary" type="button" disabled={busy || count === 0} onClick={onRun}>
                {busy ? busyLabel : `${action} ${count || ''}`.trim()}
            </button>
        </div>
    );
}

export function BulkHeadCell({ bulk, busy, label }) {
    if (!bulk.selecting) return null;
    return (
        <th className="preauth-check-col">
            <input type="checkbox" aria-label={label} checked={bulk.allPicked}
                disabled={busy || bulk.pickableCount === 0} onChange={bulk.togglePage} />
        </th>
    );
}

/* `blocked` is why this row cannot be ticked, if it cannot. */
export function BulkCell({ bulk, busy, row, name, blocked }) {
    if (!bulk.selecting) return null;
    return (
        <td className="preauth-check-col" onClick={e => e.stopPropagation()}>
            <input type="checkbox" aria-label={`Select ${name}`} checked={bulk.selected.has(row.id)}
                disabled={busy || Boolean(blocked)} title={blocked || undefined} onChange={() => bulk.toggle(row)} />
        </td>
    );
}

export function BulkResult({ result }) {
    if (!result) return null;
    return (
        <div className={result.ok ? 'alert alert-success' : 'alert'} role={result.ok ? 'status' : 'alert'}>
            <p>{result.text}</p>
            {result.reasons.length > 0 && (
                <ul className="preauth-skipped">
                    {result.reasons.map(r => <li key={r}>{r}</li>)}
                </ul>
            )}
        </div>
    );
}
