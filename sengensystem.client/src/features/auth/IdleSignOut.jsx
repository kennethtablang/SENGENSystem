import { useEffect, useRef, useState } from 'react';
import ConfirmDialog from '../shell/ConfirmDialog';
import { apiFetch } from '../shell/apiClient';
import { notifyInfo } from '../shell/notify';
import { readItem, writeItem } from '../shell/storage';
import { LAST_ACTIVE } from './idle';

/* Signs the user out after the minutes set in System parameters without any activity (NFR-09).
   The last activity is shared through storage, so working in one tab keeps the others signed in,
   and closing the browser does not stop the clock. A minute before the end it asks. */

const WARN_MS = 60_000;
const EVENTS = ['pointerdown', 'keydown', 'wheel', 'touchstart', 'scroll'];

export default function IdleSignOut({ onSignOut }) {
    const [minutes, setMinutes] = useState(0);
    const [warning, setWarning] = useState(false);
    const signOut = useRef(onSignOut);
    useEffect(() => { signOut.current = onSignOut; }, [onSignOut]);

    useEffect(() => {
        let active = true;
        apiFetch('/api/auth/idle').then(r => { if (active) setMinutes(r?.minutes ?? 0); }).catch(() => { /* no rule, no sign-out */ });
        return () => { active = false; };
    }, []);

    useEffect(() => {
        if (!minutes) return undefined;
        const limit = minutes * 60_000;
        let written = 0;

        const touch = () => {
            const now = Date.now();
            if (now - written < 5_000) return;
            written = now;
            writeItem(LAST_ACTIVE, String(now));
        };
        // Returns true when time is up.
        const check = () => {
            const left = limit - (Date.now() - Number(readItem(LAST_ACTIVE) || Date.now()));
            if (left <= 0) {
                notifyInfo(`You were signed out after ${minutes} minutes without activity.`);
                signOut.current();
                return true;
            }
            setWarning(left <= WARN_MS);
            return false;
        };
        // Once the question is up, only its button counts: a stray scroll should not answer it.
        const onActivity = () => { if (!check() && limit - (Date.now() - Number(readItem(LAST_ACTIVE) || 0)) > WARN_MS) touch(); };

        if (!readItem(LAST_ACTIVE)) touch();
        else if (check()) return undefined;
        else touch();

        const timer = setInterval(check, 5_000);
        EVENTS.forEach(e => window.addEventListener(e, onActivity, { passive: true, capture: true }));
        document.addEventListener('visibilitychange', check);
        return () => {
            clearInterval(timer);
            EVENTS.forEach(e => window.removeEventListener(e, onActivity, { capture: true }));
            document.removeEventListener('visibilitychange', check);
        };
    }, [minutes]);

    if (!warning) return null;
    return (
        <ConfirmDialog
            title="Are you still there?"
            message="You will be signed out in less than a minute because there has been no activity. Anything not saved will be lost."
            // Staying is the "cancel" side, so Enter, Escape or a click outside keeps the person signed in.
            confirmLabel="Sign out now"
            cancelLabel="Stay signed in"
            onDone={leave => {
                setWarning(false);
                if (leave) onSignOut();
                else writeItem(LAST_ACTIVE, String(Date.now()));
            }}
        />
    );
}
