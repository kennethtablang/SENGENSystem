import { useEffect, useRef } from 'react';
import { useNavigate } from 'react-router-dom';
import { confirmAction } from './confirm';

/* Keeps typed work from being lost by a stray click, Escape or reload. */

function askToLeave() {
    return confirmAction({
        title: 'Leave without saving?',
        message: 'What you entered here is not saved yet.',
        confirmLabel: 'Leave without saving',
        cancelLabel: 'Keep editing',
        danger: true
    });
}

// The browser shows its own words for this one.
function warnBeforeUnload(event) {
    event.preventDefault();
}

/* For a dialog. Returns:
     close     use it for the ×, Escape and any plain "Close" button; it asks first when something was
               entered. A "Cancel" button may call onClose directly: that is already a clear answer.
     overlay   spread on the dark background. It closes only when the press began there too, so
               selecting text and letting go outside the box does not count as a click outside.
     onInput   put it on the dialog box; it notices typing, ticking and choosing a file.

   Pass `changed` (true or false) when the dialog knows better, such as one that stays open after it
   saves. A search box never counts. */
export function useGuardedClose(onClose, { enabled = true, changed } = {}) {
    const entered = useRef(false);
    const asking = useRef(false);
    const pressedOutside = useRef(false);
    const explicit = useRef(changed);
    useEffect(() => { explicit.current = changed; }, [changed]);

    useEffect(() => {
        const onUnload = event => { if (explicit.current ?? entered.current) warnBeforeUnload(event); };
        window.addEventListener('beforeunload', onUnload);
        return () => window.removeEventListener('beforeunload', onUnload);
    }, []);

    async function close() {
        if (!enabled || asking.current) return;
        if (changed ?? entered.current) {
            asking.current = true;
            const leave = await askToLeave();
            asking.current = false;
            if (!leave) return;
        }
        onClose();
    }

    return {
        close,
        overlay: {
            onPointerDown: e => { pressedOutside.current = e.target === e.currentTarget; },
            onClick: e => { if (e.target === e.currentTarget && pressedOutside.current) close(); }
        },
        onInput: e => { if (e.target.type !== 'search') entered.current = true; }
    };
}

/* For a page with a form: asks before a link inside SEN-GEN, a reload or closing the tab. The browser's
   Back button is not covered; the router this app uses cannot stop it. */
export function useUnsavedWarning(changed) {
    const navigate = useNavigate();

    useEffect(() => {
        if (!changed) return undefined;

        async function onClick(event) {
            if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
            const link = event.target.closest?.('a[href]');
            if (!link || link.target === '_blank' || link.hasAttribute('download') || link.origin !== window.location.origin) return;
            if (link.pathname === window.location.pathname) return;
            event.preventDefault();
            event.stopPropagation();
            if (await askToLeave()) navigate(link.pathname + link.search + link.hash);
        }

        window.addEventListener('beforeunload', warnBeforeUnload);
        document.addEventListener('click', onClick, true); // before the router sees it
        return () => {
            window.removeEventListener('beforeunload', warnBeforeUnload);
            document.removeEventListener('click', onClick, true);
        };
    }, [changed, navigate]);
}
