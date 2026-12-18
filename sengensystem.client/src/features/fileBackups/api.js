import { apiFetch, apiDownload } from '../shell/apiClient';

// Backups of uploaded files: the Academic Head downloads them, then the system removes the files.
export const getFileBackups = () => apiFetch('/api/file-backups');
export const saveBackupSettings = (body) => apiFetch('/api/file-backups/settings', { method: 'PUT', body });
export const prepareBackup = () => apiFetch('/api/file-backups', { method: 'POST' });
export const keepBackupFiles = (id) => apiFetch(`/api/file-backups/${id}/keep`, { method: 'POST' });
export const removeBackupFiles = (id) => apiFetch(`/api/file-backups/${id}/remove-files`, { method: 'POST' });
export const discardBackup = (id) => apiFetch(`/api/file-backups/${id}`, { method: 'DELETE' });
export const findBackedUpFile = (q) => apiFetch(`/api/file-backups/find?q=${encodeURIComponent(q)}`);

/** Downloads the ZIP, then reports the size received: the server removes nothing unless it matches what it sent. */
export async function downloadBackup(id, name) {
    let bytes = 0;
    await apiDownload(`/api/file-backups/${id}/zip`, `${name}.zip`, { timeoutMs: 20 * 60_000, onReceived: size => { bytes = size; } });
    return apiFetch(`/api/file-backups/${id}/confirm`, { method: 'POST', body: { bytes } });
}
