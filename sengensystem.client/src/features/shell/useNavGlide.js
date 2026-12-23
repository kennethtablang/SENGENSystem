import { useLayoutEffect, useRef, useState } from 'react';

/* The sidebar's white highlight, drawn once and moved to the active item, so it slides from the
   page you were on to the one you chose. Measured against the sidebar itself (a sticky, scrolling
   box), so it scrolls with the items. Hidden when no item is active. The first position is set
   without movement; reduced motion turns the slide off with every other transition. */
export function useNavGlide(sidebarRef, deps) {
    const [box, setBox] = useState(null);
    const placed = useRef(false);

    useLayoutEffect(() => {
        const bar = sidebarRef.current;
        if (!bar) return undefined;
        const measure = () => {
            const active = bar.querySelector('.nav-item.active');
            if (!active) {
                setBox(null);
                return;
            }
            const a = active.getBoundingClientRect();
            const b = bar.getBoundingClientRect();
            setBox({
                top: a.top - b.top + bar.scrollTop,
                left: a.left - b.left + bar.scrollLeft,
                width: a.width,
                height: a.height,
                moving: placed.current
            });
            placed.current = true;
        };
        measure();
        // The sidebar changes size when it collapses, when badges arrive and when fonts load.
        const watch = new ResizeObserver(measure);
        watch.observe(bar);
        const nav = bar.querySelector('.sidebar-nav');
        if (nav) watch.observe(nav);
        return () => watch.disconnect();
    // eslint-disable-next-line react-hooks/exhaustive-deps
    }, deps);

    return box;
}
