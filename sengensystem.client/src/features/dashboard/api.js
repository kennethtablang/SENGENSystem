import { apiFetch } from '../shell/apiClient';

// FR-DASH-01/02: live metrics scoped to the active (or selected) semester.
export function getDashboardMetrics(semesterId) {
    const qs = semesterId ? `?semesterId=${encodeURIComponent(semesterId)}` : '';
    return apiFetch(`/api/dashboard/metrics${qs}`);
}

// The OJT and clearance row: cards chosen by the server for the signed-in role.
export const getSubsystemCards = () => apiFetch('/api/dashboard/subsystems');

// FR-DASH-03: how each schedule row came to be + the constraints behind it.
export function getSchedulingTransparency(semesterId) {
    const qs = semesterId ? `?semesterId=${encodeURIComponent(semesterId)}` : '';
    return apiFetch(`/api/dashboard/scheduling-transparency${qs}`);
}
