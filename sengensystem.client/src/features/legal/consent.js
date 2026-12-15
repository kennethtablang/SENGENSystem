import { readItem } from '../shell/storage';
import { POLICY_VERSION } from './policy';

export const CONSENT_STORAGE_KEY = 'sengen.consent';

/* Fired on window when the visitor agrees, so a page-level notice that must not open on top of the
   consent pop-up (two focus-trapping dialogs at once fight over Tab) can wait for it. */
export const CONSENT_EVENT = 'sengen:consent-agreed';

/* Whether this browser already agreed to the *current* documents. The record carries the version
   agreed to, so publishing new terms (a new POLICY_VERSION) asks everyone again rather than reusing
   consent given to text they never saw. */
export function hasAgreed() {
    try {
        const saved = JSON.parse(readItem(CONSENT_STORAGE_KEY) ?? 'null');
        return saved?.version === POLICY_VERSION;
    } catch {
        return false;
    }
}
