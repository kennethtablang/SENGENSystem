import { useEffect, useState } from 'react';
import SetupModal from '../academic/SetupModal';
import { notifySuccess, notifyError } from '../shell/notify';
import { formatPHT } from '../registration/options';
import { useServerTable } from '../shell/useServerTable';
import { SortHeader, Pagination } from '../shell/tableControls';
import { allNavItems } from '../shell/nav';
import { listFeedback, getFeedback, updateFeedback, fetchScreenshotUrl } from './api';
import { STATUSES, adminStatusLabel, statusChip, kindLabel } from './meta';
import '../registration/registration.css';
import './feedback.css';

/* Bug reports and feedback, triaged by the School Admin and the Super Admin.

   Every change an admin makes that the reporter can see, a new status or a new reply, reaches the
   reporter's bell. Moving a report to Resolved or Closed also emails them: "the problem you
   reported has been fixed" is the message the whole loop exists to deliver, so the page says
   plainly when a save will send it. */

const VIEWS = [
    { key: 'Open', label: 'Open' },
    ...STATUSES.map(s => ({ key: s, label: adminStatusLabel[s] })),
    { key: 'All', label: 'All' }
];

const severityChip = {
    Blocking: 'chip fb-chip-blocking',
    Major: 'chip chip-yellow',
    Minor: 'chip chip-muted'
};

export default function FeedbackAdminPage() {
    const [rows, setRows] = useState([]);
    const [total, setTotal] = useState(0);
    const [counts, setCounts] = useState({});
    const [loading, setLoading] = useState(true);
    const [status, setStatus] = useState('Open');
    const [kind, setKind] = useState('All');
    const [search, setSearch] = useState('');
    const [appliedSearch, setAppliedSearch] = useState('');
    const [reload, setReload] = useState(0);
    const [openId, setOpenId] = useState(null);

    const table = useServerTable({
        rows,
        total,
        initialSort: { key: 'createdAtUtc', dir: 'desc' },
        search: appliedSearch
    });

    useEffect(() => {
        let active = true;
        (async () => {
            setLoading(true);
            try {
                const data = await listFeedback({ status, kind, ...table.query });
                if (!active) return;
                setRows(data.reports);
                setTotal(data.total);
                setCounts(data.counts || {});
            } catch (err) {
                if (active) notifyError(err.message);
            } finally {
                if (active) setLoading(false);
            }
        })();
        return () => { active = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [status, kind, table.queryKey, reload]);

    const openCount = (counts.New || 0) + (counts.InReview || 0) + (counts.InProgress || 0);
    const countFor = key => key === 'Open' ? openCount
        : key === 'All' ? Object.values(counts).reduce((a, b) => a + b, 0)
        : counts[key] || 0;

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>Bug reports &amp; feedback</h2>
                    <p className="reg-sub">
                        Problems and ideas sent in by users. Each reporter was thanked when they submitted.
                        Updating a report notifies them in the app, and marking it <strong>Resolved</strong> or{' '}
                        <strong>Closed</strong> also emails them the outcome and your reply.
                    </p>
                </div>
                <div className="reg-controls">
                    <form onSubmit={e => { e.preventDefault(); setAppliedSearch(search); }} className="reg-search">
                        <input aria-label="Search reference, title, or reporter"
                            type="search" placeholder="Search reference, title, or reporter" size={36}
                            value={search} onChange={e => setSearch(e.target.value)}
                        />
                    </form>
                    <label className="reg-filter">
                        <span>Type</span>
                        <select value={kind} onChange={e => setKind(e.target.value)}>
                            <option value="All">All types</option>
                            <option value="Bug">Bugs</option>
                            <option value="Suggestion">Suggestions</option>
                            <option value="General">Other feedback</option>
                        </select>
                    </label>
                </div>
            </header>

            <div className="fb-views" role="tablist" aria-label="Filter by status">
                {VIEWS.map(v => (
                    <button
                        key={v.key} type="button" role="tab" aria-selected={status === v.key}
                        className={`fb-view${status === v.key ? ' is-on' : ''}`}
                        onClick={() => setStatus(v.key)}
                    >
                        {v.label} <span className="fb-view-count">{countFor(v.key)}</span>
                    </button>
                ))}
            </div>

            {loading ? (
                <p className="reg-empty"><span className="loading-later">Loading…</span></p>
            ) : rows.length === 0 ? (
                <p className="reg-empty">
                    {appliedSearch ? 'No reports match your search.' : 'Nothing here. No reports in this view.'}
                </p>
            ) : (
                <div className="card reg-table-wrap">
                    <table className="reg-table fb-table">
                        <thead>
                            <tr>
                                <SortHeader label="Reference" sortKey="reference" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Report" sortKey="title" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Type" sortKey="kind" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Impact" sortKey="severity" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Status" sortKey="status" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Submitted" sortKey="createdAtUtc" sort={table.sort} onSort={table.toggleSort} />
                            </tr>
                        </thead>
                        <tbody>
                            {table.pageRows.map(row => (
                                <tr key={row.id} className="fb-row" onClick={() => setOpenId(row.id)}>
                                    <td><span className="fb-ref">{row.reference}</span></td>
                                    <td style={{ whiteSpace: 'normal' }}>
                                        <button type="button" className="fb-link" onClick={e => { e.stopPropagation(); setOpenId(row.id); }}>
                                            {row.title}
                                        </button>
                                        {row.hasScreenshot && <span className="fb-clip" title="Has a screenshot"> 📎</span>}
                                        <span className="reg-when">{row.reporterName} · {row.reporterRole}</span>
                                    </td>
                                    <td>{kindLabel(row.kind, true)}</td>
                                    <td>{row.severity ? <span className={severityChip[row.severity]}>{row.severity}</span> : '—'}</td>
                                    <td><span className={statusChip(row.status)}>{adminStatusLabel[row.status]}</span></td>
                                    <td><span className="reg-when">{formatPHT(row.createdAtUtc)}</span></td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                    <Pagination {...table} />
                </div>
            )}

            {openId && (
                <FeedbackDetail
                    id={openId}
                    onClose={() => setOpenId(null)}
                    onSaved={() => setReload(v => v + 1)}
                />
            )}
        </div>
    );
}

function FeedbackDetail({ id, onClose, onSaved }) {
    const [report, setReport] = useState(null);
    const [shotUrl, setShotUrl] = useState(null);
    const [draft, setDraft] = useState({ status: 'New', responseToReporter: '', internalNote: '' });
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState(null);

    useEffect(() => {
        let active = true;
        let objectUrl = null;
        (async () => {
            try {
                const data = await getFeedback(id);
                if (!active) return;
                setReport(data);
                setDraft({
                    status: data.status,
                    responseToReporter: data.responseToReporter || '',
                    internalNote: data.internalNote || ''
                });
                if (data.hasScreenshot) {
                    objectUrl = await fetchScreenshotUrl(id);
                    if (active) setShotUrl(objectUrl);
                }
            } catch (err) {
                if (active) setError(err.message);
            }
        })();
        return () => {
            active = false;
            if (objectUrl) URL.revokeObjectURL(objectUrl);
        };
    }, [id]);

    const finishing = report && draft.status !== report.status
        && (draft.status === 'Resolved' || draft.status === 'Closed');
    const pageLabel = report?.pagePath
        ? allNavItems().find(i => i.to === report.pagePath)?.label ?? report.pagePath
        : null;

    async function save() {
        setBusy(true);
        setError(null);
        try {
            const result = await updateFeedback(id, { ...draft, rowVersion: report.rowVersion });
            notifySuccess(result.message);
            onSaved();
            onClose();
        } catch (err) {
            setError(err.message);
        } finally {
            setBusy(false);
        }
    }

    const footer = (
        <>
            <button type="button" className="btn btn-ghost" onClick={onClose} disabled={busy}>Cancel</button>
            <button type="button" className="btn btn-primary" onClick={save} disabled={busy || !report}>
                {busy ? 'Saving…' : finishing ? 'Save and email reporter' : 'Save'}
            </button>
        </>
    );

    return (
        <SetupModal title={report ? `${report.reference} · ${kindLabel(report.kind, true)}` : 'Report'} onClose={busy ? () => {} : onClose} footer={footer} className="fb-modal">
            {!report ? (
                error ? <div className="alert" role="alert">{error}</div> : <p className="reg-empty"><span className="loading-later">Loading…</span></p>
            ) : (
                <div className="fb-detail">
                    <h3 className="fb-detail-title">{report.title}</h3>
                    <dl className="fb-meta">
                        <dt>From</dt>
                        <dd>{report.reporterName} ({report.reporterRole}) · {report.reporterEmail}</dd>
                        <dt>Sent</dt><dd>{formatPHT(report.createdAtUtc)}</dd>
                        {pageLabel && <><dt>Page</dt><dd>{pageLabel} <code>{report.pagePath}</code></dd></>}
                        {report.severity && <><dt>Impact</dt><dd><span className={severityChip[report.severity]}>{report.severity}</span></dd></>}
                        {report.handledBy && <><dt>Last handled by</dt><dd>{report.handledBy}</dd></>}
                        {report.browserInfo && <><dt>Browser</dt><dd className="fb-browser">{report.browserInfo}</dd></>}
                    </dl>

                    <p className="fb-desc">{report.description}</p>

                    {shotUrl && (
                        <a href={shotUrl} target="_blank" rel="noopener noreferrer" className="fb-detail-shot">
                            <img src={shotUrl} alt={`Screenshot attached to ${report.reference}`} />
                        </a>
                    )}

                    <div className="fb-triage">
                        <div className="field">
                            <label htmlFor="fb-status">Status</label>
                            <select id="fb-status" value={draft.status} onChange={e => setDraft(d => ({ ...d, status: e.target.value }))}>
                                {STATUSES.map(s => <option key={s} value={s}>{adminStatusLabel[s]}</option>)}
                            </select>
                        </div>

                        <div className="field">
                            <label htmlFor="fb-reply">
                                Reply to the reporter{draft.status === 'Closed' ? ' (required to close)' : ''}
                            </label>
                            <textarea
                                id="fb-reply" rows={4} maxLength={2000}
                                placeholder={draft.status === 'Resolved'
                                    ? 'e.g. Fixed: the section picker now loads correctly. Thank you for reporting it!'
                                    : 'Shown to the reporter on their reports page.'}
                                value={draft.responseToReporter}
                                onChange={e => setDraft(d => ({ ...d, responseToReporter: e.target.value }))}
                            />
                        </div>

                        <div className="field">
                            <label htmlFor="fb-note">Internal note <em>(admins only)</em></label>
                            <textarea
                                id="fb-note" rows={3} maxLength={2000}
                                placeholder="Steps tried, cause found, who is fixing it…"
                                value={draft.internalNote}
                                onChange={e => setDraft(d => ({ ...d, internalNote: e.target.value }))}
                            />
                        </div>

                        {finishing && (
                            <div className="fb-email-note" role="status">
                                Saving will email <strong>{report.reporterName}</strong> at {report.reporterEmail}{' '}
                                that {report.reference} is <strong>{draft.status === 'Resolved' ? (report.kind === 'Bug' ? 'fixed' : 'done') : 'closed'}</strong>
                                {draft.responseToReporter.trim() ? ', with your reply.' : '.'}
                            </div>
                        )}
                        {error && <div className="alert" role="alert">{error}</div>}
                    </div>
                </div>
            )}
        </SetupModal>
    );
}
