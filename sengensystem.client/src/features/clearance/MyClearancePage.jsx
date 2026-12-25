import { useCallback, useEffect, useState } from 'react';
import { getMyClearance, requestClearance, requestSigning, uploadProof, downloadCertificate } from './api';
import { OfficeWhere } from './OfficeWhere';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmAction } from '../shell/confirm';
import { pollWhileShown } from '../shell/pollWhileShown';
import { StatusChip, Modal } from '../ojt/shared';
import { fmtDate, fmtWhen } from '../ojt/format';
import '../registration/registration.css';
import '../ojt/ojt.css';

/* The student's clearance (CLR-08..15): request it, then ask each office in order to sign. A hold
   shows the office's note; deficiencies list what to settle and take proof uploads. Once the
   School Admin gives final approval the certificate can be downloaded. */

export default function MyClearancePage() {
    const [data, setData] = useState(null);
    const [error, setError] = useState(null);
    const [busy, setBusy] = useState(false);
    const [proofFor, setProofFor] = useState(null);
    const [reload, setReload] = useState(0);
    const [period, setPeriod] = useState(null); // null: the server picks the clearance in progress
    const refresh = useCallback(() => setReload(v => v + 1), []);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const result = await getMyClearance(period);
                if (active) { setData(result); setError(null); }
            } catch (err) {
                if (active) setError(err.message);
            }
        })();
        return () => { active = false; };
    }, [reload, period]);

    // NFR-14: while the student is in a queue, keep the number and "ahead" count fresh.
    const inQueue = (data?.clearance?.items ?? []).some(i => i.status === 'Waiting' || i.status === 'BeingChecked');
    useEffect(() => {
        if (!inQueue) return undefined;
        return pollWhileShown(refresh, 20_000);
    }, [inQueue, refresh]);

    async function run(fn) {
        setBusy(true);
        try {
            const result = await fn();
            if (result?.message) notifySuccess(result.message);
            refresh();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    if (error) return <div className="reg-page"><header className="reg-head"><div><h2>My clearance</h2></div></header><div className="alert" role="alert">{error}</div></div>;
    if (!data) {
        return (
            <div className="reg-page">
                <header className="reg-head"><div><h2>My clearance</h2></div></header>
                <p className="reg-empty"><span className="loading-later">Loading…</span></p>
            </div>
        );
    }

    const c = data.clearance;
    const items = c?.items ?? [];
    const severalTypes = data.types.length > 1;
    const typeName = data.types.find(t => t.periodId === data.periodId)?.name ?? '';
    const signed = items.filter(i => i.status === 'Signed' || i.status === 'Waived').length;
    const openDeficiencies = data.deficiencies.filter(d => d.status === 'Open' || d.status === 'ProofSubmitted');

    async function request() {
        const ok = await confirmAction({
            title: severalTypes ? `Request ${typeName}?` : 'Request clearance?',
            message: 'The Academic Head approves the request. Then you ask each office to sign, in order.',
            confirmLabel: 'Request clearance'
        });
        if (ok) run(() => requestClearance(data.typeId, data.isLateRequest ? data.periodId : null));
    }

    return (
        <div className="reg-page">
            <header className="reg-head">
                <div>
                    <h2>My clearance</h2>
                    <p className="reg-sub">
                        {data.semester?.name ?? '—'}
                        {data.period && ` · clearance period ${fmtDate(data.period.openDate)} – ${fmtDate(data.period.closeDate)}`}
                    </p>
                </div>
                {c && <StatusChip status={c.status} />}
            </header>

            {data.enrollmentBlock && <div className="sx-note is-danger">{data.enrollmentBlock}</div>}
            {data.ojtNote && <div className="sx-note">{data.ojtNote}</div>}

            {severalTypes && (
                <div className="sx-tabs" role="tablist" aria-label="Clearance">
                    {data.types.map(t => (
                        <button key={t.periodId} type="button" role="tab" aria-selected={t.periodId === data.periodId}
                            className="sx-tab" onClick={() => setPeriod(t.periodId)}>{t.term ? `${t.name}, ${t.term}` : t.name}</button>
                    ))}
                </div>
            )}

            {c?.isLate && <div className="sx-note is-danger">The clearance period has closed and your clearance is not complete. It is marked late, but you can still finish it.</div>}

            {data.certificate && (
                <section className={`card sx-card`}>
                    <div className="sx-card-head">
                        <h3>{data.certificate.revoked ? 'Certificate revoked' : 'You are Fully Cleared'}</h3>
                        <span className="sx-mono">{data.certificate.referenceNo}</span>
                    </div>
                    {data.certificate.revoked
                        ? <div className="sx-note is-danger">{data.certificate.revokeReason}</div>
                        : <>
                            <p className="sx-muted">Issued {fmtWhen(data.certificate.issuedAtUtc)}. Anyone can check it with the QR code on the certificate.</p>
                            <button type="button" className="btn btn-primary btn-sm"
                                onClick={() => downloadCertificate(data.certificate.id, data.certificate.referenceNo).catch(e => notifyError(e.message))}>
                                Download certificate (PDF)
                            </button>
                        </>}
                </section>
            )}

            {(!c || c.status === 'Declined') && (
                <section className="card sx-card">
                    <h3>{c?.status === 'Declined' ? 'Your request was declined' : severalTypes ? typeName : 'Request clearance'}</h3>
                    {c?.declineReason && <div className="sx-note is-danger">{c.declineReason}</div>}
                    {data.isLateRequest && <p className="sx-muted">The clearance period of {data.semester?.name} has closed, but you can still request this clearance and finish it late.</p>}
                    {data.requestBlocker && <p className="sx-muted">{data.requestBlocker}</p>}
                    <button type="button" className="btn btn-primary" disabled={!data.canRequest || busy} onClick={request}>
                        {c?.status === 'Declined' ? 'Request again' : 'Request clearance'}
                    </button>
                </section>
            )}

            {c?.status === 'Requested' && (
                <div className="sx-note">You requested clearance on {fmtWhen(c.requestedAtUtc)}. Waiting for the Academic Head to approve it.</div>
            )}

            {items.length > 0 && (
                <section className="card sx-card">
                    <div className="sx-card-head">
                        <h3>Signatures</h3>
                        <span className="sx-muted">{signed} of {items.length} signed</span>
                    </div>
                    <ol className="sx-steps is-column">
                        {items.map(item => (
                            <SignatureStep key={item.id} item={item} busy={busy}
                                onRequest={() => run(() => requestSigning(item.id))} />
                        ))}
                    </ol>
                </section>
            )}

            {data.deficiencies.length > 0 && (
                <section className="card sx-card">
                    <div className="sx-card-head">
                        <h3>Deficiencies</h3>
                        {openDeficiencies.length > 0 && <span className="chip chip-danger">{openDeficiencies.length} open</span>}
                    </div>
                    <div className="reg-table-wrap">
                        <table className="reg-table sx-stack">
                            <thead><tr><th>Office</th><th>What</th><th>Amount</th><th>Due</th><th>Status</th><th /></tr></thead>
                            <tbody>
                                {data.deficiencies.map(d => (
                                    <tr key={d.id}>
                                        <td data-label="Office">{d.office}</td>
                                        <td data-label="What">
                                            <strong>{d.category}</strong>
                                            <span className="reg-when sx-wrap">{d.details}</span>
                                            {d.howToSettle && <span className="reg-when sx-wrap">How to settle: {d.howToSettle}</span>}
                                            {d.reviewRemarks && <span className="reg-when sx-wrap">Office: {d.reviewRemarks}</span>}
                                        </td>
                                        <td data-label="Amount">{d.amount != null ? `₱${Number(d.amount).toLocaleString('en-PH', { minimumFractionDigits: 2 })}` : '—'}</td>
                                        <td data-label="Due">{d.dueDate ? fmtDate(d.dueDate) : '—'}</td>
                                        <td data-label="Status"><StatusChip status={d.status} /></td>
                                        <td className="reg-actions">
                                            {d.canUploadProof && <button type="button" className="btn btn-sm" onClick={() => setProofFor(d)}>Upload proof</button>}
                                        </td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    </div>
                </section>
            )}

            {proofFor && <ProofModal deficiency={proofFor} onClose={() => setProofFor(null)} onDone={() => { setProofFor(null); refresh(); }} />}
        </div>
    );
}

function SignatureStep({ item, busy, onRequest }) {
    const cls = item.status === 'Signed' || item.status === 'Waived' ? 'is-done'
        : item.status === 'OnHold' ? 'is-hold'
            : ['Ready', 'Waiting', 'BeingChecked'].includes(item.status) ? 'is-current' : '';
    return (
        <li className={cls}>
            <div className="sx-card-head" style={{ marginBottom: 0 }}>
                <strong>{item.signOrder}. {item.office}</strong>
                <StatusChip status={item.status} />
            </div>
            {!['Signed', 'Waived'].includes(item.status) && <OfficeWhere office={item} />}
            {item.status === 'Signed' && <span>Signed by {item.signedBy} · {fmtWhen(item.signedAtUtc)}</span>}
            {item.status === 'Waived' && <span>Waived: {item.waiveReason}</span>}
            {item.status === 'Locked' && <span>Opens once the office before it signs.</span>}
            {item.status === 'Waiting' && (
                <span>
                    You are no. <span className="sx-queue-no" style={{ minWidth: '1.8rem', height: '1.6rem' }}>{item.queueNo}</span>
                    {' '}{item.ahead > 0 ? `· ${item.ahead} ahead of you` : '· you are next'}
                </span>
            )}
            {item.status === 'BeingChecked' && <span>The office is checking your record now.</span>}
            {item.hold && (
                <div className="sx-note is-danger">
                    {item.hold.message}
                    {item.hold.dueDate && `\nSettle by ${fmtDate(item.hold.dueDate)}.`}
                    {item.hold.emailStatus && <span className="sx-muted">{`\nEmail: ${item.hold.emailStatus.toLowerCase()}`}</span>}
                </div>
            )}
            {(item.status === 'Ready' || item.status === 'OnHold') && (
                <div className="sx-actions" style={{ marginTop: '0.4rem' }}>
                    <button type="button" className="btn btn-primary btn-sm" disabled={busy} onClick={onRequest}>
                        {item.status === 'OnHold' ? 'Ask again for signing' : 'Request signing'}
                    </button>
                </div>
            )}
        </li>
    );
}

function ProofModal({ deficiency, onClose, onDone }) {
    const [file, setFile] = useState(null);
    const [note, setNote] = useState('');
    const [busy, setBusy] = useState(false);

    async function send() {
        setBusy(true);
        try {
            const result = await uploadProof(deficiency.id, file, note);
            notifySuccess(result.message);
            onDone();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <Modal title={`Proof for: ${deficiency.category}`} onClose={onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="button" className="btn btn-primary" disabled={busy || !file} onClick={send}>Send proof</button>
        </>}>
            <p className="modal-hint">{deficiency.office} checks it, then marks the deficiency settled or returns it.</p>
            <div className="field">
                <label htmlFor="pf-file">Receipt or document (PDF up to 5 MB, or a JPG or PNG photo)</label>
                <input id="pf-file" type="file" accept="application/pdf,image/jpeg,image/png" onChange={e => setFile(e.target.files?.[0] || null)} />
            </div>
            <div className="field">
                <label htmlFor="pf-note">Note (optional)</label>
                <textarea id="pf-note" value={note} onChange={e => setNote(e.target.value)} />
            </div>
        </Modal>
    );
}
