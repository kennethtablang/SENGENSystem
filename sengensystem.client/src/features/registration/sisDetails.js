/* Field list and change helpers for SisDetailsForm, shared by My SIS and the registration drawer. */

export const DETAIL_KEYS = [
    'lastName', 'firstName', 'middleName', 'dateOfBirth', 'birthplace', 'citizenship', 'civilStatus',
    'gender', 'mobileNumber',
    'addressLine', 'barangay', 'cityMunicipality', 'province', 'zipCode',
    'lastSchoolLevel', 'schoolName', 'schoolProgram', 'schoolYear', 'yearGradeLastAttended', 'lastTerm',
    'fatherName', 'fatherMobile', 'motherName', 'motherMobile',
    'guardianRelationship', 'guardianName', 'guardianMobile', 'referredBy'
];

/* withRegistrarFields: the email, program and student type, which only the Registrar changes. */
export function pickDetails(record, withRegistrarFields = false) {
    const keys = withRegistrarFields ? [...DETAIL_KEYS, 'email', 'program', 'studentType'] : DETAIL_KEYS;
    return Object.fromEntries(keys.map(k => [k, record?.[k] ?? '']));
}

/* The keys whose value differs from what is saved: only these are sent. */
export function changedDetails(form, saved) {
    return Object.keys(form).filter(k => form[k] !== saved[k]);
}
