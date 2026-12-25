import { apiFetch, apiDownload } from '../shell/apiClient';
import { saveBlob, filenameFromDisposition } from '../shell/download';
import { compressImage, PHOTO, DOCUMENT } from '../shell/compressImage';

// A 2 x 2 inch picture needs no more than this to print sharply.
const RESUME_PHOTO = { longestSide: 900, quality: 0.88 };

// OJT Monitoring subsystem — the OJT student's side (/api/ojt/me) and the Academic Head's (/api/ojt/admin).

// ---- student
export const getMyOjt = () => apiFetch('/api/ojt/me');
export const saveEstablishment = (body) => apiFetch('/api/ojt/me/establishment', { method: 'PUT', body });
export const saveMyDutySchedule = (days) => apiFetch('/api/ojt/me/duty-schedule', { method: 'PUT', body: { days } });
export const timeIn = () => apiFetch('/api/ojt/me/time-in', { method: 'POST' });
export const timeOut = () => apiFetch('/api/ojt/me/time-out', { method: 'POST' });
export const undoTime = () => apiFetch('/api/ojt/me/time/undo', { method: 'POST' });
export const correctPunch = (id, body) => apiFetch(`/api/ojt/me/punches/${id}/correct`, { method: 'POST', body });
export const removePunch = (id, reason) => apiFetch(`/api/ojt/me/punches/${id}/remove`, { method: 'POST', body: { reason } });
export const manualTime = (body) => apiFetch('/api/ojt/me/manual-time', { method: 'POST', body });
export const getMyDay = (id) => apiFetch(`/api/ojt/me/days/${id}`);
export const saveJournal = (id, body) => apiFetch(`/api/ojt/me/days/${id}/journal`, { method: 'PUT', body });
export const submitDay = (id) => apiFetch(`/api/ojt/me/days/${id}/submit`, { method: 'POST' });
export async function addJournalImage(dayId, file, caption, confirmAllowed) {
    const form = new FormData();
    form.append('file', await compressImage(file, PHOTO));
    form.append('caption', caption || '');
    form.append('confirmAllowed', confirmAllowed ? 'true' : 'false');
    return apiFetch(`/api/ojt/me/days/${dayId}/images`, { method: 'POST', body: form });
}
export const deleteJournalImage = (id) => apiFetch(`/api/ojt/me/images/${id}`, { method: 'DELETE' });
export async function uploadOjtDocument(type, file, coverMonth) {
    const form = new FormData();
    form.append('type', type);
    form.append('file', await compressImage(file, DOCUMENT));
    if (coverMonth) form.append('coverMonth', coverMonth);
    return apiFetch('/api/ojt/me/documents', { method: 'POST', body: form });
}
/* A signed MOA: one PDF, or a photo of each page in order (the server joins them). */
async function moaForm(files, signedOn) {
    const form = new FormData();
    if (signedOn) form.append('signedOn', signedOn);
    for (const file of files) form.append('files', await compressImage(file, DOCUMENT));
    return form;
}
export const uploadMyAgencyTerms = async (files) =>
    apiFetch('/api/ojt/me/moa/terms', { method: 'POST', body: await moaForm(files) });
export const recordAgencyTerms = async (id, files) =>
    apiFetch(`/api/ojt/admin/placements/${id}/moa/agency/terms`, { method: 'POST', body: await moaForm(files) });
export const acceptAgencyTerms = (id) => apiFetch(`/api/ojt/admin/placements/${id}/moa/agency/terms/accept`, { method: 'POST' });
export const uploadMyAgencyMoa = async (files, signedOn) =>
    apiFetch('/api/ojt/me/moa', { method: 'POST', body: await moaForm(files, signedOn) });
export async function recordAgencyMoa(id, files, signedOn, termsAccepted) {
    const form = await moaForm(files, signedOn);
    form.append('termsAccepted', termsAccepted ? 'true' : 'false');
    return apiFetch(`/api/ojt/admin/placements/${id}/moa/agency`, { method: 'POST', body: form });
}
export const acceptAgencyMoa = (id, signedOn) => apiFetch(`/api/ojt/admin/placements/${id}/moa/agency/accept`, { method: 'POST', body: { signedOn } });
export const returnAgencyMoa = (id, remarks) => apiFetch(`/api/ojt/admin/placements/${id}/moa/agency/return`, { method: 'POST', body: { remarks } });
export const requestTermination = (reason) => apiFetch('/api/ojt/me/termination-request', { method: 'POST', body: { reason } });
export const getResume = () => apiFetch('/api/ojt/me/resume');
export const saveResume = (body) => apiFetch('/api/ojt/me/resume', { method: 'PUT', body });
export async function saveResumePhoto(file) {
    const form = new FormData();
    form.append('file', await compressImage(file, RESUME_PHOTO));
    return apiFetch('/api/ojt/me/resume/photo', { method: 'POST', body: form });
}
export const deleteResumePhoto = () => apiFetch('/api/ojt/me/resume/photo', { method: 'DELETE' });
export const downloadMyConsent = () => apiDownload('/api/ojt/me/consent/pdf', 'parent-consent.pdf');
export const downloadResume = () => apiDownload('/api/ojt/me/resume/pdf', 'resume.pdf');
export const downloadDtr = (month) => apiDownload(`/api/ojt/me/dtr/pdf?month=${encodeURIComponent(month)}`, `dtr-${month}.pdf`);

// ---- Academic Head
export const saveDutySchedule = (placementId, days) => apiFetch(`/api/ojt/admin/placements/${placementId}/duty-schedule`, { method: 'PUT', body: { days } });
export const getOjtSetup = () => apiFetch('/api/ojt/admin/setup');
export const getCoordinators = () => apiFetch('/api/ojt/admin/coordinators');
export const saveCoordinator = (userId, programs) => apiFetch(`/api/ojt/admin/coordinators/${userId}`, { method: 'PUT', body: { programs } });
export const getPaperDetails = () => apiFetch('/api/ojt/admin/papers');
export const savePaperDetails = (body) => apiFetch('/api/ojt/admin/papers', { method: 'PUT', body });
export const downloadEndorsement = (placementId) => apiDownload(`/api/ojt/admin/placements/${placementId}/endorsement/pdf`, 'endorsement.pdf');
export const downloadConsent = (ojtId) => apiDownload(`/api/ojt/admin/students/${ojtId}/consent/pdf`, 'parent-consent.pdf');
export const downloadStudentResume = (ojtId) => apiDownload(`/api/ojt/admin/students/${ojtId}/resume/pdf`, 'resume.pdf');
export const getMoaTemplate = () => apiFetch('/api/ojt/admin/templates/moa');
export const saveMoaTemplate = (text) => apiFetch('/api/ojt/admin/templates/moa', { method: 'PUT', body: { text } });
/** The wording as a sample MOA PDF, returned to be shown in the preview dialog before any download. */
export async function previewMoaTemplate(text) {
    const response = await apiFetch('/api/ojt/admin/templates/moa/preview', { method: 'POST', body: { text }, raw: true });
    return response.blob();
}
export const saveRequirement = (program, body) => apiFetch(`/api/ojt/admin/requirements/${program}`, { method: 'PUT', body });
export const flagSubject = (id, isInternship) => apiFetch(`/api/ojt/admin/subjects/${id}`, { method: 'PUT', body: { isInternship } });
export function listOjtStudents({ program, block, status, semesterId } = {}) {
    const params = new URLSearchParams();
    if (program && program !== 'All') params.set('program', program);
    if (block && block !== 'All') params.set('block', block);
    if (status && status !== 'All') params.set('status', status);
    if (semesterId) params.set('semesterId', semesterId);
    const qs = params.toString() ? `?${params}` : '';
    return apiFetch(`/api/ojt/admin/students${qs}`);
}
export const getAttendance = (date) => apiFetch(`/api/ojt/admin/attendance?date=${encodeURIComponent(date)}`);
export const getOjtStudent = (id) => apiFetch(`/api/ojt/admin/students/${id}`);
export const getOjtDay = (id) => apiFetch(`/api/ojt/admin/days/${id}`);
export const reviewDays = (dayIds, action, remarks) => apiFetch('/api/ojt/admin/days/review', { method: 'POST', body: { dayIds, action, remarks } });
export const reopenDay = (id, reason) => apiFetch(`/api/ojt/admin/days/${id}/reopen`, { method: 'POST', body: { reason } });
export const decideEstablishment = (id, action, remarks) =>
    apiFetch(`/api/ojt/admin/placements/${id}/establishment`, { method: 'POST', body: { action, remarks } });
/* Generating is a POST that answers with the PDF, so it cannot go through apiDownload (GET only). */
export async function generateMoa(id) {
    const response = await apiFetch(`/api/ojt/admin/placements/${id}/moa/generate`, { method: 'POST', raw: true });
    const name = filenameFromDisposition(response.headers.get('Content-Disposition'), 'moa.pdf');
    saveBlob(await response.blob(), name);
    return name;
}
export const downloadMoa = (id, moaNo) => apiDownload(`/api/ojt/admin/placements/${id}/moa/pdf`, `${moaNo || 'moa'}.pdf`);
export const moaReleased = (id) => apiFetch(`/api/ojt/admin/placements/${id}/moa/released`, { method: 'POST' });
export const moaSigned = (id, signedOn) => apiFetch(`/api/ojt/admin/placements/${id}/moa/signed`, { method: 'POST', body: { signedOn } });
export const moaScan = async (id, files) =>
    apiFetch(`/api/ojt/admin/placements/${id}/moa/scan`, { method: 'POST', body: await moaForm(files) });
export const moaCancel = (id, remarks) => apiFetch(`/api/ojt/admin/placements/${id}/moa/cancel`, { method: 'POST', body: { remarks } });
export const markReady = (id, startDate) => apiFetch(`/api/ojt/admin/placements/${id}/ready`, { method: 'POST', body: { startDate } });
export async function terminatePlacement(id, { reason, details, lastDutyDate, file }) {
    const form = new FormData();
    form.append('reason', reason);
    form.append('details', details);
    if (lastDutyDate) form.append('lastDutyDate', lastDutyDate);
    if (file) form.append('file', await compressImage(file, DOCUMENT));
    return apiFetch(`/api/ojt/admin/placements/${id}/terminate`, { method: 'POST', body: form });
}
export const declineTermination = (id, remarks) =>
    apiFetch(`/api/ojt/admin/placements/${id}/termination-request/decline`, { method: 'POST', body: { remarks } });
export const completeOjt = (id, finalGrade) => apiFetch(`/api/ojt/admin/students/${id}/complete`, { method: 'POST', body: { finalGrade } });
export const downloadOjtReport = (semesterId) => apiDownload(`/api/ojt/admin/report${semesterId ? `?semesterId=${semesterId}` : ''}`, 'ojt-report.xlsx');
export const downloadJournal = (id) => apiDownload(`/api/ojt/admin/students/${id}/journal/pdf`, 'journal.pdf');

/* OJT files sit behind the bearer token, so an <img src> cannot fetch them directly; this pulls the
   bytes and hands back an object URL. The caller revokes it. */
export const ojtFileUrl = async (fileId) => URL.createObjectURL(await ojtFile(fileId));

/** The file itself, for openFile. */
export async function ojtFile(fileId) {
    const response = await apiFetch(`/api/ojt/files/${fileId}`, { raw: true });
    return response.blob();
}

// Quick notes for OJT reviewers (Academic Head and OJT Coordinators)
export const listOjtNotes = () => apiFetch('/api/ojt/admin/notes');
export const saveOjtNote = (body) => apiFetch('/api/ojt/admin/notes', { method: 'POST', body });
export const deleteOjtNote = (id) => apiFetch(`/api/ojt/admin/notes/${id}`, { method: 'DELETE' });
