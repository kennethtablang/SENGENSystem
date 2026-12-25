import { useEffect, useState } from 'react';
import SetupModal from '../academic/SetupModal';
import { previewShift, shiftProgram } from './api';
import { programOptions } from './options';
import { notifySuccess, notifyError } from '../shell/notify';
import QuickReasons from '../shell/QuickReasons';

/* FR-SIS-22: the Registrar moves a student to another course of the school (a shiftee).

   Not the same as correcting a program entered by mistake (Edit details): the student has
   history. The preview shows, before anything changes, which subjects of the new curriculum the
   student already has (passed here, under the same subject or code, or credited from a previous
   school) and what stops the shift. After it, the student finishes on Evaluate transferee like a
   transferee: the rest of the new curriculum is ruled on there, and they enlist once it is done. */
export default function ShiftCourseModal({ registration, onClose, onShifted }) {
    const [program, setProgram] = useState('');
    const [semesterId, setSemesterId] = useState('');
    const [reason, setReason] = useState('');
    const [preview, setPreview] = useState(null);
    const [error, setError] = useState('');
    const [fieldErrors, setFieldErrors] = useState({});
    const [busy, setBusy] = useState(false);

    useEffect(() => {
        let active = true;
        previewShift(registration.id, program, semesterId)
            .then(data => {
                if (!active) return;
                setPreview(data);
                setError('');
                if (!semesterId && data.semesterId) setSemesterId(data.semesterId);
            })
            .catch(err => { if (active) setError(err.message); });
        return () => { active = false; };
    }, [registration.id, program, semesterId]);

    const label = (code) => programOptions.find(o => o.value === code)?.label ?? code;
    const blockers = program ? preview?.blockers ?? [] : [];
    const carry = program ? preview?.carryOver ?? [] : [];
    const ready = program && semesterId && reason.trim() && preview?.program === program && blockers.length === 0;

    async function submit() {
        setBusy(true); setFieldErrors({});
        try {
            const result = await shiftProgram(registration.id, { program, semesterId, reason: reason.trim() });
            notifySuccess(`${registration.fullName} moved to ${program}. ${result.carriedOver} subject(s) carried over; finish the credit evaluation on Evaluate transferee.`);
            onShifted(result.registration);
        } catch (err) {
            notifyError(err.message);
            setFieldErrors(err.fieldErrors || {});
        } finally {
            setBusy(false);
        }
    }

    return (
        <SetupModal
            title={`Shift ${registration.fullName} to another course`}
            onClose={onClose}
            className="shift-modal"
            changed={Boolean(program || reason)}
            footer={<>
                <span className="setup-foot-spacer" />
                <button type="button" className="btn btn-ghost" onClick={onClose} disabled={busy}>Cancel</button>
                <button type="button" className="btn btn-primary" onClick={submit} disabled={busy || !ready}>
                    {busy ? 'Shifting…' : 'Shift course'}
                </button>
            </>}
        >
            <p className="reg-edit-hint">
                For a student moving to another course, with the approved shifting form. Subjects they passed
                that the new curriculum also has carry over at once; the rest are decided on <strong>Evaluate
                transferee</strong>, and the student can enlist once that evaluation is complete. Their results in
                {' '}{preview?.currentProgram ?? registration.program} stay on file. To fix a program entered by
                mistake, use Edit details instead.
            </p>
            {error && <div className="alert" role="alert">{error}</div>}

            <div className="myreg-grid">
                <div className="field">
                    <label htmlFor="shift-program">New course *</label>
                    <select id="shift-program" value={program} onChange={e => setProgram(e.target.value)} disabled={busy}>
                        <option value="">Select…</option>
                        {(preview?.programs ?? []).map(code => <option key={code} value={code}>{label(code)}</option>)}
                    </select>
                    {fieldErrors.program && <p className="field-error">{fieldErrors.program[0]}</p>}
                </div>
                <div className="field">
                    <label htmlFor="shift-term">Starts in *</label>
                    <select id="shift-term" value={semesterId} onChange={e => setSemesterId(e.target.value)} disabled={busy}>
                        {(preview?.terms ?? []).length === 0 && <option value="">No open term</option>}
                        {(preview?.terms ?? []).map(t => (
                            <option key={t.id} value={t.id}>{t.name}{t.isActive ? ' (active)' : ''}</option>
                        ))}
                    </select>
                    {fieldErrors.semesterId && <p className="field-error">{fieldErrors.semesterId[0]}</p>}
                </div>
            </div>

            {program && preview?.program === program && (
                <section className="shift-preview">
                    {blockers.length > 0 ? (
                        <div className="alert" role="alert">
                            <p>This student cannot shift yet:</p>
                            <ul>{blockers.map(b => <li key={b}>{b}</li>)}</ul>
                        </div>
                    ) : (
                        <>
                            <h4 className="reg-detail-title">
                                {carry.length} of {preview.subjectsInCurriculum} subjects of {preview.curriculumName} carry over
                            </h4>
                            {carry.length === 0 ? (
                                <p className="reg-empty">Nothing matches the new curriculum; every subject is decided on the evaluation.</p>
                            ) : (
                                <ul className="shift-carry">
                                    {carry.map(s => (
                                        <li key={s.subjectId}>
                                            <span className="reg-mono">{s.code}</span> {s.title} · {s.units}u
                                            <span className="reg-when reg-wrap">from {s.source}</span>
                                        </li>
                                    ))}
                                </ul>
                            )}
                            {preview.replacesEvaluation && (
                                <p className="reg-when reg-wrap">
                                    Their credit evaluation ({preview.replacesEvaluation === 'Completed' ? 'completed' : 'in progress'}) was
                                    made against the old curriculum. It is redone against the new one; what it credited is kept in
                                    the shift's history and carried over where the subject is the same.
                                </p>
                            )}
                        </>
                    )}
                </section>
            )}

            <div className="field">
                <label htmlFor="shift-reason">Reason *</label>
                <QuickReasons kind="shiftCourse" value={reason} disabled={busy} onChange={v => setReason(v.slice(0, 500))} />
                <textarea id="shift-reason" rows={3} maxLength={500} value={reason} disabled={busy}
                    placeholder="For example: approved shifting form of 12/20/2026"
                    aria-describedby="shift-reason-hint"
                    onChange={e => setReason(e.target.value)} />
                <p id="shift-reason-hint" className="field-hint shift-reason-hint">
                    <span>Kept in the student's history and the audit trail.</span>
                    <span>{reason.length}/500</span>
                </p>
                {fieldErrors.reason && <p className="field-error">{fieldErrors.reason[0]}</p>}
            </div>
        </SetupModal>
    );
}
