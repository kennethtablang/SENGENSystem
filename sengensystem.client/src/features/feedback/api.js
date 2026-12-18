import { apiFetch } from '../shell/apiClient';
import { getToken } from '../shell/token';
import { pageParams } from '../shell/useServerTable';

// Bug reports and feedback: the reporter's side and the admins' triage side.

/** Sends a report. `screenshot` is an optional Blob (already downscaled by the page). */
export function submitFeedback({ kind, title, description, severity, pagePath, browserInfo, screenshot }) {
    const form = new FormData();
    form.append('kind', kind);
    form.append('title', title);
    form.append('description', description);
    if (severity) form.append('severity', severity);
    if (pagePath) form.append('pagePath', pagePath);
    if (browserInfo) form.append('browserInfo', browserInfo);
    if (screenshot) form.append('screenshot', screenshot, 'screenshot.jpg');
    return apiFetch('/api/feedback', { method: 'POST', body: form });
}

export function listMyFeedback() {
    return apiFetch('/api/feedback/mine');
}

/* Screenshots sit behind the bearer token, so an <img src> cannot fetch them directly; this pulls
   the bytes and hands back an object URL. The caller revokes it. */
export async function fetchScreenshot(id) {
    const response = await fetch(`/api/feedback/${id}/screenshot`, {
        headers: { Authorization: `Bearer ${getToken()}` }
    });
    if (!response.ok) return null;
    return response.blob();
}

export async function fetchScreenshotUrl(id) {
    const blob = await fetchScreenshot(id);
    return blob && URL.createObjectURL(blob);
}

export function listFeedback({ status, kind, ...page } = {}) {
    const params = pageParams(page);
    if (status && status !== 'All') params.set('status', status);
    if (kind && kind !== 'All') params.set('kind', kind);
    const qs = params.toString() ? `?${params}` : '';
    return apiFetch(`/api/admin/feedback${qs}`);
}

export function getFeedback(id) {
    return apiFetch(`/api/admin/feedback/${id}`);
}

export function updateFeedback(id, body) {
    return apiFetch(`/api/admin/feedback/${id}`, { method: 'PUT', body });
}
