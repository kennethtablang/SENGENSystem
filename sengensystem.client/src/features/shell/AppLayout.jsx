import { useEffect, useMemo, useRef, useState, Suspense } from 'react';
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../auth/useAuth';
import Wordmark from './Wordmark';
import NotificationsBell from '../notifications/NotificationsBell';
import EnrollmentTicker from '../enrollment-stage/EnrollmentTicker';
import { confirmAction } from './confirm';
import OwlieWidget from '../owlie/OwlieWidget';
import { iconPaths, searchableItems, visibleGroups, visibleMinor } from './nav';
import { useNavBadges } from './useNavBadges';
import { confirmsSignout, showsBadges, usesShortcuts } from '../settings/prefs';
import './shell.css';
import { readItem, writeItem } from './storage';
import Avatar from './Avatar';
import { useNavGlide } from './useNavGlide';
import { usePageEntrance } from './usePageEntrance';
import { useGlideGroups } from './useTabGlide';

const roleLabels = {
    Student: 'Student',
    FacultyMember: 'Faculty Member',
    AdmissionOfficer: 'Admission Officer',
    Cashier: 'Cashier',
    Registrar: 'Registrar',
    AcademicHead: 'Academic Head',
    SchoolAdmin: 'School Admin',
    SuperAdmin: 'Super Admin'
};

export function Icon({ name }) {
    return (
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor"
            strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
            <path d={iconPaths[name]} />
        </svg>
    );
}

/* Type-to-jump: finds any function the current role can open. */
function FunctionSearch({ role, badges }) {
    const navigate = useNavigate();
    const boxRef = useRef(null);
    const inputRef = useRef(null);
    const [q, setQ] = useState('');
    const [shortcutOn, setShortcutOn] = useState(usesShortcuts);

    useEffect(() => {
        const onPrefs = () => setShortcutOn(usesShortcuts());
        window.addEventListener('sengen:prefs', onPrefs);
        return () => window.removeEventListener('sengen:prefs', onPrefs);
    }, []);

    const items = useMemo(() => searchableItems(role, badges), [role, badges]);

    // Ctrl+K (or Cmd+K), or / when not typing in a box, jumps here. Can be turned off in Settings.
    useEffect(() => {
        const onKey = e => {
            if (!usesShortcuts() || e.defaultPrevented || document.querySelector('[aria-modal="true"]')) return;
            const typing = e.target instanceof HTMLElement
                && (e.target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(e.target.tagName));
            const combo = (e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey && e.key.toLowerCase() === 'k';
            if (combo || (e.key === '/' && !typing && !e.ctrlKey && !e.metaKey && !e.altKey)) {
                e.preventDefault();
                inputRef.current?.focus();
                inputRef.current?.select();
            }
        };
        document.addEventListener('keydown', onKey);
        return () => document.removeEventListener('keydown', onKey);
    }, []);
    const matches = q.trim()
        ? items.filter(i => i.label.toLowerCase().includes(q.trim().toLowerCase())).slice(0, 6)
        : [];

    const go = item => {
        setQ('');
        navigate(item.to);
    };

    useEffect(() => {
        if (!q) return undefined;
        const onDoc = e => {
            if (boxRef.current && !boxRef.current.contains(e.target)) setQ('');
        };
        document.addEventListener('mousedown', onDoc);
        return () => document.removeEventListener('mousedown', onDoc);
    }, [q]);

    return (
        <div className="shell-search" ref={boxRef}>
            <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor"
                strokeWidth="2" strokeLinecap="round" aria-hidden="true">
                <path d="M11 19a8 8 0 1 0 0-16 8 8 0 0 0 0 16M21 21l-4.35-4.35" />
            </svg>
            <input
                ref={inputRef}
                type="text"
                placeholder="Find a function…"
                aria-label="Find a function"
                value={q}
                onChange={e => setQ(e.target.value)}
                onKeyDown={e => {
                    if (e.key === 'Enter' && matches.length > 0) go(matches[0]);
                    if (e.key === 'Escape') { setQ(''); e.currentTarget.blur(); }
                }}
            />
            {shortcutOn && !q && <kbd className="shell-search-kbd" aria-hidden="true">Ctrl K</kbd>}
            {matches.length > 0 && (
                <div className="shell-search-results" role="listbox">
                    {matches.map(item => (
                        <button type="button" key={item.to} onClick={() => go(item)} role="option" aria-selected="false">
                            <Icon name={item.icon} />
                            <span>{item.label}</span>
                        </button>
                    ))}
                </div>
            )}
        </div>
    );
}

/* Avatar dropdown: profile, settings, help, sign out. */
function UserMenu({ user, logout }) {
    const menuRef = useRef(null);
    const [open, setOpen] = useState(false);
    const location = useLocation();

    useEffect(() => {
        if (!open) return undefined;
        const onDoc = e => {
            if (menuRef.current && !menuRef.current.contains(e.target)) setOpen(false);
        };
        const onKey = e => {
            if (e.key === 'Escape') setOpen(false);
        };
        document.addEventListener('mousedown', onDoc);
        document.addEventListener('keydown', onKey);
        return () => {
            document.removeEventListener('mousedown', onDoc);
            document.removeEventListener('keydown', onKey);
        };
    }, [open]);

    return (
        <div className="user-menu" ref={menuRef}>
            <button
                type="button"
                className="user-menu-btn"
                onClick={() => setOpen(o => !o)}
                aria-haspopup="menu"
                aria-expanded={open}
            >
                <Avatar user={user} />
                <span className="user-menu-name">{user.firstName} {user.lastName}</span>
                <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor"
                    strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"
                    style={{ transform: open ? 'rotate(180deg)' : 'none', transition: 'transform 0.2s ease' }}>
                    <path d="m6 9 6 6 6-6" />
                </svg>
            </button>

            {open && (
                <div className="user-menu-drop" role="menu">
                    <div className="user-menu-head">
                        <Avatar user={user} />
                        <div>
                            <strong>{user.firstName} {user.lastName}</strong>
                            <small>{user.email}</small>
                        </div>
                    </div>
                    <NavLink to="/profile" role="menuitem" onClick={() => setOpen(false)}>
                        <Icon name="user" /> Profile settings
                    </NavLink>
                    <NavLink to="/settings" role="menuitem" onClick={() => setOpen(false)}>
                        <Icon name="sliders" /> Settings
                    </NavLink>
                    <NavLink to="/help" role="menuitem" onClick={() => setOpen(false)}>
                        <Icon name="help" /> Help &amp; about
                    </NavLink>
                    {/* Carries the page they were on, so the report is pre-filled with where it happened. */}
                    <NavLink
                        to="/feedback" role="menuitem" state={{ from: location.pathname }}
                        onClick={() => setOpen(false)}
                    >
                        <Icon name="bug" /> Report a problem
                    </NavLink>
                    <button type="button" className="user-menu-signout" role="menuitem" onClick={logout}>
                        <Icon name="signout" /> Sign out
                    </button>
                </div>
            )}
        </div>
    );
}

function AppLayout() {
    const { user, logout } = useAuth();

    // Second thought before ending the session — honors the "Confirm before signing out" preference.
    const confirmLogout = async () => {
        if (!confirmsSignout()) {
            logout();
            return;
        }
        const ok = await confirmAction({
            title: 'Sign out of SEN-GEN?',
            message: 'You’ll need to sign in again to keep working.',
            confirmLabel: 'Sign out'
        });
        if (ok) logout();
    };

    const [navOpen, setNavOpen] = useState(false);
    const [collapsed, setCollapsed] = useState(() => readItem('sengen.sidebar') === 'collapsed');

    // Close the off-canvas sidebar when a nav link is used (mobile).
    const closeNav = () => setNavOpen(false);

    // The Settings page can flip the sidebar preference too — stay in sync with it.
    useEffect(() => {
        const sync = () => setCollapsed(readItem('sengen.sidebar') === 'collapsed');
        window.addEventListener('sengen:sidebar', sync);
        return () => window.removeEventListener('sengen:sidebar', sync);
    }, []);

    // The menu is taller than most screens for an admin, so a page opened by reload, search or link
    // could leave its own entry out of sight. Scrolls the sidebar only, never the page.
    const { pathname } = useLocation();
    const sidebarRef = useRef(null);
    useEffect(() => {
        const bar = sidebarRef.current;
        const active = bar?.querySelector('.nav-item.active');
        if (!active) return;
        const item = active.getBoundingClientRect();
        const box = bar.getBoundingClientRect();
        if (item.top < box.top || item.bottom > box.bottom) {
            bar.scrollTop += item.top - box.top - (box.height - item.height) / 2;
        }
    }, [pathname]);

    const toggleCollapsed = () => {
        setCollapsed(prev => {
            writeItem('sengen.sidebar', prev ? 'expanded' : 'collapsed');
            return !prev;
        });
    };

    // Badges resolve first: they also decide whether badge-gated items (the evaluation survey)
    // belong in the sidebar at all, not just what number they carry.
    const badges = useNavBadges();
    const groups = visibleGroups(user.role, badges);
    const minor = visibleMinor(user.role, badges);
    // Tooltips carry the labels once they are hidden by the collapsed rail.
    const tip = label => (collapsed ? label : undefined);
    // The numbered pill a nav item shows when its role has outstanding work — suppressed
    // entirely when the "Show number badges" preference is off.
    const badgesOn = showsBadges();
    const glide = useNavGlide(sidebarRef, [pathname, collapsed, groups.length, minor.length]);
    const contentRef = useRef(null);
    usePageEntrance(contentRef, pathname);
    useGlideGroups(contentRef);
    const badgeFor = item => {
        const count = item.badge ? badges[item.badge] : 0;
        if (!count || !badgesOn) return null;
        return <span className="nav-badge" aria-label={`${count} pending`}>{count > 99 ? '99+' : count}</span>;
    };

    return (
        <div className="shell">
            {navOpen && <div className="shell-scrim" onClick={() => setNavOpen(false)} aria-hidden="true" />}

            <aside ref={sidebarRef} className={`sidebar has-glide${navOpen ? ' open' : ''}${collapsed ? ' collapsed' : ''}`}>
                <span
                    className={`nav-glide${glide ? '' : ' is-hidden'}${glide?.moving ? ' is-moving' : ''}`}
                    style={glide ? { transform: `translate(${glide.left}px, ${glide.top}px)`, width: glide.width, height: glide.height } : undefined}
                    aria-hidden="true"
                />
                <div className="sidebar-brand">
                    <Wordmark light />
                    <button
                        type="button"
                        className="sidebar-toggle"
                        onClick={toggleCollapsed}
                        aria-label={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
                        title={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
                    >
                        <Icon name="chevrons" />
                    </button>
                </div>

                <nav className="sidebar-nav" aria-label="Main navigation">
                    {groups.map(group => (
                        <div className="nav-group" key={group.label}>
                            <span className="nav-group-label">{group.label}</span>
                            {group.items.map(item => (
                                <NavLink
                                    key={item.to}
                                    to={item.to}
                                    end={item.end}
                                    onClick={closeNav}
                                    title={tip(item.label)}
                                    className={({ isActive }) => `nav-item${isActive ? ' active' : ''}`}
                                >
                                    <Icon name={item.icon} />
                                    <span>{item.label}</span>
                                    {badgeFor(item)}
                                </NavLink>
                            ))}
                        </div>
                    ))}
                </nav>

                <div className="sidebar-foot">
                    {minor.map(item => (
                        <NavLink
                            key={item.to}
                            to={item.to}
                            onClick={closeNav}
                            title={tip(item.label)}
                            className={({ isActive }) => `nav-item${isActive ? ' active' : ''}`}
                        >
                            <Icon name={item.icon} />
                            <span>{item.label}</span>
                        </NavLink>
                    ))}
                    <button type="button" className="nav-item nav-signout" onClick={confirmLogout} title={tip('Sign out')}>
                        <Icon name="signout" />
                        <span>Sign out</span>
                    </button>
                </div>
            </aside>

            <div className="shell-main">
                <header className="shell-top">
                    <button
                        type="button"
                        className="shell-menu-btn"
                        onClick={() => setNavOpen(true)}
                        aria-label="Open navigation"
                    >
                        <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor"
                            strokeWidth="2" strokeLinecap="round" aria-hidden="true">
                            <path d="M3 6h18M3 12h18M3 18h18" />
                        </svg>
                    </button>

                    <EnrollmentTicker />

                    <div className="shell-user">
                        <FunctionSearch role={user.role} badges={badges} />
                        <NotificationsBell />
                        <span className="chip chip-blue">{roleLabels[user.role] ?? user.role}</span>
                        <UserMenu user={user} logout={confirmLogout} />
                    </div>
                </header>

                <main className="shell-content" ref={contentRef}>
                    {/* Pages are lazy-loaded (App.jsx); keep the shell up while one arrives. */}
                    <Suspense fallback={<p className="route-loading" role="status"><span className="loading-later">Loading…</span></p>}>
                        <Outlet context={badges} />
                    </Suspense>
                </main>
            </div>

            <OwlieWidget user={user} />
        </div>
    );
}

export default AppLayout;
