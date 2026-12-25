import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { streamOwlie, owlieStatus, OWLIE_CHANGED } from './api';
import { searchableItems, iconPaths } from '../shell/nav';
import { redact, noticeKey, NOTICE_VERSION } from './privacy';
import { readItem, writeItem } from '../shell/storage';
import { PRIVACY_URL, externalLinkProps } from '../legal/policy';
import OwlieMark from './OwlieMark';
import './owlie.css';

/* Owlie AI, the help assistant: a round button at the bottom right of every signed-in page, shown only
   while the Super Admin has it on (FR-HELP-01). The conversation is kept for this tab (sessionStorage),
   so it survives moving between pages but not closing the browser. */

const MAX_QUESTION = 1500;
const SENT_TURNS = 20;

const STARTERS = {
    Student: ['How do I enlist in my subjects?', 'Why can’t I request a slot?', 'When will my schedule appear?'],
    FacultyMember: ['When will my teaching schedule appear?', 'What does an OJT Coordinator do?', 'How do I change my password?'],
    Registrar: ['How do I let a student go over the unit limit?', 'Can I approve many requests at once?', 'Where is Close the term?'],
    AdmissionOfficer: ['How do I pre-authorize several students?', 'How do I record a student’s documents?', 'Where do I see what is waiting for me?'],
    AcademicHead: ['How do I generate the schedule?', 'Why does generation ask for faculty load first?', 'Where do I see what is waiting for me?'],
    Cashier: ['How does signing a clearance work?', 'How do I put a student on hold?', 'Where do I see what is waiting for me?'],
    SchoolAdmin: ['How do I change what a role can use?', 'Where is the audit trail?', 'Where do I see what is waiting for me?'],
    SuperAdmin: ['How do I reset someone’s password?', 'Where do I change the unit limit?', 'How do I change what a role can use?']
};

// Questions that fit the page the person is on come first, before the ones for their role.
const PAGE_STARTERS = {
    '/enlistment': ['Why can’t I request a slot?', 'How many units can I take this term?'],
    '/my-subjects': ['Am I a regular or an irregular student?'],
    '/documents': ['Where do I hand in my papers?', 'Do missing papers stop me from enlisting?'],
    '/schedule': ['When will my schedule appear?'],
    '/clearance': ['What do I do if an office puts me on hold?', 'What happens if I miss the clearance period?'],
    '/ojt': ['How do I fix a wrong time-in?', 'My agency has its own MOA. What do I do?'],
    '/approvals': ['How do I let a student go over the unit limit?', 'Can I approve many requests at once?'],
    '/pre-authorization': ['How do I pre-authorize several students?'],
    '/faculty-load': ['Why does generation ask for faculty load first?'],
    '/scheduling/generate': ['Why does generation ask for faculty load first?', 'How does the schedule avoid conflicts?'],
    '/clearance/queue': ['How do I put a student on hold?'],
    '/clearance/overview': ['Why can’t I see another office’s notes?'],
    '/academic-records': ['Where is Close the term?'],
    '/role-access': ['How do I change what a role can use?']
};

const storeKey = user => `sengen.owlie.${user.id ?? user.email ?? 'me'}`;

function readChat(key) {
    try {
        const saved = JSON.parse(sessionStorage.getItem(key) ?? '[]');
        return Array.isArray(saved) ? saved.filter(m => m && typeof m.text === 'string') : [];
    } catch {
        return [];
    }
}

function writeChat(key, messages) {
    try {
        if (messages.length) sessionStorage.setItem(key, JSON.stringify(messages.slice(-40)));
        else sessionStorage.removeItem(key);
    } catch {
        // Storage blocked: the conversation simply ends with the page.
    }
}

// Pages everyone signed in has, whatever their role, with the name and icon their button shows.
const COMMON_PAGES = [
    { to: '/', label: 'Dashboard', icon: 'dashboard' },
    { to: '/notifications', label: 'Notifications', icon: 'bell' },
    { to: '/profile', label: 'Profile settings', icon: 'user' },
    { to: '/settings', label: 'Settings', icon: 'sliders' },
    { to: '/help', label: 'Help & about', icon: 'help' },
    { to: '/feedback', label: 'Report a problem', icon: 'bug' }
];

const MAX_ACTIONS = 3;

/* The pages an answer links to, in the order it names them, as buttons: where the person goes to do
   the work. Only pages they can open; the same page once. */
function actionsIn(text, pages) {
    const seen = new Set();
    const out = [];
    for (const match of text.matchAll(/\[([^\]]+)\]\(([^)\s]*)\)/g)) {
        const page = pages.get(match[2]);
        if (!page || seen.has(page.to)) continue;
        seen.add(page.to);
        out.push(page);
        if (out.length === MAX_ACTIONS) break;
    }
    return out;
}

/* The buttons under an answer. The page the person is already on says so instead of reopening it. */
function Actions({ items, current, onGo }) {
    if (!items.length) return null;
    return (
        <div className="owlie-actions" role="group" aria-label="Go to the page">
            {items.map(item => item.to === current ? (
                <span key={item.to} className="owlie-action is-here">
                    <Icon name={item.icon} />
                    <span>{item.label}</span>
                    <small>You’re here</small>
                </span>
            ) : (
                <button key={item.to} type="button" className="owlie-action" onClick={() => onGo(item.to)}>
                    <Icon name={item.icon} />
                    <span>{item.label}</span>
                    <svg className="owlie-action-go" width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                        <path d="M9 6l6 6-6 6" />
                    </svg>
                </button>
            ))}
        </div>
    );
}

function Icon({ name }) {
    const d = iconPaths[name];
    if (!d) return null;
    return (
        <svg className="owlie-action-icon" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
            <path d={d} />
        </svg>
    );
}

/* "**bold**" and "[Page](/path)" inside a line. A link becomes a link only when it names a page this
   person can open; anything else (another site, "//host", a made-up page) shows as its plain words. */
function Inline({ text, pages }) {
    const parts = [];
    const pattern = /\[([^\]]+)\]\(([^)\s]*)\)|\*\*([^*]+)\*\*/g;
    let last = 0;
    for (const match of text.matchAll(pattern)) {
        if (match.index > last) parts.push(text.slice(last, match.index));
        parts.push(match[1] !== undefined
            ? (pages.has(match[2]) ? <Link key={match.index} to={match[2]}>{match[1]}</Link> : match[1])
            : <strong key={match.index}>{match[3]}</strong>);
        last = match.index + match[0].length;
    }
    if (last < text.length) parts.push(text.slice(last));
    return parts;
}

/* Owlie writes short paragraphs and lists; anything else shows as plain text. No HTML is ever inserted. */
function Reply({ text, pages }) {
    const blocks = text.split(/\n\s*\n/).map(b => b.split('\n').filter(l => l.trim()));
    return blocks.filter(b => b.length).map((lines, i) => {
        if (lines.every(l => /^\s*[-*•]\s+/.test(l))) {
            return <ul key={i}>{lines.map((l, j) => <li key={j}><Inline text={l.replace(/^\s*[-*•]\s+/, '')} pages={pages} /></li>)}</ul>;
        }
        if (lines.every(l => /^\s*\d+[.)]\s+/.test(l))) {
            return <ol key={i}>{lines.map((l, j) => <li key={j}><Inline text={l.replace(/^\s*\d+[.)]\s+/, '')} pages={pages} /></li>)}</ol>;
        }
        return <p key={i}>{lines.map((l, j) => <span key={j}>{j > 0 && <br />}<Inline text={l} pages={pages} /></span>)}</p>;
    });
}

/* The answer so far, with a link or bold that is only half written shown as its plain words, so
   "[Subject enlist" never flashes on screen as markup before the link is complete. */
function tidyLive(text) {
    let shown = text;
    const open = shown.lastIndexOf('[');
    if (open >= 0 && !/^\[[^\]]*\]\([^)\s]*\)/.test(shown.slice(open))) {
        shown = shown.slice(0, open) + (shown.slice(open).match(/^\[([^\]]*)/)?.[1] ?? '');
    }
    if ((shown.match(/\*\*/g) ?? []).length % 2) {
        const last = shown.lastIndexOf('**');
        shown = shown.slice(0, last) + shown.slice(last + 2);
    }
    return shown;
}

function OwlieWidget({ user }) {
    const [enabled, setEnabled] = useState(false);
    const [open, setOpen] = useState(false);
    const [opened, setOpened] = useState(false); // the panel stays mounted after the first open, so it can animate closed
    const key = storeKey(user);
    const [messages, setMessages] = useState(() => readChat(key));
    // Whether this person has read, on this device, what happens to what they type (RA 10173).
    const [noticed, setNoticed] = useState(() => readItem(noticeKey(user)) === NOTICE_VERSION);
    const [draft, setDraft] = useState('');
    const [pending, setPending] = useState(false);
    const [live, setLive] = useState(''); // the answer so far, while Owlie writes it
    const [failure, setFailure] = useState(null);
    const { pathname } = useLocation();
    const buttonRef = useRef(null);
    const inputRef = useRef(null);
    const listRef = useRef(null);
    const abortRef = useRef(null);
    const liveRef = useRef('');
    const navigate = useNavigate();
    // Every page this person can open, by path: links become links, and buttons, only for these.
    const pages = useMemo(() => new Map([...COMMON_PAGES, ...searchableItems(user.role)].map(i => [i.to, i])), [user.role]);

    // Whether Owlie is on: checked on load, when the Super Admin flips it, and when the tab comes back.
    useEffect(() => {
        let active = true;
        const check = () => owlieStatus()
            .then(s => { if (active) setEnabled(!!s?.enabled); })
            .catch(() => { /* leave it as it was */ });
        check();
        const onVisible = () => { if (document.visibilityState === 'visible') check(); };
        window.addEventListener(OWLIE_CHANGED, check);
        document.addEventListener('visibilitychange', onVisible);
        return () => {
            active = false;
            window.removeEventListener(OWLIE_CHANGED, check);
            document.removeEventListener('visibilitychange', onVisible);
        };
    }, []);

    // Pop-up notices sit in the same corner by default; this lifts them above the button.
    useEffect(() => {
        const root = document.documentElement;
        if (enabled) root.dataset.owlie = 'on';
        else delete root.dataset.owlie;
        return () => { delete root.dataset.owlie; };
    }, [enabled]);

    useEffect(() => { writeChat(key, messages); }, [key, messages]);

    // The newest message in view.
    useEffect(() => {
        const list = listRef.current;
        if (list) list.scrollTop = list.scrollHeight;
    }, [messages, pending, failure, open]);

    // While the answer grows, follow it, unless the person scrolled up to read.
    useEffect(() => {
        const list = listRef.current;
        if (list && live && list.scrollHeight - list.scrollTop - list.clientHeight < 96) list.scrollTop = list.scrollHeight;
    }, [live]);

    useEffect(() => () => abortRef.current?.abort(), []);

    const close = useCallback(() => {
        setOpen(false);
        buttonRef.current?.focus();
    }, []);

    const toggle = () => {
        if (open) { close(); return; }
        setOpened(true);
        setOpen(true);
        requestAnimationFrame(() => inputRef.current?.focus());
    };

    useEffect(() => {
        if (!open) return undefined;
        const onKey = e => { if (e.key === 'Escape') close(); };
        document.addEventListener('keydown', onKey);
        return () => document.removeEventListener('keydown', onKey);
    }, [open, close]);

    const send = async (conversation) => {
        abortRef.current?.abort();
        const controller = new AbortController();
        abortRef.current = controller;
        setPending(true);
        setFailure(null);
        liveRef.current = '';
        setLive('');
        try {
            const sent = conversation.slice(-SENT_TURNS).map(m => ({ role: m.role, text: m.text }));
            const answer = await streamOwlie(sent, pathname, sofar => {
                if (abortRef.current !== controller) return;
                liveRef.current = sofar;
                setLive(sofar);
            }, controller.signal);
            setMessages(current => [...current, { role: 'assistant', text: answer.reply }]);
        } catch (err) {
            if (err?.name === 'AbortError') return;
            if (err?.status === 409) { setEnabled(false); setOpen(false); return; } // turned off meanwhile
            setFailure(err?.message || 'Owlie couldn’t answer just now. Try again in a moment.');
        } finally {
            if (abortRef.current === controller) {
                abortRef.current = null;
                liveRef.current = '';
                setLive('');
                setPending(false);
            }
        }
    };

    // Stops the answer being written. What was written so far stays, marked as stopped.
    const stop = () => {
        const sofar = liveRef.current.trim();
        abortRef.current?.abort();
        abortRef.current = null;
        liveRef.current = '';
        setLive('');
        setPending(false);
        if (sofar) setMessages(current => [...current, { role: 'assistant', text: sofar, stopped: true }]);
        inputRef.current?.focus();
    };

    const ask = text => {
        const question = text.trim();
        if (!question || pending || !noticed) return;
        // Personal details come out before the question is kept or sent; the server checks again.
        const safe = redact(question.slice(0, MAX_QUESTION));
        const next = [...messages, { role: 'user', text: safe.text, redacted: safe.changed }];
        setMessages(next);
        setDraft('');
        send(next);
    };

    // Opens the page an answer points to. On a phone the panel covers the page, so it closes; on a
    // wider screen it stays open beside the page, so the person can keep following the steps.
    const go = to => {
        navigate(to);
        if (window.matchMedia('(max-width: 600px)').matches) close();
    };

    const acceptNotice = () => {
        writeItem(noticeKey(user), NOTICE_VERSION);
        setNoticed(true);
        requestAnimationFrame(() => inputRef.current?.focus());
    };

    const startOver = () => {
        abortRef.current?.abort();
        abortRef.current = null;
        liveRef.current = '';
        setLive('');
        setMessages([]);
        setFailure(null);
        setPending(false);
        inputRef.current?.focus();
    };

    if (!enabled) return null;

    const starters = [...new Set([...(PAGE_STARTERS[pathname] ?? []), ...(STARTERS[user.role] ?? STARTERS.Student)])].slice(0, 3);
    const firstName = user.firstName?.trim();
    const nearLimit = draft.length > MAX_QUESTION - 200;
    const draftHasPersonal = draft.trim() !== '' && redact(draft).changed;

    return (
        <div className="owlie">
            {opened && (
                <section
                    id="owlie-panel"
                    className={`owlie-panel${open ? ' is-open' : ''}`}
                    role="dialog"
                    aria-modal="false"
                    aria-labelledby="owlie-title"
                    aria-hidden={!open}
                    inert={!open ? true : undefined}
                >
                    <header className="owlie-head">
                        <span className="owlie-avatar" aria-hidden="true"><OwlieMark /></span>
                        <div className="owlie-head-text">
                            <h2 id="owlie-title">Owlie AI</h2>
                            <p>Help with using SEN-GEN</p>
                        </div>
                        {messages.length > 0 && (
                            <button type="button" className="owlie-head-btn" onClick={startOver}>New chat</button>
                        )}
                        <button type="button" className="owlie-icon-btn" onClick={close} aria-label="Close Owlie">
                            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden="true">
                                <path d="M6 6l12 12M18 6 6 18" />
                            </svg>
                        </button>
                    </header>

                    <div className="owlie-body" ref={listRef} aria-live="polite" aria-busy={pending}>
                        {messages.length === 0 || !noticed ? (
                            <div className="owlie-welcome">
                                <p className="owlie-hello">{firstName ? `Hi, ${firstName}!` : 'Hi!'} I’m Owlie.</p>
                                <p>Ask me how to do something in SEN-GEN: enlisting, documents, schedules, OJT, clearance, or your own work here.</p>
                                {noticed ? (
                                    <div className="owlie-starters">
                                        {starters.map(s => (
                                            <button key={s} type="button" className="owlie-starter" onClick={() => ask(s)}>{s}</button>
                                        ))}
                                    </div>
                                ) : (
                                    <div className="owlie-notice" role="region" aria-labelledby="owlie-notice-title">
                                        <p id="owlie-notice-title" className="owlie-notice-title">Before you ask</p>
                                        <ul>
                                            <li>I’m an AI. What you type is sent to Anthropic, the company behind the Claude AI service, to be answered, with your role and the page you’re on. Not your name, and not your records.</li>
                                            <li>Don’t type personal information about yourself or anyone else. SEN-GEN takes out emails, phone numbers, ID numbers and passwords before anything is sent.</li>
                                            <li>Your chat stays only in this browser tab and is erased when you sign out. SEN-GEN doesn’t save it.</li>
                                            <li>I can be wrong. For anything about your own record, ask the office in charge.</li>
                                        </ul>
                                        <p className="owlie-notice-more">
                                            More in the <a href={`${PRIVACY_URL}#ai`} {...externalLinkProps}>Privacy Policy</a>.
                                        </p>
                                        <button type="button" className="btn btn-primary btn-sm" onClick={acceptNotice}>I understand</button>
                                    </div>
                                )}
                            </div>
                        ) : (
                            <ol className="owlie-thread">
                                {messages.map((m, i) => (
                                    <li key={i} className={`owlie-msg ${m.role === 'user' ? 'is-person' : 'is-owlie'}`}>
                                        <span className="sr-only">{m.role === 'user' ? 'You said:' : 'Owlie said:'}</span>
                                        {m.role === 'user' ? <p>{m.text}</p> : <Reply text={m.text} pages={pages} />}
                                        {m.redacted && <p className="owlie-redacted">Personal details were taken out before sending.</p>}
                                        {m.stopped && <p className="owlie-stopped">Stopped</p>}
                                        {m.role !== 'user' && !m.stopped && (
                                            <Actions items={actionsIn(m.text, pages)} current={pathname} onGo={go} />
                                        )}
                                    </li>
                                ))}
                                {pending && live && (
                                    <li className="owlie-msg is-owlie is-live">
                                        <span className="sr-only">Owlie is writing:</span>
                                        <Reply text={tidyLive(live)} pages={pages} />
                                    </li>
                                )}
                                {pending && !live && (
                                    <li className="owlie-msg is-owlie owlie-typing" role="status">
                                        <span className="sr-only">Owlie is writing an answer</span>
                                        <i /><i /><i />
                                    </li>
                                )}
                            </ol>
                        )}
                        {failure && (
                            <div className="owlie-failure" role="alert">
                                <p>{failure}</p>
                                <button type="button" className="owlie-head-btn" onClick={() => send(messages)}>Try again</button>
                            </div>
                        )}
                    </div>

                    <form className="owlie-compose" onSubmit={e => { e.preventDefault(); ask(draft); }}>
                        <label htmlFor="owlie-input" className="sr-only">Ask Owlie</label>
                        <textarea
                            id="owlie-input"
                            ref={inputRef}
                            rows={1}
                            value={draft}
                            maxLength={MAX_QUESTION}
                            disabled={!noticed}
                            aria-describedby="owlie-note"
                            placeholder={noticed ? 'Ask a question' : 'Read the notice above first'}
                            onChange={e => setDraft(e.target.value)}
                            onKeyDown={e => {
                                if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) {
                                    e.preventDefault();
                                    ask(draft);
                                }
                            }}
                        />
                        {pending ? (
                            <button type="button" className="owlie-send is-stop" onClick={stop} aria-label="Stop the answer">
                                <svg width="16" height="16" viewBox="0 0 24 24" aria-hidden="true">
                                    <rect x="6" y="6" width="12" height="12" rx="2" fill="currentColor" />
                                </svg>
                            </button>
                        ) : (
                            <button type="submit" className="owlie-send" disabled={!draft.trim()} aria-label="Send">
                                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                                    <path d="M5 12h13M13 6l6 6-6 6" />
                                </svg>
                            </button>
                        )}
                    </form>
                    <p id="owlie-note" className={`owlie-note${draftHasPersonal ? ' is-warning' : ''}`} aria-live="polite">
                        {draftHasPersonal
                            ? 'That looks like personal information. It will be taken out before sending.'
                            : <>{nearLimit ? `${MAX_QUESTION - draft.length} characters left. ` : ''}Owlie can’t see your records and can be wrong. Don’t type personal information.</>}
                    </p>
                </section>
            )}

            <button
                ref={buttonRef}
                type="button"
                className={`owlie-launch${open ? ' is-open' : ''}`}
                onClick={toggle}
                aria-expanded={open}
                aria-controls={opened ? 'owlie-panel' : undefined}
                aria-label={open ? 'Close Owlie AI' : 'Ask Owlie AI for help'}
                title={open ? undefined : 'Ask Owlie'}
            >
                <OwlieMark />
            </button>
        </div>
    );
}

export default OwlieWidget;
