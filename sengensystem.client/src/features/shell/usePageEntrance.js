import { useEffect, useRef } from 'react';

/* One entrance for the whole page when it opens: a short fade and a 6px settle. Played with the
   Web Animations API on the content area, so the page is not mounted again and keeps its state.
   The first page after sign-in plays it too. Off under reduced motion, from the system or from
   Settings. */
export function usePageEntrance(ref, key) {
    const last = useRef(null);
    useEffect(() => {
        const el = ref.current;
        if (!el || last.current === key) return;
        last.current = key;
        const reduced = document.documentElement.dataset.motion === 'reduced'
            || window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
        if (reduced || typeof el.animate !== 'function') return;
        el.animate(
            [{ opacity: 0, transform: 'translateY(6px)' }, { opacity: 1, transform: 'none' }],
            { duration: 240, easing: 'cubic-bezier(0.22, 0.9, 0.3, 1)' }
        );
    }, [ref, key]);
}
