import { apiFetch, apiDownload } from '../shell/apiClient';
import { pageParams } from '../shell/useServerTable';
import { compressImage, DOCUMENT } from '../shell/compressImage';

// Student Clearance subsystem.

// ---- student
const withType = (url, type) => (type ? `${url}?type=${type}` : url);
export const getMyClearance = (period) => apiFetch(`/api/clearance/me${period ? `?period=${period}` : ''}`);
/** `earlierPeriod` is for a clearance of a past term, requested late. */
export const requestClearance = (type, earlierPeriod) => apiFetch(
    earlierPeriod ? `/api/clearance/me/request?earlierPeriod=${earlierPeriod}` : withType('/api/clearance/me/request', type), { method: 'POST' });
export const requestSigning = (itemId) => apiFetch(`/api/clearance/me/items/${itemId}/request-signing`, { method: 'POST' });
export async function uploadProof(deficiencyId, file, note) {
    const form = new FormData();
    form.append('file', await compressImage(file, DOCUMENT));
    if (note) form.append('note', note);
    return apiFetch(`/api/clearance/me/deficiencies/${deficiencyId}/proof`, { method: 'POST', body: form });
}
export const downloadCertificate = (id, ref) => apiDownload(`/api/clearance/certificates/${id}/pdf`, `${ref || 'clearance'}.pdf`);

// ---- Academic Head: requests
export const listClearanceRequests = (status) =>
    apiFetch(`/api/clearance/requests${status ? `?status=${encodeURIComponent(status)}` : ''}`);
export const decideClearances = (clearanceIds, action, remark) =>
    apiFetch('/api/clearance/requests/decide', { method: 'POST', body: { clearanceIds, action, remark } });

export const listClearanceHolds = ({ view, ...page }) => {
    const params = pageParams(page);
    params.set('view', view);
    return apiFetch(`/api/clearance/holds?${params}`);
};
export const allowEnrollment = (registrationIds, reason) =>
    apiFetch('/api/clearance/holds/allow', { method: 'POST', body: { registrationIds, reason } });
export const withdrawEnrollment = (id) => apiFetch(`/api/clearance/holds/${id}/withdraw`, { method: 'POST' });

// ---- signatories
export const myOffices = () => apiFetch('/api/clearance/staff/offices');
export const getQueue = (officeId) => apiFetch(`/api/clearance/staff/queue?officeId=${officeId}`);
export const openNext = (officeId) => apiFetch(`/api/clearance/staff/queue/${officeId}/open-next`, { method: 'POST' });
export const getSigning = (id) => apiFetch(`/api/clearance/staff/signing/${id}`);
export const openSigning = (id) => apiFetch(`/api/clearance/staff/signing/${id}/open`, { method: 'POST' });
export const releaseSigning = (id) => apiFetch(`/api/clearance/staff/signing/${id}/release`, { method: 'POST' });
export const signRequest = (id) => apiFetch(`/api/clearance/staff/signing/${id}/sign`, { method: 'POST' });
export const holdRequest = (id, message, dueDate) =>
    apiFetch(`/api/clearance/staff/signing/${id}/hold`, { method: 'POST', body: { message, dueDate: dueDate || null } });
export const bulkSign = (requestIds) => apiFetch('/api/clearance/staff/signing/bulk-sign', { method: 'POST', body: { requestIds } });
export const fullyClear = (id) => apiFetch(`/api/clearance/staff/signing/${id}/fully-cleared`, { method: 'POST', body: { confirm: true } });
export const searchStudents = (q) => apiFetch(`/api/clearance/staff/students?q=${encodeURIComponent(q)}`);
export const listDeficiencies = (officeId, status) =>
    apiFetch(`/api/clearance/staff/deficiencies?officeId=${officeId}${status ? `&status=${status}` : ''}`);
export const postDeficiency = (body) => apiFetch('/api/clearance/staff/deficiencies', { method: 'POST', body });
export const downloadImportTemplate = () =>
    apiDownload('/api/clearance/staff/deficiencies/import-template', 'deficiency-import-template.xlsx');
export function importDeficiencies(officeId, file, preview) {
    const form = new FormData();
    form.append('officeId', officeId);
    form.append('file', file);
    form.append('preview', preview ? 'true' : 'false');
    return apiFetch('/api/clearance/staff/deficiencies/import', { method: 'POST', body: form });
}
export const acceptProof = (id) => apiFetch(`/api/clearance/staff/deficiencies/${id}/accept`, { method: 'POST' });
export const returnProof = (id, remarks) => apiFetch(`/api/clearance/staff/deficiencies/${id}/return`, { method: 'POST', body: { remarks } });
export const settleDeficiency = (id, remarks) => apiFetch(`/api/clearance/staff/deficiencies/${id}/settle`, { method: 'POST', body: { remarks } });
export const recordPromissoryNote = (id, amount, dueDate) =>
    apiFetch(`/api/clearance/staff/deficiencies/${id}/promissory-note`, { method: 'POST', body: { amount, dueDate } });
export const listTemplates = (officeId) => apiFetch(`/api/clearance/staff/templates?officeId=${officeId}`);
export const saveTemplate = (body) => apiFetch('/api/clearance/staff/templates', { method: 'POST', body });
export const deleteTemplate = (id) => apiFetch(`/api/clearance/staff/templates/${id}`, { method: 'DELETE' });
function overviewQuery({ semesterId, status, q } = {}) {
    const params = new URLSearchParams();
    if (semesterId) params.set('semesterId', semesterId);
    if (status && status !== 'All') params.set('status', status);
    if (q) params.set('q', q);
    return params.toString() ? `?${params}` : '';
}
export const clearanceOverview = (filters) => apiFetch(`/api/clearance/staff/overview${overviewQuery(filters)}`);
// One student's clearance in full: what is left, each office's step and hold note, every deficiency.
export const clearanceProgress = (clearanceId) => apiFetch(`/api/clearance/staff/overview/${clearanceId}/progress`);
export const exportClearanceOverview = (filters) =>
    apiDownload(`/api/clearance/staff/overview/export${overviewQuery(filters)}`, 'clearance-status.xlsx');
/** A proof file, for openFile. */
export async function proofFile(fileId) {
    const response = await apiFetch(`/api/clearance/staff/files/${fileId}`, { raw: true });
    return response.blob();
}

// ---- School Admin
export const waiveItem = (itemId, reason) => apiFetch(`/api/clearance/admin/items/${itemId}/waive`, { method: 'POST', body: { reason } });
export const reverseItem = (itemId, reason) => apiFetch(`/api/clearance/admin/items/${itemId}/reverse`, { method: 'POST', body: { reason } });
export const revokeCertificate = (id, reason) => apiFetch(`/api/clearance/admin/certificates/${id}/revoke`, { method: 'POST', body: { reason } });
export const getClearanceSetup = () => apiFetch('/api/clearance/setup');
export const createOffice = (body) => apiFetch('/api/clearance/setup/offices', { method: 'POST', body });
export const updateOffice = (id, body) => apiFetch(`/api/clearance/setup/offices/${id}`, { method: 'PUT', body });
export const addSignatory = (body) => apiFetch('/api/clearance/setup/signatories', { method: 'POST', body });
export const removeSignatory = (id) => apiFetch(`/api/clearance/setup/signatories/${id}`, { method: 'DELETE' });
export const createClearanceType = (body) => apiFetch('/api/clearance/setup/types', { method: 'POST', body });
export const updateClearanceType = (id, body) => apiFetch(`/api/clearance/setup/types/${id}`, { method: 'PUT', body });
export const savePeriod = (body) => apiFetch('/api/clearance/setup/period', { method: 'PUT', body });

// ---- public
export const verifyCertificate = (ref) => apiFetch(`/api/clearance/verify/${encodeURIComponent(ref)}`, { auth: false });
