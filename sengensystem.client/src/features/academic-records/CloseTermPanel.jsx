import { useEffect, useState } from 'react';
import { previewCloseTerm, closeTerm } from './api';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmAction } from '../shell/confirm';

/* Most subjects end in a pass, so closing the term fills those in from enlistment and leaves the
   Registrar only the failures and drops. It never changes a result that is already on file. The card
   is there only while the school has closing a term turned on (System parameters). */

const plural = (n, word) => `${n} ${word}${n === 1 ? '' : 's'}`;

export default function CloseTermPanel({ onClosed }) {
    const [data, setData] = useState(null);
    const [open, setOpen] = useState(false);
    const [busy, setBusy] = useState(false);
    const [done, setDone] = useState(null);

    useEffect(() => {
        let active = true;
        previewCloseTerm().then(preview => { if (active) setData(preview); }).catch(() => {});
        return () => { active = false; };
    }, []);

    async function load(semesterId) {
        setBusy(true);
        try {
            setData(await previewCloseTerm(semesterId));
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    function toggle() {
        setOpen(!open);
        setDone(null);
        if (!open) load(data?.term?.id);
    }

    async function close(term) {
        if (!(await confirmAction({
            title: `Close ${term.name}?`,
            message: `${plural(term.toPass, 'subject')} of ${plural(term.students, 'student')} will be recorded as Passed. `
                + (term.hasEnded ? '' : `The term does not end until ${term.endDate}. `)
                + 'Record the failures and drops afterwards, on each student’s sheet or by Excel import.',
            confirmLabel: 'Record as Passed'
        }))) return;

        setBusy(true);
        try {
            const res = await closeTerm(term.id);
            setDone(res.message);
            notifySuccess(res.message);
            onClosed();
            await load(term.id);
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    if (!data?.enabled) return null;
    const term = data.term;
    return (
        <section className="card arec-import">
            <header>
                <div>
                    <h3>Close the term</h3>
                    <p>
                        Records every approved subject with no result yet as Passed. You then change only the
                        failures and drops. Results already on file are never changed.
                    </p>
                </div>
                <button type="button" className="btn btn-sm btn-ghost" aria-expanded={open} onClick={toggle}>
                    {open ? 'Hide' : 'Open'}
                </button>
            </header>

            {open && (
                <div className="arec-import-body arec-close">
                    {!term ? (
                        <span className="reg-when">{busy ? 'Loading…' : 'No term has been set up yet.'}</span>
                    ) : (
                        <>
                            <label className="arec-term">
                                Term
                                <select value={term.id} disabled={busy} onChange={e => { setDone(null); load(e.target.value); }}>
                                    {data.terms.map(t => (
                                        <option key={t.id} value={t.id}>{t.name}{t.isActive ? ' (active)' : ''}</option>
                                    ))}
                                </select>
                            </label>
                            <ul>
                                <li><strong>{term.toPass}</strong> to record as Passed, for {plural(term.students, 'student')}</li>
                                <li><strong>{term.alreadyRecorded}</strong> already on file, left as they are</li>
                                {term.ojtLeftOut > 0 && (
                                    <li><strong>{term.ojtLeftOut}</strong> OJT left out: recorded as Passed when the OJT is marked completed</li>
                                )}
                                {term.pendingRequests > 0 && (
                                    <li><strong>{term.pendingRequests}</strong> seat {term.pendingRequests === 1 ? 'request was' : 'requests were'} never decided, so not counted</li>
                                )}
                            </ul>
                            {term.blocked && <div className="alert" role="alert">{term.blocked}</div>}
                            {done && <div className="alert alert-success" role="status">{done}</div>}
                            <button type="button" className="btn btn-primary"
                                disabled={busy || !!term.blocked || term.toPass === 0} onClick={() => close(term)}>
                                {term.toPass === 0 ? 'Nothing left to record' : `Record ${term.toPass} as Passed`}
                            </button>
                        </>
                    )}
                </div>
            )}
        </section>
    );
}
