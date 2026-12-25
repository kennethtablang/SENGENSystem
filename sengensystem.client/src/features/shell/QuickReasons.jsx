import { QUICK_REASONS, addReason } from './reasonTexts';

/* A row of ready-made reasons as buttons above a staff box. Clicking one adds it to the box; the text can
   still be changed before it is sent. `kind` is a key of QUICK_REASONS, or pass `reasons` directly. */
export default function QuickReasons({ kind, reasons, value, onChange, multiline = true, disabled = false }) {
    const list = reasons ?? QUICK_REASONS[kind] ?? [];
    if (!list.length || disabled) return null;
    return (
        <div className="quick-reasons" role="group" aria-label="Quick reasons">
            <span className="quick-reasons-label">Quick reasons</span>
            {list.map(r => (
                <button key={r.title} type="button" className="quick-reason" title={r.message}
                    onClick={() => onChange(addReason(value, r.message, multiline))}>
                    {r.title}
                </button>
            ))}
        </div>
    );
}
