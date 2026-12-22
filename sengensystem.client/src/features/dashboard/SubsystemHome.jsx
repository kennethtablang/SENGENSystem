import { useEffect, useState } from 'react';
import { Link, useOutletContext } from 'react-router-dom';
import { useAuth } from '../auth/useAuth';
import { Icon } from '../shell/AppLayout';
import { visibleGroups } from '../shell/nav';
import { subscribeToReports } from '../reports/live';
import SubsystemCards from './SubsystemCards';
import WorkToday from './WorkToday';
import { SUBSYSTEM_QUEUES } from './subsystems';
import './dashboard.css';

/* The overview of one subsystem, OJT Monitoring or Student Clearance. They are separate subsystems,
   so neither is on the main dashboard (the user's decision, Dec 23 2026): each has this page at the
   top of its own sidebar group, with what is waiting, its cards, and the way into its pages. Who may
   open it is the sidebar's rule (nav.js), so the page lists only pages the person can open. */

const SUBSYSTEMS = {
    ojt: {
        group: 'OJT Monitoring',
        self: '/ojt/home',
        title: 'OJT overview',
        sub: 'Students on OJT, their agencies and MOAs, duty days, and hours, for the programs you look after.'
    },
    clearance: {
        group: 'Student Clearance',
        self: '/clearance/home',
        title: 'Clearance overview',
        sub: 'Semester clearances: requests to decide, signatures waiting in your office, and how the term stands.'
    }
};

export default function SubsystemHome({ subsystem, title, intro }) {
    const { user } = useAuth();
    const badges = useOutletContext();
    const meta = SUBSYSTEMS[subsystem];
    const [tick, setTick] = useState(0);

    // Live: a change anywhere refreshes the cards, as on the main dashboard.
    useEffect(() => subscribeToReports(() => setTick(t => t + 1)), []);

    const pages = (visibleGroups(user.role, badges).find(g => g.label === meta.group)?.items ?? [])
        .filter(item => item.to !== meta.self);

    return (
        <>
            <div className="dash-head rise">
                <div>
                    <h2 className="dash-title">{title ?? meta.title}</h2>
                    <p className="dash-sub">{intro ?? meta.sub}</p>
                </div>
            </div>

            <div className="rise rise-1">
                <WorkToday only={SUBSYSTEM_QUEUES[subsystem]} />
            </div>

            <div className="rise rise-2">
                <SubsystemCards subsystem={subsystem} refreshTick={tick} />
            </div>

            {pages.length > 0 && (
                <section className="dash-subsystems rise rise-3" aria-label={`${meta.group} pages`}>
                    <h3>{meta.group} pages</h3>
                    <div className="dash-grid">
                        {pages.map(item => (
                            <Link className="card dash-tile" to={item.to} key={item.to}>
                                <div className="tile-head">
                                    <span className="tile-mark" aria-hidden="true"><Icon name={item.icon} /></span>
                                    {item.badge && badges?.[item.badge] > 0 && (
                                        <span className="chip chip-blue">{badges[item.badge]}</span>
                                    )}
                                </div>
                                <h3>{item.label}</h3>
                                <p>{item.desc}</p>
                            </Link>
                        ))}
                    </div>
                </section>
            )}
        </>
    );
}
