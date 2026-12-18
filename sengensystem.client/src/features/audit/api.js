import { apiDownload, apiFetch } from '../shell/apiClient';
import { pageParams } from '../shell/useServerTable';

// FR-AUD-01: the School Admin reads the accountability log (newest first).
function auditParams({ action, from, to, ...page } = {}) {
    const params = pageParams(page);
    if (action && action !== 'All') params.set('action', action);
    if (from) params.set('from', from);
    if (to) params.set('to', to);
    return params;
}

// What is on screen, every page of it, as a workbook.
export const exportAuditTrail = ({ action, from, to, search }) =>
    apiDownload(`/api/audit/export?${auditParams({ action, from, to, search })}`, 'audit-trail.xlsx');

export function getAuditTrail(query) {
    const params = auditParams(query);
    const qs = params.toString() ? `?${params}` : '';
    return apiFetch(`/api/audit${qs}`);
}
