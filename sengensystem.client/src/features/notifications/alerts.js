import { playsNoticeSound, showsDesktopAlerts, showsNoticePopups } from '../settings/prefs';
import { notifyNotice } from '../shell/notify';

/* What a new notice does besides the bell's number, as chosen on the Settings page: a pop-up while
   SEN-GEN is on screen (on unless turned off), a short chime, and a desktop alert while SEN-GEN is
   in a background tab. The chime and the alert are off until the person turns them on, and none of
   them can fail loudly: a browser that blocks sound or alerts simply skips them. */

let audio = null;

// Two soft notes, made in the browser, so there is no sound file to download.
export function playChime() {
    try {
        const Context = window.AudioContext || window.webkitAudioContext;
        if (!Context) return;
        audio ??= new Context();
        if (audio.state === 'suspended') audio.resume().catch(() => { });
        const start = audio.currentTime + 0.02;
        [[880, 0], [1318.5, 0.12]].forEach(([frequency, delay]) => {
            const tone = audio.createOscillator();
            const volume = audio.createGain();
            tone.type = 'sine';
            tone.frequency.value = frequency;
            volume.gain.setValueAtTime(0.0001, start + delay);
            volume.gain.exponentialRampToValueAtTime(0.12, start + delay + 0.02);
            volume.gain.exponentialRampToValueAtTime(0.0001, start + delay + 0.35);
            tone.connect(volume).connect(audio.destination);
            tone.start(start + delay);
            tone.stop(start + delay + 0.4);
        });
    } catch {
        // No sound on this device.
    }
}

export const desktopAlertsSupported = () => typeof window !== 'undefined' && 'Notification' in window;

export const desktopAlertPermission = () => (desktopAlertsSupported() ? window.Notification.permission : 'unsupported');

// Asks the browser once; resolves to 'granted', 'denied', 'default' or 'unsupported'.
export async function askForDesktopAlerts() {
    if (!desktopAlertsSupported()) return 'unsupported';
    if (window.Notification.permission !== 'default') return window.Notification.permission;
    try {
        return await window.Notification.requestPermission();
    } catch {
        return window.Notification.permission;
    }
}

/* Whether a notice arriving in a background tab would show the device's own alert. */
export const canAlertInBackground = () => showsDesktopAlerts() && desktopAlertPermission() === 'granted';

/* Called by the bell for a notice that arrived since it last looked. `open` takes the person to it. */
export function announceNewNotice(notice, open) {
    if (playsNoticeSound()) playChime();
    // On screen, a SEN-GEN pop-up; in a background tab, the device's own alert if allowed.
    if (!document.hidden) {
        if (showsNoticePopups()) notifyNotice(notice, open);
        return;
    }
    if (!canAlertInBackground()) return;
    try {
        const alert = new window.Notification(notice.title || 'New notice', {
            body: notice.body || '',
            icon: '/favicon.png',
            tag: `sengen-${notice.id}` // the same notice never shows twice
        });
        alert.onclick = () => {
            window.focus();
            open(notice);
            alert.close();
        };
    } catch {
        // Some browsers allow alerts only from an installed app; the bell still shows the notice.
    }
}
