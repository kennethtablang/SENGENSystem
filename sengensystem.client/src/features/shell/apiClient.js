import { getToken, clearToken } from './token';
import { saveBlob, filenameFromDisposition } from './download';

/* One fetch wrapper for every API call the client makes.

   Before this, `parseError` was copy-pasted into 21 `api.js` modules, each with its own fetch and
   Authorization wiring. Three things followed from that, and this file exists to fix all three:

   1. **An expired token surfaced as nonsense.** Only `scheduling/api.js` recognised a 401. Everywhere
      else a session that had quietly lapsed produced whatever generic message that module happened
      to write — "Something went wrong. Please try again." — on a page that would never work again
      until the user thought to reload. Now a 401 clears the token and sends them to sign in.

   2. **ProblemDetails was read by exactly one module.** The server's global 500 handler returns
      `detail` and `reference` (a trace id someone can quote), and 20 of the 21 modules threw both
      away and showed the bare title. They are folded in here, so every page gets the lead.

   3. **Twenty-one places to change one decision.** Auth, error shape, and base URL now live once. */

const AUTH_ENDPOINT = /^\/api\/auth\//;

/* Where an expired session lands. Kept as a full assignment rather than a router navigate because
   this module is imported by plain functions with no access to router context, and a hard
   navigation is also the more honest recovery: whatever half-initialised state the page was in is
   discarded along with the token. */
function redirectToLogin() {
    // Preserve where they were, so signing back in can return them rather than dumping them on the
    // dashboard having lost their place.
    const from = window.location.pathname + window.location.search;
    const next = from && from !== '/login' ? `?next=${encodeURIComponent(from)}` : '';
    window.location.assign(`/login${next}`);
}

/**
 * Turns a failed response into the error object every page in this app expects to catch.
 *
 * The shape is the union of what the modules used to build individually — `reasons` and
 * `fieldErrors` were common, `detail`/`reference` were scheduling-only, and the generation flow's
 * confirmation fields were unique to it. Keeping them all here costs nothing (absent keys are
 * simply null or empty) and means a page can start reading one without its api module changing.
 */
export async function parseError(response) {
    let payload = null;
    try {
        payload = await response.json();
    } catch {
        // Non-JSON error body — a proxy error page, or an empty 401/403.
    }

    // 401/403 often come back with no body at all, so there is nothing to read a message from.
    // Naming them beats falling through to the generic line.
    const authMessage =
        response.status === 401 ? 'Your session has expired — sign in again and retry.'
        : response.status === 403 ? 'You do not have permission to do that.'
        : response.status === 429 ? 'Too many attempts. Wait a moment and try again.'
        : null;

    return {
        status: response.status,
        message: payload?.message || payload?.title || authMessage || 'Something went wrong. Please try again.',
        /* ProblemDetails carries its lead in `detail`; the 422 and validation paths carry row-by-row
           `reasons`. Prefer explicit reasons, but fall back to `detail` so an unexpected 500 still
           shows its explanation and trace reference rather than just a bare title. (Since pass 11
           the server keeps the exception text itself in its log; the reference finds it.) */
        reasons: payload?.reasons?.length ? payload.reasons : (payload?.detail ? [payload.detail] : []),
        reference: payload?.reference || null,
        fieldErrors: payload?.errors || {},
        /* Refusals the caller can answer rather than only report — schedule generation over a
           published timetable comes back as a 409 asking to be confirmed, with the counts at stake. */
        requiresConfirmation: payload?.requiresConfirmation === true,
        publishedCount: payload?.publishedCount ?? 0,
        publishedSections: payload?.publishedSections ?? 0,
        affectedStudents: payload?.affectedStudents ?? 0
    };
}

/* fetch rejects only when no answer came at all. The browser's own words for that ("Failed to fetch")
   tell a student on a weak signal nothing, and not whether what they sent went through. */
async function reach(url, options) {
    try {
        return await fetch(url, options);
    } catch (err) {
        if (err?.name === 'AbortError') throw err; // cancelled by the page: see apiDownload
        const error = new Error(navigator.onLine === false
            ? 'You are offline. Connect to the internet, then try again.'
            : options.method === 'GET'
                ? 'Could not reach SEN-GEN. Check your connection, then try again.'
                : 'Could not reach SEN-GEN. Check your connection. If you were saving something, check whether it was saved before you try again.');
        error.status = 0;
        error.reasons = [];
        error.fieldErrors = {};
        throw error;
    }
}

/**
 * The one call every api module goes through.
 *
 * @param {string} url
 * @param {object} [options]
 * @param {string} [options.method]
 * @param {any}    [options.body]         JSON-serialised unless it is FormData, which is sent as-is.
 * @param {boolean}[options.auth]         Send the bearer token. Default true.
 * @param {boolean}[options.raw]          Return the Response instead of parsed JSON (for blobs).
 * @param {AbortSignal}[options.signal]   Cancels the request (see apiDownload).
 */
export async function apiFetch(url, { method = 'GET', body, auth = true, raw = false, headers, signal } = {}) {
    const isForm = typeof FormData !== 'undefined' && body instanceof FormData;

    const response = await reach(url, {
        method,
        signal,
        headers: {
            // FormData must set its own multipart boundary — declaring JSON here would corrupt an
            // upload in a way that only shows up server-side as a malformed request.
            ...(body && !isForm ? { 'Content-Type': 'application/json' } : {}),
            ...(auth ? { Authorization: `Bearer ${getToken()}` } : {}),
            ...(headers || {})
        },
        ...(body ? { body: isForm ? body : JSON.stringify(body) } : {})
    });

    if (!response.ok) {
        /* A 401 from a signed-in call means the token is gone or expired, and every subsequent call
           on this page will fail the same way. Clear it and bounce to sign-in once.

           Deliberately NOT applied to /api/auth/* — the login endpoint answers a wrong password with
           a 401, and redirecting on that would replace "Invalid email or password" with a page
           reload, leaving the user unable to discover they simply mistyped it. */
        if (response.status === 401 && auth && !AUTH_ENDPOINT.test(url)) {
            clearToken();
            const error = await parseError(response);
            redirectToLogin();
            throw error;
        }
        throw await parseError(response);
    }

    if (raw) return response;
    // 204, and any other body-less success, must not be handed to response.json().
    if (response.status === 204 || response.headers.get('content-length') === '0') return null;
    return response.json();
}

/** How long a download may run before it is stopped. Generous: a semester's bulk .zip is the slow one. */
export const DOWNLOAD_TIMEOUT_MS = 120_000;

/**
 * Downloads a bearer-authenticated file and hands it to the browser — the one download path every
 * report, export, and template goes through.
 *
 * A plain `<a href>` cannot carry the Authorization header, which is why every download is a blob.
 * Centralised so three things apply everywhere at once:
 *   - the 401 handling in apiFetch (a lapsed session raises an error instead of saving one as a file);
 *   - the server's own filename from Content-Disposition, with `fallbackName` only as a fallback;
 *   - a timeout and a cancel. Before this a slow bulk export held the button in its busy state
 *     indefinitely with no way out but reloading the page. The timer covers the body as well as the
 *     headers — a server that answers promptly and then streams a large .zip slowly is the case
 *     that actually hangs.
 *
 * Errors carry `cancelled` (the caller's own signal fired — usually not worth a notice) or
 * `timedOut` so pages can word them.
 *
 * @param {string} url
 * @param {string} fallbackName
 * @param {object} [options]
 * @param {AbortSignal} [options.signal]   Pass an AbortController's signal to offer a Cancel button.
 * @param {number} [options.timeoutMs]
 * @param {(bytes: number) => void} [options.onReceived]  Told the size once the whole file has arrived.
 * @returns {Promise<string>} The name the file was saved under.
 */
export async function apiDownload(url, fallbackName, { signal, timeoutMs = DOWNLOAD_TIMEOUT_MS, onReceived } = {}) {
    const controller = new AbortController();
    let timedOut = false;
    const timer = setTimeout(() => { timedOut = true; controller.abort(); }, timeoutMs);
    const onCancel = () => controller.abort();
    if (signal?.aborted) controller.abort();
    signal?.addEventListener('abort', onCancel, { once: true });

    try {
        const response = await apiFetch(url, { raw: true, signal: controller.signal });
        const blob = await response.blob();
        const name = filenameFromDisposition(response.headers.get('Content-Disposition'), fallbackName);
        saveBlob(blob, name);
        onReceived?.(blob.size);
        return name;
    } catch (err) {
        if (err?.name !== 'AbortError') throw err;
        const error = new Error(timedOut
            ? `The download took longer than ${Math.round(timeoutMs / 1000)} seconds and was stopped. `
              + 'Try again in a moment, or download a smaller part.'
            : 'Download cancelled.');
        error.timedOut = timedOut;
        error.cancelled = !timedOut;
        throw error;
    } finally {
        clearTimeout(timer);
        signal?.removeEventListener('abort', onCancel);
    }
}
