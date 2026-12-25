/* Runs `load` every `ms` while this browser tab is shown. A tab in the background skips its turns
   and refreshes once as soon as it is shown again, so a page left open in another tab, or on a
   phone with the screen off, stops asking the server every few seconds for something nobody sees.
   `keepWhenHidden` (optional) says, at each turn, whether to refresh anyway: the bell does while
   desktop alerts are on, because that is how a background tab learns of a new notice.
   Returns a function that stops it. */
export function pollWhileShown(load, ms, { keepWhenHidden } = {}) {
    let missed = false;
    const tick = () => {
        if (document.hidden && !keepWhenHidden?.()) { missed = true; return; }
        missed = false;
        load();
    };
    let timer = setInterval(tick, ms);
    const onVisible = () => {
        if (!missed || document.hidden) return;
        // Catch up now, and count the next turn from here, not from the old schedule a moment away.
        clearInterval(timer);
        tick();
        timer = setInterval(tick, ms);
    };
    document.addEventListener('visibilitychange', onVisible);
    return () => {
        clearInterval(timer);
        document.removeEventListener('visibilitychange', onVisible);
    };
}
