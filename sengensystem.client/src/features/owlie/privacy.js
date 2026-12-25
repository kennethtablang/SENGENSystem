/* Personal details are taken out of a question before it is sent to Owlie (Data Privacy Act of 2012,
   RA 10173). The server does the same with the same patterns (Features/Owlie/OwlieRedaction.cs), so
   nothing slips through even if this is skipped; doing it here too means the person sees exactly what
   was sent. Keep the two in step. */

const DESCRIBING = 'wrong|incorrect|invalid|expired|not|too|required|correct|right|the|a|an|still|already|case|being|empty|blank|forgotten|lost|changed|reset|weak|short|long|same|different|working|accepted';

const SECRET = new RegExp(`\\b(password|passwd|passcode|pin|otp|one-time code|sign-in code|verification code)(\\s*(?:is|:|=)\\s*)(?!(?:${DESCRIBING})\\b)(\\S+)`, 'gi');
const EMAIL = /[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+/g;
const PHONE = /(?<!\d)(?:\+?63|0)\s?9\d{2}[\s-]?\d{3}[\s-]?\d{4}(?!\d)/g;
const ID_NUMBER = /(?<![\d-])(?:\d{4}-\d{5,8}|\d{9,14})(?![\d-])/g;

/** The question with personal details replaced, and whether anything was. */
export function redact(text) {
    const result = text
        .replace(SECRET, (_, name, sep) => `${name}${sep}[removed]`)
        .replace(EMAIL, '[email removed]')
        .replace(PHONE, '[phone number removed]')
        .replace(ID_NUMBER, '[ID number removed]');
    return { text: result, changed: result !== text };
}

/* The chats kept in this tab. Signing out clears them, so the next person on a shared computer (a
   school laboratory, a library PC) cannot read them. */
export const CHAT_PREFIX = 'sengen.owlie.';

export function clearOwlieChats() {
    try {
        for (const key of Object.keys(sessionStorage)) {
            if (key.startsWith(CHAT_PREFIX)) sessionStorage.removeItem(key);
        }
    } catch {
        // Storage blocked: there is nothing kept to clear.
    }
}

/* The notice a person reads once, on this device, before their first question. Raise the version when
   what is sent, or to whom, changes, so everyone reads it again. */
export const NOTICE_VERSION = '2026-12-23';
export const noticeKey = user => `sengen.owlie-notice.${user.id ?? user.email ?? 'me'}`;
