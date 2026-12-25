import { useEffect, useState } from 'react';
import { createPortal } from 'react-dom';
import { useModalFocus } from '../shell/useModalFocus';
import { useGuardedClose } from '../shell/useUnsaved';
import { statusLabel, todayPHT } from './format';

/* Small pieces shared by the OJT and Clearance pages. */

const CHIP = {
    Approved: 'chip chip-green', Signed: 'chip chip-green', Confirmed: 'chip chip-green', Completed: 'chip chip-green',
    FullyCleared: 'chip chip-green', Settled: 'chip chip-green', Waived: 'chip chip-green', Ready: 'chip chip-blue',
    Submitted: 'chip chip-yellow', Waiting: 'chip chip-yellow', BeingChecked: 'chip chip-blue', Requested: 'chip chip-yellow',
    ProofSubmitted: 'chip chip-yellow', AgencySubmitted: 'chip chip-yellow', AgencyTermsSubmitted: 'chip chip-yellow', AgencyTermsAccepted: 'chip chip-blue', InProgress: 'chip chip-blue', Open: 'chip chip-blue', Generated: 'chip chip-blue',
    ReleasedAtAdminOffice: 'chip chip-blue', Preparing: 'chip chip-muted', Draft: 'chip chip-muted', None: 'chip chip-muted',
    NotStarted: 'chip chip-muted', Locked: 'chip chip-muted', PromissoryNote: 'chip chip-blue',
    Returned: 'chip chip-danger', OnHold: 'chip chip-danger', Declined: 'chip chip-danger', Terminated: 'chip chip-danger',
    Cancelled: 'chip chip-muted'
};

export function StatusChip({ status, label, className }) {
    return <span className={className || CHIP[status] || 'chip chip-muted'}>{label ?? statusLabel(status)}</span>;
}

export function Progress({ percent }) {
    const p = Math.max(0, Math.min(100, Number(percent) || 0));
    return (
        <div className={`sx-progress${p >= 100 ? ' is-done' : ''}`} role="progressbar" aria-valuenow={p} aria-valuemin={0} aria-valuemax={100}>
            <span style={{ width: `${p}%` }} />
        </div>
    );
}

/** A portaled modal (see academic/SetupModal for why it must be portaled). */
export function Modal({ title, onClose, children, footer, wide, changed }) {
    const guard = useGuardedClose(onClose, { changed });
    const dialogRef = useModalFocus({ onEscape: guard.close });
    useEffect(() => {
        document.body.style.overflow = 'hidden';
        return () => { document.body.style.overflow = ''; };
    }, []);
    return createPortal(
        <div className="modal-overlay" {...guard.overlay} role="presentation">
            <div ref={dialogRef} className={`modal${wide ? ' modal-lg' : ''}`} role="dialog" aria-modal="true" aria-label={title}
                onInput={guard.onInput}>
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

/** A portaled side panel. */
export function Drawer({ title, subtitle, onClose, children }) {
    const panelRef = useModalFocus({ onEscape: onClose });
    return createPortal(
        <div className="sx-drawer-backdrop" onClick={onClose} role="presentation">
            <aside ref={panelRef} className="sx-drawer" role="dialog" aria-modal="true" aria-label={title} onClick={e => e.stopPropagation()}>
                <header className="sx-drawer-head">
                    <div>
                        <h3>{title}</h3>
                        {subtitle && <div className="sx-muted">{subtitle}</div>}
                    </div>
                    <button type="button" className="sx-drawer-close" onClick={onClose} aria-label="Close">×</button>
                </header>
                <div className="sx-drawer-body">{children}</div>
            </aside>
        </div>,
        document.body
    );
}

/** An image behind the bearer token, loaded through `loadUrl(fileId)` (which returns an object URL). */
export function AuthImage({ fileId, loadUrl, alt }) {
    const [url, setUrl] = useState(null);
    const [gone, setGone] = useState(false);
    useEffect(() => {
        let created = null;
        let active = true;
        loadUrl(fileId).then(u => {
            created = u;
            if (active) setUrl(u); else URL.revokeObjectURL(u);
        }).catch(err => { if (active && err?.status === 410) setGone(true); });
        return () => {
            active = false;
            if (created) URL.revokeObjectURL(created);
        };
    }, [fileId, loadUrl]);
    if (gone) return <div className="sx-photo-gone">Photo kept in the school’s backup.</div>;
    return url ? <img src={url} alt={alt || ''} /> : <div style={{ height: '6.5rem' }} aria-hidden="true" />;
}

/* The estimated finish at the student's recent pace (server: OjtCommon.Pace). `mine` words it for the student. */
export function PaceNote({ pace, mine }) {
    if (!pace) return null;
    const finish = fmtLongDate(pace.estimatedFinish);
    const rate = `${pace.hoursPerWorkingDay.toLocaleString(undefined, { maximumFractionDigits: 1 })} h a working day over the last ${pace.windowWorkingDays} working days`;
    if (pace.hoursToGo === 0) {
        return <p className="sx-muted sx-pace">{mine ? 'Your logged hours reach the requirement. They count once approved.' : 'Logged hours reach the requirement. They count once approved.'}</p>;
    }
    return (
        <p className={`sx-pace ${pace.afterTermEnd ? 'sx-note is-danger' : 'sx-muted'}`}>
            {mine ? 'At your pace' : 'At this pace'} ({rate}), {mine ? 'you finish' : 'the hours are done'} around <strong>{finish}</strong>.
            {pace.afterTermEnd && ` ${pace.termEnd < todayPHT() ? 'The term ended on' : 'That is after the term ends on'} ${fmtLongDate(pace.termEnd)}.${mine ? ' Talk to your OJT Coordinator or the Academic Head.' : ''}`}
        </p>
    );
}

function fmtLongDate(iso) {
    return new Date(`${iso}T00:00:00`).toLocaleDateString('en-PH', { month: 'short', day: 'numeric', year: 'numeric' });
}
