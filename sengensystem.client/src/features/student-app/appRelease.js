import { useEffect, useState } from 'react';
import { apiFetch } from '../shell/apiClient';
import { inStudentApp } from '../shell/studentApp';

/* The published student app releases, read without signing in. Used by the landing page's app
   section and the public /get-app page, so neither needs its own copy of the request. */

export const downloadUrl = (release) => `/api/student-app/releases/${release.build}/download`;

export const sizeLabel = (bytes) => `${(bytes / 1024 / 1024).toFixed(1)} MB`;

/** iPhones and iPads, including iPads that report themselves as a Mac. The app is Android only. */
export function isAppleMobile() {
    if (typeof navigator === 'undefined') return false;
    return /iPhone|iPad|iPod/i.test(navigator.userAgent)
        || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
}

/** A phone or tablet browser on Android, where the download installs straight away. */
export function isAndroidBrowser() {
    if (typeof navigator === 'undefined') return false;
    return /Android/i.test(navigator.userAgent) && !inStudentApp();
}

/** Whether to point this visitor to the app at all: not inside the app, not on an iPhone. */
export const offerApp = () => !inStudentApp() && !isAppleMobile();

/**
 * { status: 'loading' | 'ready' | 'none' | 'error', latest, releases }.
 * 'none' means no release has been published yet, so pages say so instead of offering a download.
 */
export function useAppRelease() {
    const [state, setState] = useState({ status: 'loading', latest: null, releases: [] });

    useEffect(() => {
        let active = true;
        apiFetch('/api/student-app/releases', { auth: false })
            .then(data => {
                if (!active) return;
                setState({
                    status: data?.latest ? 'ready' : 'none',
                    latest: data?.latest ?? null,
                    releases: data?.releases ?? []
                });
            })
            .catch(() => { if (active) setState({ status: 'error', latest: null, releases: [] }); });
        return () => { active = false; };
    }, []);

    return state;
}
