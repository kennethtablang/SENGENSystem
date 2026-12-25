import { useEffect, useRef } from 'react';
import { motionEase, motionMs, reducedMotion } from './motion';

/* One entrance for the whole page when it opens: a short fade and a small settle (motion.css,
   --dur-overlay and --rise-distance). Played with the Web Animations API on the content area, so
   the page is not mounted again and keeps its state, and nothing waits for it: the page takes clicks
   from the first frame. The first page after sign-in plays it too. Under reduced motion (from the
   system or Settings) it is a short fade with no movement. */
export function usePageEntrance(ref, key) {
    const last = useRef(null);
    useEffect(() => {
        const el = ref.current;
        if (!el || last.current === key) return;
        last.current = key;
        if (typeof el.animate !== 'function') return;
        if (reducedMotion()) {
            el.animate([{ opacity: 0 }, { opacity: 1 }], { duration: motionMs('--dur-fade'), easing: 'linear' });
            return;
        }
        const rise = getComputedStyle(document.documentElement).getPropertyValue('--rise-distance').trim() || '6px';
        el.animate(
            [{ opacity: 0, transform: `translateY(${rise})` }, { opacity: 1, transform: 'none' }],
            { duration: motionMs('--dur-overlay'), easing: motionEase('--ease-out') }
        );
    }, [ref, key]);
}
