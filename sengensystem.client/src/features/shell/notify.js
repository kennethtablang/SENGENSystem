import { createElement } from 'react';
import { cssTransition, toast } from 'react-toastify';
import { showsToastProgress, toastAutoClose, toastPosition } from '../settings/prefs';
import ToastMessage from './ToastMessage';

// One voice for every CRUD outcome in SEN-GEN (FR-wide UX): call notifySuccess after a
// create/update/delete commits, notifyError from the catch. Pages may still render inline
// alerts for detail (validation lists, blockers) — the toast is the at-a-glance signal.
// Lifetime, corner and countdown bar follow the Settings-page notification preferences.

/* SEN-GEN's own entrance and exit instead of the library's bounce: the pop-up glides in from the
   edge it sits on and fades away (App.css, .sg-toast-in / .sg-toast-out). Reduced motion turns
   the movement off with everything else. */
export const toastTransition = cssTransition({
    enter: 'sg-toast-in',
    exit: 'sg-toast-out',
    appendPosition: true,
    collapseDuration: 220
});

const TITLES = { success: 'Done', error: "Couldn't finish", info: 'Note', warning: 'Check this' };

const base = () => ({
    position: toastPosition(),
    autoClose: toastAutoClose(),
    hideProgressBar: !showsToastProgress(),
    closeOnClick: true,
    pauseOnHover: true,
    draggable: false,
    icon: false,
    transition: toastTransition
});

const body = (kind, message, title = TITLES[kind]) => createElement(ToastMessage, { kind, title, message });

export const notifySuccess = (message) => toast.success(body('success', message), base());

export const notifyError = (message) =>
    toast.error(body('error', message || 'Something went wrong. Please try again.'),
        { ...base(), autoClose: toastAutoClose() + 1500 });

export const notifyInfo = (message) => toast.info(body('info', message), base());

/* A new notice from the bell, while SEN-GEN is on screen: its own title and text, and a click
   opens it (notifications/alerts.js). It stays a little longer than an ordinary pop-up. */
export const notifyNotice = (notice, open) =>
    toast(createElement(ToastMessage, { kind: 'notice', title: notice.title, message: notice.body, action: 'Open' }), {
        ...base(),
        className: 'Toastify__toast--notice',
        autoClose: toastAutoClose() + 2500,
        onClick: () => open(notice),
        toastId: `notice-${notice.id}`
    });
