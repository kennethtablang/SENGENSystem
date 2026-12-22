import { iconPaths } from './nav';

/* The inside of every pop-up notice (shell/notify.js): an icon in a tinted circle, as in the
   bell's list, a short title, and the message. Styled in App.css next to the toast frame. */

const ICONS = {
    success: 'M22 11.08V12a10 10 0 1 1-5.93-9.14M22 4 12 14.01l-3-3',
    error: 'M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20zM12 8v4M12 16h.01',
    info: 'M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20zM12 16v-4M12 8h.01',
    warning: 'M10.29 3.86 1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0zM12 9v4M12 17h.01',
    notice: iconPaths.bell
};

function ToastMessage({ kind = 'info', title, message, action }) {
    return (
        <div className={`sg-toast sg-toast--${kind}`}>
            <span className="sg-toast-icon" aria-hidden="true">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor"
                    strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
                    <path d={ICONS[kind] ?? ICONS.info} />
                </svg>
            </span>
            <div className="sg-toast-text">
                {title && <strong>{title}</strong>}
                {message && <p>{message}</p>}
                {action && <span className="sg-toast-action">{action} →</span>}
            </div>
        </div>
    );
}

export default ToastMessage;
