// Application preferences (Settings page). Stored in this browser's localStorage and
// applied as data-attributes on <html> so plain CSS can react to them — no re-render
// plumbing needed. Server round-trips are deliberately avoided: these are device-level
// display choices, not account data.

import { saveBlob } from '../shell/download';
import { readItem, writeItem } from '../shell/storage';

const KEY = 'sengen.prefs';

export const defaultPrefs = {
    // Appearance
    theme: 'light',            // 'light' | 'dark' | 'system'
    accent: 'blue',            // 'blue' | 'teal' | 'violet' | 'crimson' — interactive/highlight hue
    density: 'comfortable',    // 'comfortable' | 'compact'
    fontScale: 'medium',       // 'small' | 'medium' | 'large' — base type size
    corners: 'rounded',        // 'rounded' | 'square' — UI corner radius
    contrast: 'normal',        // 'normal' | 'high' — stronger borders/text
    transparency: 'on',        // 'on' | 'off' — 'off' makes translucent surfaces opaque
    focusRing: 'default',      // 'default' | 'bold' — keyboard focus outline weight
    typeface: 'plex',          // 'plex' | 'system' — IBM Plex Sans, or the device's own interface font
    lineSpacing: 'normal',     // 'normal' | 'relaxed' — taller lines in paragraphs, lists and table cells
    underlineLinks: false,     // underline links inside pages, not only on hover

    // Tables & reading
    tableStripes: 'on',        // 'on' | 'off' — zebra striping on data tables
    stickyHeaders: 'on',       // 'on' | 'off' — keep table headers visible while scrolling
    rowsPerPage: 'auto',       // 'auto' (each table's own) | '10' | '25' | '50' | '100'

    // Motion & behavior
    motion: 'full',            // 'full' | 'reduced'
    dialogAnimation: 'pop',    // 'pop' | 'slide' | 'fade' | 'none' — how dialogs open and close
    dialogSpeed: 'normal',     // 'fast' | 'normal' | 'slow'
    confirmDelete: true,       // ask before destructive actions
    confirmSignout: true,      // ask before signing out
    confirmHeavy: true,        // ask before heavy actions (generate schedule, bulk reminders)
    toastDuration: 'normal',   // 'short' | 'normal' | 'long' — toast lifetime
    toastPosition: 'bottom-right', // 'top-right' | 'bottom-right' | 'bottom-left' | 'top-center'
    toastProgress: true,       // the thin countdown bar along the bottom of a pop-up
    landing: '/',              // route opened right after sign-in
    shortcuts: true,           // Ctrl+K or / jumps to "Find a function"

    // Notifications
    showBadges: true,          // show unread/pending number badges (bell + sidebar)
    bellRefresh: 'normal',     // 'realtime' | 'normal' | 'relaxed' — bell/badge poll cadence
    markReadOnOpen: true,      // opening a notice marks it read
    noticePopups: true,        // a pop-up with a new notice's title and text while SEN-GEN is on screen
    noticeSound: false,        // a short chime when a new notice arrives
    desktopAlerts: false,      // a system notification for a new notice while the tab is in the background

    // Schedule display
    timeFormat: '24h'          // '24h' | '12h'
};

export function getPrefs() {
    try {
        return { ...defaultPrefs, ...JSON.parse(readItem(KEY) ?? '{}') };
    } catch {
        return { ...defaultPrefs };
    }
}

export function savePrefs(next) {
    // Through shell/storage, which cannot throw: a blocked store used to take the Settings page
    // down mid-change. The choice applies either way; it is just not remembered past this tab.
    writeItem(KEY, JSON.stringify(next));
    applyPrefs(next);
    // For parts of the page that show a setting rather than read it on use (the search box's hint).
    window.dispatchEvent(new Event('sengen:prefs'));
}

const systemDark = window.matchMedia('(prefers-color-scheme: dark)');

// Re-stamp the theme when the OS theme flips and the user chose "system".
systemDark.addEventListener('change', () => {
    if (getPrefs().theme === 'system') applyPrefs();
});

function resolveTheme(theme) {
    return theme === 'system' ? (systemDark.matches ? 'dark' : 'light') : theme;
}

/* Stamp the active preferences onto the root element (called at startup and on change). */
export function applyPrefs(prefs = getPrefs()) {
    const root = document.documentElement;
    root.dataset.theme = resolveTheme(prefs.theme);
    root.dataset.accent = prefs.accent;
    root.dataset.density = prefs.density;
    root.dataset.font = prefs.fontScale;
    root.dataset.corners = prefs.corners;
    root.dataset.contrast = prefs.contrast;
    root.dataset.transparency = prefs.transparency;
    root.dataset.focus = prefs.focusRing;
    root.dataset.stripes = prefs.tableStripes;
    root.dataset.sticky = prefs.stickyHeaders;
    root.dataset.motion = prefs.motion;
    root.dataset.dialogAnim = prefs.dialogAnimation;
    root.dataset.dialogSpeed = prefs.dialogSpeed;
    root.dataset.toastPos = prefs.toastPosition;
    root.dataset.typeface = prefs.typeface;
    root.dataset.leading = prefs.lineSpacing;
    root.dataset.links = prefs.underlineLinks ? 'underline' : 'hover';
}

export function uses12HourTime() {
    return getPrefs().timeFormat === '12h';
}

// Toast lifetime in ms, from the Settings preference (used by shell/notify.js).
export function toastAutoClose() {
    switch (getPrefs().toastDuration) {
        case 'short': return 2000;
        case 'long': return 6000;
        default: return 3500;
    }
}

// Where toasts appear (used by shell/notify.js).
export function toastPosition() {
    return getPrefs().toastPosition || 'bottom-right';
}

// Whether pop-ups show their countdown bar (used by shell/notify.js).
export function showsToastProgress() {
    return getPrefs().toastProgress !== false;
}

// Whether a new notice also shows as a pop-up while SEN-GEN is on screen (notifications/alerts.js).
export function showsNoticePopups() {
    return getPrefs().noticePopups !== false;
}

// Whether destructive actions should ask for confirmation first (shell/confirm.jsx).
export function confirmsDeletes() {
    return getPrefs().confirmDelete !== false;
}

// Whether signing out asks for confirmation first (shell/AppLayout.jsx).
export function confirmsSignout() {
    return getPrefs().confirmSignout !== false;
}

// Whether heavy actions (generate schedule, bulk reminders) ask first.
export function confirmsHeavy() {
    return getPrefs().confirmHeavy !== false;
}

// Whether numbered badges (bell + sidebar) are shown at all.
export function showsBadges() {
    return getPrefs().showBadges !== false;
}

// Bell / badge poll interval in ms — 'realtime' still keeps a slow fallback poll.
export function bellRefreshMs() {
    switch (getPrefs().bellRefresh) {
        case 'realtime': return 20_000;
        case 'relaxed': return 300_000;
        default: return 60_000;
    }
}

// Whether opening a notice marks it read (shell/NotificationsBell.jsx).
export function marksReadOnOpen() {
    return getPrefs().markReadOnOpen !== false;
}

// The rows a table shows per page when it opens, or null to keep that table's own default
// (shell/useTableControls.js, shell/useServerTable.js). The page-size menu under a table still
// changes it for that visit.
export function preferredPageSize() {
    const size = Number(getPrefs().rowsPerPage);
    return [10, 25, 50, 100].includes(size) ? size : null;
}

// Whether Ctrl+K and / jump to "Find a function" (shell/AppLayout.jsx).
export function usesShortcuts() {
    return getPrefs().shortcuts !== false;
}

// Whether a new notice chimes, and whether it raises a desktop alert (notifications/alerts.js).
export function playsNoticeSound() {
    return getPrefs().noticeSound === true;
}

export function showsDesktopAlerts() {
    return getPrefs().desktopAlerts === true;
}

// Download the current preferences as a JSON file (Settings → Data). Through the shared saveBlob,
// which defers revoking the object URL — revoking it immediately can cut the download short.
export function exportPrefs() {
    const blob = new Blob([JSON.stringify(getPrefs(), null, 2)], { type: 'application/json' });
    saveBlob(blob, 'sengen-preferences.json');
}
