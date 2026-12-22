import { Link, useOutletContext } from 'react-router-dom';
import { useAuth } from '../auth/useAuth';
import { allNavItems, canSee } from '../shell/nav';
import { SUBSYSTEM_QUEUES } from './subsystems';

/* FR-DASH-04: everything waiting for the signed-in role in one place, each with a link to where it is
   done. The numbers are the sidebar's own (useNavBadges, handed down by AppLayout), so the two always
   agree, and a page the role cannot open is never listed. */
const QUEUES = [
    { count: 'registrations', page: '/registrations', to: '/registrations?status=Submitted', one: 'registration to confirm', many: 'registrations to confirm' },
    { count: 'approvals', page: '/approvals', one: 'seat request to decide', many: 'seat requests to decide' },
    { count: 'termActivations', page: '/term-activations', one: 'term activation to validate', many: 'term activations to validate' },
    { count: 'readyToAuthorize', page: '/pre-authorization', to: '/pre-authorization?show=Eligible', one: 'student ready to authorize', many: 'students ready to authorize' },
    { count: 'evaluations', page: '/evaluate-transferee', to: '/evaluate-transferee?show=Open', one: 'transferee to evaluate', many: 'transferees to evaluate' },
    { count: 'studentNumbers', page: '/assign-student-number', one: 'student without a student number', many: 'students without a student number' },
    { count: 'clearanceRequests', page: '/clearance/requests', one: 'clearance request to decide', many: 'clearance requests to decide' },
    { count: 'clearanceQueue', page: '/clearance/queue', one: 'clearance to sign', many: 'clearances to sign' },
    { count: 'ojtReview', page: '/ojt/monitoring', one: 'OJT item to review', many: 'OJT items to review' },
    { count: 'fileBackups', page: '/file-backups', one: 'file backup to download', many: 'file backups to download' },
    { count: 'feedback', page: '/feedback-admin', one: 'new report to read', many: 'new reports to read' }
];

// The subsystems' own queues, which the main dashboard leaves to their overview pages.
const SUBSYSTEM_COUNTS = Object.values(SUBSYSTEM_QUEUES).flat();

/* `quiet` leaves the panel out when nothing is waiting, for roles that rarely have a queue.
   `only` lists the queues to show (a subsystem's); left out, the enrollment queues are shown. */
export default function WorkToday({ quiet = false, only = null }) {
    const { user } = useAuth();
    const badges = useOutletContext();
    if (!badges?.loaded) return null;

    const pages = new Map(allNavItems().map(item => [item.to, item]));
    const waiting = QUEUES
        .filter(q => (only ? only.includes(q.count) : !SUBSYSTEM_COUNTS.includes(q.count)))
        .filter(q => badges[q.count] > 0 && pages.has(q.page) && canSee(pages.get(q.page), user.role, badges));
    if (waiting.length === 0 && quiet) return null;

    return (
        <section className="card dash-work" aria-label="Your work today">
            <h3>Your work today</h3>
            {waiting.length === 0 ? (
                <p className="dash-work-none">Nothing is waiting for you.</p>
            ) : (
                <ul>
                    {waiting.map(q => (
                        <li key={q.count}>
                            <Link to={q.to ?? q.page}>
                                <strong>{badges[q.count]}</strong>
                                <span>{badges[q.count] === 1 ? q.one : q.many}</span>
                            </Link>
                        </li>
                    ))}
                </ul>
            )}
        </section>
    );
}
