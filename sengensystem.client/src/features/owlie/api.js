import { apiFetch } from '../shell/apiClient';

/* Owlie AI (FR-HELP-01). The conversation lives in this tab only; the server keeps none of it. */

export const owlieStatus = () => apiFetch('/api/owlie/status');

export const askOwlie = (messages, page, signal) =>
    apiFetch('/api/owlie/chat', { method: 'POST', body: { messages, page }, signal });

// The Super Admin's switch, on the Settings page.
export const owlieSettings = () => apiFetch('/api/parameters/owlie');

export const saveOwlieSettings = enabled =>
    apiFetch('/api/parameters/owlie', { method: 'PUT', body: { enabled } });

/* Tells the Owlie button to look again after the Super Admin flips the switch. */
export const OWLIE_CHANGED = 'sengen:owlie';
