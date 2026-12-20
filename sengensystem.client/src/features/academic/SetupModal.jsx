import { useEffect } from 'react';
import { createPortal } from 'react-dom';
import { useModalFocus } from '../shell/useModalFocus';
import { useGuardedClose } from '../shell/useUnsaved';

// Portaled modal shell reused by the academic-setup screens. Rendering into document.body
// keeps position:fixed centering correct — page content sits inside a `rise` transform that
// would otherwise become the containing block and trap the overlay (see users/registration).
// `changed` is only for a dialog that knows better than "something was typed" (see useGuardedClose).
export default function SetupModal({ title, onClose, children, footer, className, changed }) {
    const guard = useGuardedClose(onClose, { changed });
    // Owns Esc, the focus trap, and returning focus to whatever opened this.
    const dialogRef = useModalFocus({ onEscape: guard.close });

    useEffect(() => {
        document.body.style.overflow = 'hidden';
        return () => { document.body.style.overflow = ''; };
    }, []);

    return createPortal(
        <div className="modal-overlay" {...guard.overlay} role="presentation">
            <div ref={dialogRef} className={`modal${className ? ` ${className}` : ''}`} role="dialog" aria-modal="true" aria-label={title} onInput={guard.onInput}>
                <header className="modal-head">
                    <h2>{title}</h2>
                    <button type="button" className="modal-close" onClick={guard.close} aria-label="Close">×</button>
                </header>
                <div className="modal-body">{children}</div>
                {footer && <footer className="modal-foot">{footer}</footer>}
            </div>
        </div>,
        document.body
    );
}
