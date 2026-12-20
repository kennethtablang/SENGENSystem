import { lazy } from 'react';

/* React.lazy for a page, with the two ways loading one fails in practice:

   - a weak signal, where asking again is enough;
   - a new version published while the app was open. The page's file then has another name and the old
     one is gone, so only a reload can find it.

   Anything else reaches the error screen as a PageLoadError, which says what happened (ErrorBoundary). */

const RELOADED_AT = 'sengen.reloadedForUpdate';

export class PageLoadError extends Error {
    constructor(cause) {
        super('The page could not be loaded.', { cause });
        this.name = 'PageLoadError';
    }
}

/* Once a minute at most, so a file that is really missing cannot reload the app forever. Without
   session storage there is no way to tell, so it does not reload at all. */
function mayReload() {
    try {
        if (Date.now() - Number(sessionStorage.getItem(RELOADED_AT) ?? 0) < 60000) return false;
        sessionStorage.setItem(RELOADED_AT, String(Date.now()));
        return true;
    } catch {
        return false;
    }
}

async function serverAnswers() {
    try {
        return (await fetch('/', { method: 'HEAD', cache: 'no-store' })).ok;
    } catch {
        return false;
    }
}

export function lazyPage(load) {
    return lazy(async () => {
        try {
            return await load();
        } catch {
            await new Promise(resolve => setTimeout(resolve, 1000));
        }
        try {
            return await load();
        } catch (err) {
            if (await serverAnswers() && mayReload()) {
                window.location.reload();
                return new Promise(() => { }); // keep "Loading…" until the reload takes over
            }
            throw new PageLoadError(err);
        }
    });
}
