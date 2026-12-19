import { apiFetch } from '../shell/apiClient';

// Role access: which functions each role has. School Admin and Super Admin only.
export const getRoleAccess = () => apiFetch('/api/role-access');
export const saveRoleAccess = (changes) => apiFetch('/api/role-access', { method: 'PUT', body: { changes } });
