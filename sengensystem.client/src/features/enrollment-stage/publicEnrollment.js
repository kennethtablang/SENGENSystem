import { useEffect, useState } from 'react';
import { apiFetch } from '../shell/apiClient';

/* The live enrollment facts anyone may see (GET /api/public/enrollment): the current term and its
   stage, whether registration and term activation are taking requests, and the Registrar's
   requirement catalog. Read by the landing page and by the two public forms, which warn before a
   student fills one in while it is closed. One request per page load; the server lets the browser
   keep the answer for a minute. */

let pending = null;
let loadedAt = 0;

/* Shared by every page for a minute, so going from the landing page to a form doesn't ask again. */
function load() {
    if (!pending || Date.now() - loadedAt > 60_000) {
        loadedAt = Date.now();
        pending = apiFetch('/api/public/enrollment', { auth: false }).catch(err => {
            pending = null; // let the next page try again
            throw err;
        });
    }
    return pending;
}

/** { status: 'loading' | 'ready' | 'error', data } */
export function usePublicEnrollment() {
    const [state, setState] = useState({ status: 'loading', data: null });
    useEffect(() => {
        let active = true;
        load()
            .then(data => { if (active) setState({ status: 'ready', data }); })
            .catch(() => { if (active) setState({ status: 'error', data: null }); });
        return () => { active = false; };
    }, []);
    return state;
}

/** The one sentence that says what students can do right now, or null with no term set up. */
export function openNowSentence(data) {
    if (!data?.term) return null;
    const reg = data.registration.open, act = data.termActivation.open;
    if (reg && act) return 'New students can register and returning students can activate their term.';
    if (reg) return 'New students can register now. Term activation for returning students isn’t open yet.';
    if (act) return `Returning students can activate their term now. ${data.registration.reason ?? ''}`.trim();
    return data.registration.reason;
}
