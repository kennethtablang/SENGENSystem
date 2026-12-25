/* The motion tokens of motion.css, for animations played from script (the Web Animations API).
   Read from the stylesheet each time, so a script never keeps a value of its own. */

function token(name) {
    return getComputedStyle(document.documentElement).getPropertyValue(name).trim();
}

/** A duration token in milliseconds, e.g. motionMs('--dur-overlay'). */
export function motionMs(name) {
    const value = token(name);
    const n = parseFloat(value);
    if (Number.isNaN(n)) return 0;
    return value.endsWith('ms') ? n : n * 1000;
}

/** A curve token, e.g. motionEase('--ease-out'). */
export function motionEase(name) {
    return token(name) || 'ease';
}

/** Whether movement is turned down: the device's setting, or Settings > Reduce motion. */
export function reducedMotion() {
    return document.documentElement.dataset.motion === 'reduced'
        || window.matchMedia?.('(prefers-reduced-motion: reduce)').matches === true;
}
