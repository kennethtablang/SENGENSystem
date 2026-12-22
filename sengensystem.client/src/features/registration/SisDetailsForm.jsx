import { useState } from 'react';
import AddressPicker from './AddressPicker';
import {
    civilStatusOptions, genderOptions, lastSchoolLevelOptions, yearGradeOptions, termOptions,
    guardianRelationshipOptions, programOptions, studentTypeOptions
} from './options';

/* The editable details of a Student Information Sheet, laid out in the same sections as the
   public form. Used by the student on My SIS and by the Registrar or Admission Officer on the
   registration drawer; the server applies one rule set to both (SisDetails.cs).

   The email, program and student type are the Registrar's to change (FR-SIS-17, REG-01): they are
   shown only with showEmail. */

const REQUIRED = new Set([
    'lastName', 'firstName', 'dateOfBirth', 'birthplace', 'citizenship', 'civilStatus', 'gender',
    'mobileNumber', 'lastSchoolLevel', 'schoolName', 'yearGradeLastAttended', 'lastTerm',
    'guardianRelationship', 'guardianName', 'guardianMobile', 'email', 'program', 'studentType'
]);

export default function SisDetailsForm({ form, setForm, err, idPrefix = 'sis', showEmail = false }) {
    // The PSGC picker is a cascade that starts empty, so the saved address is shown as text and
    // the picker opens only when someone chooses to change it. Remount (key) to close it again.
    const [editingAddress, setEditingAddress] = useState(false);

    // SIS text is stored in CAPS (FR-SIS-07): uppercase as typed, like the public form. Dates and
    // <select> values (enum codes) are left as they are.
    const set = (field) => (e) => {
        const v = e.target.tagName === 'INPUT' && e.target.type !== 'date' ? e.target.value.toUpperCase() : e.target.value;
        setForm(prev => ({ ...prev, [field]: v }));
    };

    const id = (name) => `${idPrefix}-${name}`;
    const label = (name, text) => <label htmlFor={id(name)}>{text}{REQUIRED.has(name) && ' *'}</label>;
    const error = (name) => err(name) && <p className="field-error">{err(name)}</p>;

    const text = (name, caption, type = 'text') => (
        <div className="field" key={name}>
            {label(name, caption)}
            <input id={id(name)} type={type} value={form[name]} onChange={set(name)} />
            {error(name)}
        </div>
    );
    const select = (name, caption, options) => (
        <div className="field" key={name}>
            {label(name, caption)}
            <select id={id(name)} value={form[name]} onChange={set(name)}>
                {!options.some(o => o.value === form[name]) && <option value="" disabled>Select…</option>}
                {options.map(o => <option key={o.value} value={o.value}>{o.label.toUpperCase()}</option>)}
            </select>
            {error(name)}
        </div>
    );

    const address = [form.addressLine, form.barangay, form.cityMunicipality, form.province, form.zipCode]
        .filter(Boolean).join(', ');

    return (
        <>
            {showEmail && (
                <>
                    <h4 className="reg-detail-title">Admission</h4>
                    <div className="myreg-grid">
                        {select('program', 'Program', programOptions)}
                        {select('studentType', 'Student type', studentTypeOptions)}
                    </div>
                    <p className="reg-when reg-wrap">
                        A new program or type adds the papers it asks for to the checklist, and the student's
                        subjects follow the new program. A program cannot change while the student has
                        classes requested or enlisted; an unfinished credit evaluation is cleared.
                    </p>
                </>
            )}
            <h4 className="reg-detail-title">Personal information</h4>
            <div className="myreg-grid">
                {text('lastName', 'Last name')}
                {text('firstName', 'First name')}
                {text('middleName', 'Middle name')}
                {text('dateOfBirth', 'Date of birth', 'date')}
                {text('birthplace', 'Birthplace')}
                {text('citizenship', 'Citizenship')}
                {select('civilStatus', 'Civil status', civilStatusOptions)}
                {select('gender', 'Gender', genderOptions)}
                {text('mobileNumber', 'Mobile number')}
                {showEmail && text('email', 'Email', 'email')}
            </div>

            <h4 className="reg-detail-title">Permanent address</h4>
            {editingAddress ? (
                <AddressPicker form={form} setForm={setForm} err={err} />
            ) : (
                <p className="myreg-address">
                    {address || '—'}
                    <button type="button" className="btn btn-sm" onClick={() => setEditingAddress(true)}>
                        Change address
                    </button>
                </p>
            )}

            <h4 className="reg-detail-title">Last school attended</h4>
            <div className="myreg-grid">
                {select('lastSchoolLevel', 'Level', lastSchoolLevelOptions)}
                {text('schoolName', 'Name of school')}
                {text('schoolProgram', 'Program / track & strand')}
                {text('schoolYear', 'School year')}
                {select('yearGradeLastAttended', 'Year / grade last attended', yearGradeOptions)}
                {select('lastTerm', 'Term', termOptions)}
            </div>

            <h4 className="reg-detail-title">Parents &amp; guardian</h4>
            <div className="myreg-grid">
                {text('fatherName', "Father's name")}
                {text('fatherMobile', "Father's mobile")}
                {text('motherName', "Mother's name")}
                {text('motherMobile', "Mother's mobile")}
                {select('guardianRelationship', 'Designated guardian', guardianRelationshipOptions)}
                {text('guardianName', 'Name of guardian')}
                {text('guardianMobile', "Guardian's mobile")}
                {text('referredBy', 'Referred by')}
            </div>
        </>
    );
}
