import { apiFetch, apiDownload } from '../shell/apiClient';
import { pageParams } from '../shell/useServerTable';

/* Every call goes through the shared client — see academic/api.js for the reasoning. The three
   public endpoints below pass `auth: false`: the SIS and term-activation forms are used by people
   with no account at all, and sending an empty bearer header would be meaningless at best. */

// ---- Public (no account) ----

// FR-SIS-01: a new student / transferee self-submits the digital SIS.
export function registerStudent(data) {
    return apiFetch('/api/registration', { method: 'POST', body: data, auth: false });
}

// Step one: identify the returning student (student number + last name) and get back the year
// level and term they are about to activate into, so they check before anything is filed.
export function lookupTermActivation(data) {
    return apiFetch('/api/registration/term-activation/lookup', {
        method: 'POST', body: data, auth: false
    });
}

// Step two: finalize. Carries the confirmed year level and the term id from the lookup — the
// server refuses the request if that term is no longer the active one.
export function requestTermActivation(data) {
    return apiFetch('/api/registration/term-activation', {
        method: 'POST', body: data, auth: false
    });
}

// ---- Term activation control (Registrar / Academic Head / admins) ----

// The institution-wide switch for the public self-service activation form.
export function getTermActivationControl() {
    return apiFetch('/api/registration/term-activation/control');
}

export function setTermActivationControl(open) {
    return apiFetch('/api/registration/term-activation/control', {
        method: 'PUT', body: { open }
    });
}

// ---- Admission Officer ----

/* `forBulk` adds why a request cannot be approved together with others (`bulkBlock`). */
export function listTermActivations({ status, forBulk, ...page } = {}) {
    const params = pageParams(page);
    if (status) params.set('status', status);
    if (forBulk) params.set('forBulk', 'true');
    const qs = params.toString() ? `?${params}` : '';
    return apiFetch(`/api/registration/term-activation${qs}`);
}

export function validateTermActivation(id, data) {
    return apiFetch(`/api/registration/term-activation/${id}/validate`, {
        method: 'POST', body: data
    });
}

export function bulkApproveTermActivations(activationIds) {
    return apiFetch('/api/registration/term-activation/bulk-approve', { method: 'POST', body: { activationIds } });
}

// FR-SIS-21: the records system's list. With `preview` nothing is recorded.
export function importStudentNumbers(file, preview) {
    const form = new FormData();
    form.append('file', file);
    form.append('preview', preview ? 'true' : 'false');
    return apiFetch('/api/registration/student-number/import', { method: 'POST', body: form });
}

export function downloadStudentNumberTemplate() {
    return apiDownload('/api/registration/student-number/template', 'sengen-student-numbers-template.xlsx');
}

// Admission Officer records the official student number (issued by a separate system).
// `status` chooses the view: 'pending' (still to number, the default), 'numbered', or 'all'.
export function listAssignableRegistrations({ status, ...page } = {}) {
    const params = pageParams(page);
    if (status) params.set('status', status);
    const qs = params.toString() ? `?${params}` : '';
    return apiFetch(`/api/registration/student-number${qs}`);
}

export function assignStudentNumber(id, studentNumber) {
    return apiFetch(`/api/registration/${id}/student-number`, {
        method: 'POST', body: { studentNumber }
    });
}

// ---- Registrar ----

/* Paged, filtered, and sorted by the server (see useServerTable). Spread the hook's `query` in:
   listRegistrations({ status, ...table.query }). */
export function listRegistrations({ status, ...page } = {}) {
    const params = pageParams(page);
    if (status && status !== 'All') params.set('status', status);
    const qs = params.toString() ? `?${params}` : '';
    return apiFetch(`/api/registration${qs}`);
}

export function bulkConfirmRegistrations(registrationIds) {
    return apiFetch('/api/registration/bulk-confirm', { method: 'POST', body: { registrationIds } });
}

export function getRegistration(id) {
    return apiFetch(`/api/registration/${id}`);
}

export function updateRegistration(id, data) {
    return apiFetch(`/api/registration/${id}`, { method: 'PUT', body: data });
}

// ---- Student (own record) ----

// F-04: the signed-in student's own SIS, with whether it is still open to their corrections.
export function getMyRegistration() {
    return apiFetch('/api/registration/mine');
}

// F-04: only the fields passed change; refused once the Registrar has confirmed the record.
export function updateMyRegistration(patch) {
    return apiFetch('/api/registration/mine', { method: 'PUT', body: patch });
}

// ---- FR-SIS-22: shift to another course (Registrar) ----

// The choices, and what shifting to `program` from `semesterId` would carry over or what stops it.
export function previewShift(id, program, semesterId) {
    const query = new URLSearchParams();
    if (program) query.set('program', program);
    if (semesterId) query.set('semesterId', semesterId);
    return apiFetch(`/api/registration/${id}/shift?${query}`);
}

export function shiftProgram(id, data) {
    return apiFetch(`/api/registration/${id}/shift`, { method: 'POST', body: data });
}
