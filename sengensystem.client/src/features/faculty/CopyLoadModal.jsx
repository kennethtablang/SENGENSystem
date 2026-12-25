import { useEffect, useState } from 'react';
import SetupModal from '../academic/SetupModal';
import { previewLoadCopy, copyLoad } from './api';
import { notifySuccess, notifyError } from '../shell/notify';

/* FR-FAC-06: start a term's load from the same term last year. The preview lists what will be added
   and, with the reason, what will not; nothing already assigned is changed. */
export default function CopyLoadModal({ semesterId, onClose, onCopied }) {
    const [plan, setPlan] = useState(null);
    const [error, setError] = useState('');
    const [busy, setBusy] = useState(false);

    useEffect(() => {
        let active = true;
        previewLoadCopy(semesterId)
            .then(data => { if (active) setPlan(data); })
            .catch(err => { if (active) setError(err.message); });
        return () => { active = false; };
    }, [semesterId]);

    async function apply() {
        setBusy(true); setError('');
        try {
            const result = await copyLoad(semesterId);
            notifySuccess(result.message);
            onCopied();
            onClose();
        } catch (err) {
            setError(err.message);
            notifyError(err.message);
            setBusy(false);
        }
    }

    const footer = (
        <>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="button" className="btn btn-primary" disabled={busy || !plan?.toCopy} onClick={apply}>
                {busy ? 'Copying…' : plan?.toCopy ? `Copy ${plan.toCopy} class${plan.toCopy === 1 ? '' : 'es'}` : 'Nothing to copy'}
            </button>
        </>
    );

    return (
        <SetupModal title="Copy last year's load" onClose={onClose} footer={footer} className="fl-modal-wide">
            {error && <div className="alert" role="alert">{error}</div>}
            {!plan ? (!error && <p className="fl-empty"><span className="loading-later">Loading…</span></p>) : !plan.sourceName ? (
                <p>No earlier school year has a faculty load for the same term as {plan.semesterName}.</p>
            ) : (
                <div className="fl-copy">
                    <p>
                        From <strong>{plan.sourceName}</strong> to <strong>{plan.semesterName}</strong>. Classes are
                        matched by section and subject code. Classes already assigned this term are not changed.
                    </p>
                    {plan.alreadyThere > 0 && <p>{plan.alreadyThere} already assigned to the same faculty member.</p>}

                    {plan.faculty.length > 0 && (
                        <section>
                            <h3>Will be added ({plan.toCopy})</h3>
                            <table className="fl-table">
                                <thead><tr><th>Faculty member</th><th>Classes</th><th>Units</th></tr></thead>
                                <tbody>
                                    {plan.faculty.map(f => (
                                        <tr key={f.name}>
                                            <td><strong>{f.name}</strong></td>
                                            <td className="fl-num">{f.classes}</td>
                                            <td className="fl-num">{f.units}</td>
                                        </tr>
                                    ))}
                                </tbody>
                            </table>
                        </section>
                    )}

                    {plan.skipped.length > 0 && (
                        <section>
                            <h3>Left for you to assign ({plan.skipped.length})</h3>
                            <table className="fl-table">
                                <thead><tr><th>Class last year</th><th>Faculty member</th><th>Why it is not copied</th></tr></thead>
                                <tbody>
                                    {plan.skipped.map(s => (
                                        <tr key={`${s.subjectCode}|${s.classSection}`}>
                                            <td><strong>{s.subjectCode}</strong> {s.classSection}</td>
                                            <td>{s.faculty}</td>
                                            <td>{s.reason}</td>
                                        </tr>
                                    ))}
                                </tbody>
                            </table>
                        </section>
                    )}
                </div>
            )}
        </SetupModal>
    );
}
