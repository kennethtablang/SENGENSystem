import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { getToken } from '../auth/api';

/* Live channel: the server pushes "reportsChanged" with the area that changed, and subscribers refetch
   what they are showing. One connection is shared, and stops once the last subscriber leaves.

   A busy hour brings several changes a second, so each subscriber refetches at most once every `gapMs`,
   and a tab in the background waits until it is looked at again. The last change is never missed. */

const SETTLE_MS = 600; // the change is announced just before it is saved
const RETRY_MS = 30000;

const subscribers = new Set();
let connection = null;
let retry = null;
let state = 'offline';

function setState(next) {
    state = next;
    subscribers.forEach(s => s.onStateChange?.(next));
}

function connect() {
    clearTimeout(retry);
    if (connection || subscribers.size === 0 || !getToken()) return;

    const mine = new HubConnectionBuilder()
        .withUrl('/hubs/reports', { accessTokenFactory: () => getToken() })
        .withAutomaticReconnect()
        .configureLogging(LogLevel.None)
        .build();
    connection = mine;

    // The built-in reconnect gives up after about 40 seconds, and never covers the first start. A
    // server restart takes longer than that, so keep trying while a page is listening.
    const lost = () => {
        if (connection !== mine) return; // stopped on purpose
        connection = null;
        setState('offline');
        retry = setTimeout(connect, RETRY_MS);
    };
    mine.on('reportsChanged', payload => subscribers.forEach(s => s.changed(payload?.area)));
    mine.onreconnecting(() => setState('reconnecting'));
    mine.onreconnected(() => {
        setState('live');
        subscribers.forEach(s => s.changed()); // whatever happened while away
    });
    mine.onclose(lost);
    mine.start().then(() => { if (connection === mine) setState('live'); }).catch(lost);
}

/* `areas` limits which changes matter (all of them when left out). Returns an unsubscribe function. */
export function subscribeToReports(onChange, onStateChange, { areas = null, gapMs = 5000 } = {}) {
    let timer = null;
    let last = 0;
    let missed = false; // a change came while the tab was hidden

    const run = () => {
        timer = null;
        if (document.hidden) { missed = true; return; }
        missed = false;
        last = Date.now();
        onChange();
    };
    const changed = area => {
        if (timer || missed || (area && areas && !areas.includes(area))) return;
        timer = setTimeout(run, Math.max(SETTLE_MS + Math.random() * 400, last + gapMs - Date.now()));
    };
    const onVisible = () => { if (missed && !document.hidden) run(); };

    const subscriber = { changed, onStateChange };
    subscribers.add(subscriber);
    document.addEventListener('visibilitychange', onVisible);
    if (connection) onStateChange?.(state);
    else connect();

    return () => {
        clearTimeout(timer);
        document.removeEventListener('visibilitychange', onVisible);
        subscribers.delete(subscriber);
        if (subscribers.size === 0) {
            clearTimeout(retry);
            const dying = connection;
            connection = null;
            state = 'offline';
            dying?.stop().catch(() => { });
        }
    };
}
