import { useEffect, useState } from 'react';
import { flushSync } from 'react-dom';

/* True while the browser prints the page (Ctrl+P, or Print in its menu). Tables use it to print every
   row instead of the page of rows on screen. The change is drawn at once (flushSync), before the
   browser lays out the printout; a later render would come after the paper is already set. */
export function usePrinting() {
    const [printing, setPrinting] = useState(false);
    useEffect(() => {
        const before = () => flushSync(() => setPrinting(true));
        const after = () => setPrinting(false);
        window.addEventListener('beforeprint', before);
        window.addEventListener('afterprint', after);
        return () => {
            window.removeEventListener('beforeprint', before);
            window.removeEventListener('afterprint', after);
        };
    }, []);
    return printing;
}
