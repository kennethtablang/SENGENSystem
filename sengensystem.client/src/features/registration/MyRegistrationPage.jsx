import { useEffect, useState } from 'react';
import SisDetailsForm from './SisDetailsForm';
import { pickDetails, changedDetails } from './sisDetails';
import { getMyRegistration, updateMyRegistration } from './api';
import { humanize } from './options';
import { notifySuccess, notifyError } from '../shell/notify';
import { useUnsavedWarning } from '../shell/useUnsaved';
import '../academic/academic.css';
import './registration.css';
import EmptyState from '../shell/EmptyState';

/* F-04 / FR-SIS-13: the student's own Student Information Sheet. The student can update their
   personal details at any time, before or after the Registrar confirms the registration; only a
   rejected registration is locked. Every change is sent to the Admission Officer, Registrar and
   Super Admin, and recorded with its old and new values (FR-SIS-16).

   Program, student type and the email are not editable here (see SisDetailsInput on the server). */

export default function MyRegistrationPage() {
    const [record, setRecord] = useState(null);
    const [form, setForm] = useState(null);
    const [error, setError] = useState('');
    const [noSheet, setNoSheet] = useState(false); // staff (e.g. the School Admin) open this page too, with no SIS of their own
    const [fieldErrors, setFieldErrors] = useState({});
    const [saving, setSaving] = useState(false);
    // Bumped after a save or cancel so the form remounts with the address picker closed.
    const [formKey, setFormKey] = useState(0);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const data = await getMyRegistration();
                if (active) { setRecord(data); setForm(pickDetails(data)); }
            } catch (err) {
                if (!active) return;
                if (err.status === 404) setNoSheet(true);
                else setError(err.message);
            }
        })();
        return () => { active = false; };
    }, []);

    const changed = record && form ? changedDetails(form, pickDetails(record)) : [];
    useUnsavedWarning(changed.length > 0);

    if (noSheet) return (
        <div className="setup-page">
            <header className="setup-head"><div><h2>My Student Information Sheet</h2></div></header>
            <EmptyState icon="idcard" title="Your account has no Student Information Sheet">
                This page is for students. A student&rsquo;s sheet is on Registration (SIS).
            </EmptyState>
        </div>
    );
    if (error) return <div className="setup-page"><header className="setup-head"><div><h2>My Student Information Sheet</h2></div></header><div className="alert" role="alert"><p>{error}</p></div></div>;
    if (!record || !form) return <div className="setup-page"><p className="setup-empty"><span className="loading-later">Loading…</span></p></div>;

    const err = (name) => fieldErrors[name]?.[0];

    async function save(e) {
        e.preventDefault();
        setSaving(true); setFieldErrors({});
        try {
            const patch = Object.fromEntries(changed.map(k => [k, form[k]]));
            const data = await updateMyRegistration(patch);
            setRecord(data); setForm(pickDetails(data)); setFormKey(k => k + 1);
            notifySuccess('Your Student Information Sheet was updated.');
        } catch (ex) {
            notifyError(ex.message);
            setFieldErrors(ex.fieldErrors || {});
        } finally { setSaving(false); }
    }

    function cancel() {
        setForm(pickDetails(record)); setFieldErrors({}); setFormKey(k => k + 1);
    }

    return (
        <div className="setup-page">
            <header className="setup-head">
                <div>
                    <h2>My Student Information Sheet</h2>
                    <p className="setup-sub">
                        <span className="reg-mono">{record.studentNumber}</span> · {record.program} ·{' '}
                        {humanize(record.studentType)} · {record.email}
                    </p>
                </div>
            </header>

            {record.canEdit ? (
                <div className="alert alert-success" role="status">
                    <p>
                        You can update your details here at any time
                        {record.status === 'Confirmed' ? '; your registration stays confirmed' : ''}.
                        Every change is sent to the Admission Officer, the Registrar and the system
                        administrator, and is recorded with its old and new values.
                    </p>
                    <p className="myreg-note">
                        To change your program, student type or email, please contact the Registrar’s office.
                    </p>
                </div>
            ) : (
                <div className="alert" role="status"><p>{record.lockedReason}</p></div>
            )}

            <form className="card myreg-card" onSubmit={save} noValidate>
                <fieldset disabled={!record.canEdit || saving} className="myreg-fieldset">
                    <SisDetailsForm key={formKey} form={form} setForm={setForm} err={err} idPrefix="my" />
                </fieldset>

                {record.canEdit && (
                    <div className="myreg-actions">
                        <button className="btn btn-primary" type="submit" disabled={saving || changed.length === 0}>
                            {saving && <span className="spinner" aria-hidden="true" />}
                            {saving ? 'Saving…' : 'Save changes'}
                        </button>
                        <button className="btn" type="button" onClick={cancel} disabled={saving}>
                            Cancel
                        </button>
                    </div>
                )}
            </form>
        </div>
    );
}
