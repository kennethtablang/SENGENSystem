import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { askOwlie, owlieStatus, OWLIE_CHANGED } from './api';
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

/* "**bold**" and "[Page](/path)" inside a line. Only links into SEN-GEN become links. */
function Inline({ text }) {
    const parts = [];
    const pattern = /\[([^\]]+)\]\((\/[^)\s]*)\)|\*\*([^*]+)\*\*/g;
    let last = 0;
    for (const match of text.matchAll(pattern)) {
        if (match.index > last) parts.push(text.slice(last, match.index));
        parts.push(match[1]
            ? <Link key={match.index} to={match[2]}>{match[1]}</Link>
            : <strong key={match.index}>{match[3]}</strong>);
        last = match.index + match[0].length;
    }
    if (last < text.length) parts.push(text.slice(last));
    return parts;
}

/* Owlie writes short paragraphs and lists; anything else shows as plain text. No HTML is ever inserted. */
function Reply({ text }) {
    const blocks = text.split(/\n\s*\n/).map(b => b.split('\n').filter(l => l.trim()));
    return blocks.filter(b => b.length).map((lines, i) => {
        if (lines.every(l => /^\s*[-*•]\s+/.test(l))) {
            return <ul key={i}>{lines.map((l, j) => <li key={j}><Inline text={l.replace(/^\s*[-*•]\s+/, '')} /></li>)}</ul>;
        }
        if (lines.every(l => /^\s*\d+[.)]\s+/.test(l))) {
            return <ol key={i}>{lines.map((l, j) => <li key={j}><Inline text={l.replace(/^\s*\d+[.)]\s+/, '')} /></li>)}</ol>;
        }
        return <p key={i}>{lines.map((l, j) => <span key={j}>{j > 0 && <br />}<Inline text={l} /></span>)}</p>;
    });
}

function OwlieWidget({ user }) {
    const [enabled, setEnabled] = useState(false);
    const [open, setOpen] = useState(false);
    const [opened, setOpened] = useState(false); // the panel stays mounted after the first open, so it can animate closed
    const key = storeKey(user);
    const [messages, setMessages] = useState(() => readChat(key));
    const [draft, setDraft] = useState('');
    const [pending, setPending] = useState(false);
    const [failure, setFailure] = useState(null);
    const { pathname } = useLocation();
    const buttonRef = useRef(null);
    const inputRef = useRef(null);
    const listRef = useRef(null);
    const abortRef = useRef(null);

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
        try {
            const sent = conversation.slice(-SENT_TURNS).map(m => ({ role: m.role, text: m.text }));
            const answer = await askOwlie(sent, pathname, controller.signal);
            setMessages(current => [...current, { role: 'assistant', text: answer.reply }]);
        } catch (err) {
            if (err?.name === 'AbortError') return;
            if (err?.status === 409) { setEnabled(false); setOpen(false); return; } // turned off meanwhile
            setFailure(err?.message || 'Owlie couldn’t answer just now. Try again in a moment.');
        } finally {
            if (abortRef.current === controller) {
                abortRef.current = null;
                setPending(false);
            }
        }
    };

    const ask = text => {
        const question = text.trim();
        if (!question || pending) return;
        const next = [...messages, { role: 'user', text: question.slice(0, MAX_QUESTION) }];
        setMessages(next);
        setDraft('');
        send(next);
    };

    const startOver = () => {
        abortRef.current?.abort();
        setMessages([]);
        setFailure(null);
        setPending(false);
        inputRef.current?.focus();
    };

    if (!enabled) return null;

    const starters = STARTERS[user.role] ?? STARTERS.Student;
    const firstName = user.firstName?.trim();
    const nearLimit = draft.length > MAX_QUESTION - 200;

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

                    <div className="owlie-body" ref={listRef} aria-live="polite">
                        {messages.length === 0 ? (
                            <div className="owlie-welcome">
                                <p className="owlie-hello">{firstName ? `Hi, ${firstName}!` : 'Hi!'} I’m Owlie.</p>
                                <p>Ask me how to do something in SEN-GEN: enlisting, documents, schedules, OJT, clearance, or your own work here.</p>
                                <div className="owlie-starters">
                                    {starters.map(s => (
                                        <button key={s} type="button" className="owlie-starter" onClick={() => ask(s)}>{s}</button>
                                    ))}
                                </div>
                            </div>
                        ) : (
                            <ol className="owlie-thread">
                                {messages.map((m, i) => (
                                    <li key={i} className={`owlie-msg ${m.role === 'user' ? 'is-person' : 'is-owlie'}`}>
                                        <span className="sr-only">{m.role === 'user' ? 'You said:' : 'Owlie said:'}</span>
                                        {m.role === 'user' ? <p>{m.text}</p> : <Reply text={m.text} />}
                                    </li>
                                ))}
                                {pending && (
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
                            placeholder="Ask a question"
                            onChange={e => setDraft(e.target.value)}
                            onKeyDown={e => {
                                if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) {
                                    e.preventDefault();
                                    ask(draft);
                                }
                            }}
                        />
                        <button type="submit" className="owlie-send" disabled={!draft.trim() || pending} aria-label="Send">
                            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                                <path d="M5 12h13M13 6l6 6-6 6" />
                            </svg>
                        </button>
                    </form>
                    <p className="owlie-note">
                        {nearLimit ? `${MAX_QUESTION - draft.length} characters left. ` : ''}
                        Owlie can’t see your records and can be wrong. Don’t type passwords.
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
