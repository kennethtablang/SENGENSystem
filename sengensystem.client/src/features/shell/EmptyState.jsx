import { Icon } from './AppLayout';

/* What a page shows when there is nothing to list: a quiet icon, one line saying what is empty,
   one saying what happens next or what to do, and at most one action. Shared so every empty list
   reads the same way. */
export default function EmptyState({ icon = 'check', title, children, action }) {
    return (
        <div className="empty-state card" role="status">
            <span className="empty-state-mark" aria-hidden="true"><Icon name={icon} /></span>
            <p className="empty-state-title">{title}</p>
            {children && <p className="empty-state-text">{children}</p>}
            {action && <div className="empty-state-action">{action}</div>}
        </div>
    );
}
