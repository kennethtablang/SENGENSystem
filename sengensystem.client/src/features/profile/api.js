import { apiFetch } from '../shell/apiClient';
import { setToken } from '../shell/token';

/* Every call goes through the shared client — see academic/api.js for the reasoning. */
const authPut = (url, data) => apiFetch(url, { method: 'PUT', body: data });
const authPost = (url, data) => apiFetch(url, { method: 'POST', body: data ?? {} });

export function updateProfile(data) {
    return authPut('/api/profile', data);
}

/* A password change signs out every session opened on the old password — this one included — and
   answers with a fresh token for this session. Storing it here keeps both callers (the profile
   page and the first-login screen) signed in without either having to know. */
export async function changePassword(data) {
    const result = await authPut('/api/profile/password', data);
    if (result?.token) setToken(result.token);
    return result;
}

export function requestEmailChange(data) {
    return authPost('/api/profile/email/request', data);
}

// Two-factor authentication (opt-in email one-time code).
export function startTwoFactor() {
    return authPost('/api/profile/2fa/start');
}

export function enableTwoFactor(code) {
    return authPost('/api/profile/2fa/enable', { code });
}

export function disableTwoFactor(password) {
    return authPost('/api/profile/2fa/disable', { password });
}

// Profile picture. The client sends the already-cropped 512×512 JPEG (see AvatarCropModal).
export function uploadAvatar(blob) {
    const form = new FormData();
    form.append('file', blob, 'avatar.jpg');
    return apiFetch('/api/profile/avatar', { method: 'PUT', body: form });
}

export function removeAvatar() {
    return apiFetch('/api/profile/avatar', { method: 'DELETE' });
}
