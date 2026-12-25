import { useId, useState } from 'react';
import { useModalFocus } from './useModalFocus';
import QuickReasons from './QuickReasons';

/* The visual half of `confirmAction`. Split out of confirm.jsx so that file exports only the
   imperative helpers — a module mixing components with plain functions breaks Fast Refresh, which
   is what `react-refresh/only-export-components` was telling us. */

function DangerGlyph() {
    return (
        <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor"
            strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
            <path d="M10.3 3.9 1.8 18a2 2 0 0 0 1.7 3h17a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0M12 9v4M12 17h.01" />
        </svg>
    );
}

function QuestionGlyph() {
    return (
        <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor"
            strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
            <path d="M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20M9.1 9a3 3 0 0 1 5.83 1c0 2-3 3-3 3M12 17h.01" />
        </svg>
    );
}

export default function ConfirmDialog({ title, message, confirmLabel, cancelLabel, danger, input, onDone }) {
    const [text, setText] = useState('');
    const fieldId = useId();
    const cancel = () => onDone(input ? null : false);

    /* `role="alertdialog"` rather than `dialog`, and Cancel focused first: this interrupts to ask
       about something destructive, so the safe answer should be the one already under the user's
       finger when they hit Enter by reflex. The shared hook adds the focus trap and restores focus
       to whatever triggered the confirmation. */
    const dialogRef = useModalFocus({ onEscape: cancel });

    return (
        <div className="modal-overlay" onClick={cancel} role="presentation">
            <div
                ref={dialogRef}
                className="modal modal-confirm"
                role="alertdialog"
                aria-modal="true"
                aria-label={title}
                onClick={e => e.stopPropagation()}
            >
                <div className="modal-body">
                    <div className="confirm-body">
                        <span className={`confirm-icon${danger ? ' is-danger' : ''}`} aria-hidden="true">
                            {danger ? <DangerGlyph /> : <QuestionGlyph />}
                        </span>
                        <div>
                            <p className="confirm-title">{title}</p>
                            <p className="confirm-msg">{message}</p>
                        </div>
                    </div>
                    {input && (
                        <div className="field confirm-field">
                            <label htmlFor={fieldId}>{input.label}</label>
                            {input.suggestions && <QuickReasons reasons={input.suggestions} value={text} onChange={v => setText(v.slice(0, input.maxLength))} />}
                            <textarea id={fieldId} rows={3} maxLength={input.maxLength} value={text}
                                onChange={e => setText(e.target.value)} />
                        </div>
                    )}
                </div>
                <footer className="modal-foot">
                    <button type="button" className="btn btn-ghost" onClick={cancel}>
                        {cancelLabel}
                    </button>
                    <button
                        type="button"
                        className={`btn ${danger ? 'btn-danger' : 'btn-primary'}`}
                        onClick={() => onDone(input ? text.trim() : true)}
                    >
                        {confirmLabel}
                    </button>
                </footer>
            </div>
        </div>
    );
}
