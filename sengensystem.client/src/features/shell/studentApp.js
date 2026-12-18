/* The installed student app (student-app/) shows these same pages inside an Android web view and adds
   `window.SenGenApp`. A web view can't save or open the files a page makes, so this hands them over.
   In an ordinary browser none of this runs. */

const bridge = () => (typeof window !== 'undefined' ? window.SenGenApp : undefined);

export const inStudentApp = () => typeof bridge()?.call === 'function';

/** The installed version, as { version, build }, or null in a browser. */
export function installedApp() {
    if (!inStudentApp()) return null;
    try {
        return JSON.parse(bridge().call('info', ''));
    } catch {
        return null;
    }
}

/** The app answers with its own message or update window. */
export const checkForAppUpdate = () => bridge()?.call('checkForUpdates', '');

const CHUNK = 384 * 1024; // divisible by 3, so the base64 pieces join without padding

function toBase64(blob) {
    return new Promise((resolve, reject) => {
        const reader = new FileReader();
        reader.onload = () => resolve(reader.result.slice(reader.result.indexOf(',') + 1));
        reader.onerror = () => reject(reader.error);
        reader.readAsDataURL(blob);
    });
}

/**
 * Gives a file to the phone.
 * @param {boolean} openOnly  Show it without keeping a copy; otherwise it is saved to Downloads, then shown.
 */
export async function giveFileToApp(blob, name, openOnly) {
    const failed = new Error('The file could not be saved on this phone.');
    const id = bridge().call('fileStart', JSON.stringify({ name, type: blob.type, open: openOnly }));
    if (id === 'error') throw failed;
    for (let at = 0; at < blob.size; at += CHUNK) {
        if (bridge().call('fileChunk', `${id}|${await toBase64(blob.slice(at, at + CHUNK))}`) !== 'ok') throw failed;
    }
    if (bridge().call('fileEnd', id) !== 'ok') throw failed;
}
