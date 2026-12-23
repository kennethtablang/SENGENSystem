import { useCallback, useEffect, useRef } from 'react';

/* A highlight that slides to the chosen tab or option, so a change of choice shows where it went
   (the same motion as the sidebar's highlight, useNavGlide). Put the returned ref on the group:
   the group's direct children are the choices, and the chosen one is marked with
   aria-selected="true", aria-checked="true" or the class "active". The hook adds one
   <span class="tab-glide"> to the group and keeps it under the chosen child; each group's
   stylesheet gives it its colour (shell.css holds what all groups share). It follows the choice
   without being told: it watches the children's attributes and sizes. It does not slide under reduced motion (from the system or
   Settings), and the first placement never slides. */

const CHOSEN = '[aria-selected="true"], [aria-checked="true"], .active';

function reducedMotion() {
    return document.documentElement.dataset.motion === 'reduced'
        || window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
}

/* Adds the highlight to one group; returns the function that takes it away again. */
export function attachGlide(group) {
    const glide = document.createElement('span');
    glide.className = 'tab-glide is-hidden';
    glide.setAttribute('aria-hidden', 'true');
    group.appendChild(glide);

    let last = null;
    let frame = 0;

    const place = () => {
        frame = 0;
        const chosen = [...group.children].find(c => c !== glide && c.matches(CHOSEN));
        if (!chosen || chosen.offsetWidth === 0) {
            glide.classList.add('is-hidden');
            last = null;
            return;
        }
        // Slide only when the choice changed; a resize (fonts loading, the window) just moves it.
        // A slide under way keeps going to the new place rather than being cut short.
        if (last !== null && last !== chosen && !reducedMotion()) glide.classList.add('is-moving');
        glide.style.width = `${chosen.offsetWidth}px`;
        glide.style.height = `${chosen.offsetHeight}px`;
        glide.style.transform = `translate(${chosen.offsetLeft}px, ${chosen.offsetTop}px)`;
        glide.classList.remove('is-hidden');
        last = chosen;
    };
    const schedule = () => { if (!frame) frame = requestAnimationFrame(place); };
    const settled = e => { if (e.target === glide && e.propertyName === 'transform') glide.classList.remove('is-moving'); };
    glide.addEventListener('transitionend', settled);
    glide.addEventListener('transitioncancel', settled);

    // The glide's own class and style changes are not choices; ignoring them keeps the
    // observer from answering itself.
    const watch = new MutationObserver(changes => {
        if (changes.some(m => m.target !== glide)) schedule();
    });
    watch.observe(group, {
        childList: true,
        subtree: true,
        attributes: true,
        characterData: true,
        attributeFilter: ['class', 'aria-selected', 'aria-checked']
    });
    const sizes = typeof ResizeObserver === 'function' ? new ResizeObserver(schedule) : null;
    sizes?.observe(group);

    place();

    return () => {
        watch.disconnect();
        sizes?.disconnect();
        if (frame) cancelAnimationFrame(frame);
        glide.remove();
    };
}

/* For one group in a component: put the returned ref on it. */
export function useTabGlide() {
    const cleanup = useRef(null);
    return useCallback(group => {
        cleanup.current?.();
        cleanup.current = group ? attachGlide(group) : null;
    }, []);
}

/* The groups the shell gives a highlight to wherever they appear in a page, so no page has to
   ask for it: segmented choices (Settings), the Settings section list, the OJT and Clearance
   tabs, and the Notifications filter. Run once by AppLayout on the page area. */
export const GLIDE_GROUPS = '.seg, .settings-tabs, .sx-tabs, .notif-filters';

export function useGlideGroups(rootRef) {
    useEffect(() => {
        const root = rootRef.current;
        if (!root) return undefined;
        const live = new Map();
        let frame = 0;
        const scan = () => {
            frame = 0;
            root.querySelectorAll(GLIDE_GROUPS).forEach(group => {
                if (!live.has(group)) live.set(group, attachGlide(group));
            });
            for (const [group, detach] of live) {
                if (!group.isConnected) { detach(); live.delete(group); }
            }
        };
        const watch = new MutationObserver(() => { if (!frame) frame = requestAnimationFrame(scan); });
        watch.observe(root, { childList: true, subtree: true });
        scan();
        return () => {
            watch.disconnect();
            if (frame) cancelAnimationFrame(frame);
            live.forEach(detach => detach());
        };
    }, [rootRef]);
}
