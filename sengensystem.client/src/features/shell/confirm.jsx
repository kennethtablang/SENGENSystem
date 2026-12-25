import { createRoot } from 'react-dom/client';
import ConfirmDialog from './ConfirmDialog';
import { confirmsDeletes } from '../settings/prefs';

// Styled, promise-based replacement for window.confirm — the second thought before
// anything destructive (deletes) or session-ending (sign out) happens:
//
//   if (!(await confirmAction({ title: 'Delete room?', message: '…', danger: true }))) return;
//
// Renders into its own root on document.body, resolves true/false, and cleans up after
// itself, so call sites need no modal state or extra JSX.
//
// The dialog itself lives in ConfirmDialog.jsx: a module that exports both components and plain
// functions breaks Fast Refresh, so this file exports only the two helpers below.

export function confirmAction(options) {
    return ask(options);
}

/* The same box with a place to write, for a decision that takes a reason. Resolves to the text (empty
   when nothing was written), or to null when the person cancels:

     const reason = await askText({ title: 'Reject?', label: 'Reason (optional)', danger: true });
     if (reason === null) return;

   `suggestions` ([{ title, message }], e.g. from reasonTexts.js) puts ready-made reasons above the box. */
export function askText({ label, maxLength = 500, suggestions = null, ...options }) {
    return ask({ ...options, input: { label, maxLength, suggestions } });
}

function ask({
    title = 'Are you sure?',
    message = '',
    confirmLabel = 'Confirm',
    cancelLabel = 'Cancel',
    danger = false,
    input = null
} = {}) {
    return new Promise(resolve => {
        const host = document.createElement('div');
        document.body.appendChild(host);
        const root = createRoot(host);
        const onDone = result => {
            // Unmount outside the render cycle React is currently flushing.
            setTimeout(() => { root.unmount(); host.remove(); }, 0);
            resolve(result);
        };
        root.render(
            <ConfirmDialog
                title={title}
                message={message}
                confirmLabel={confirmLabel}
                cancelLabel={cancelLabel}
                danger={danger}
                input={input}
                onDone={onDone}
            />
        );
    });
}

// Preset for the delete pattern used across the setup/CRUD pages. Honors the
// "Confirm before deleting" preference — when it's off, deletes go straight through.
export function confirmDelete(what, detail) {
    if (!confirmsDeletes()) return Promise.resolve(true);
    return confirmAction({
        title: `Delete ${what}?`,
        message: detail ?? 'This can’t be undone.',
        confirmLabel: 'Delete',
        danger: true
    });
}
