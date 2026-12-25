import { useEffect, useRef, useState } from 'react';
import { useAuth } from '../auth/useAuth';
import { Icon } from '../shell/AppLayout';
import { searchableItems } from '../shell/nav';
import { defaultPrefs, getPrefs, savePrefs, exportPrefs } from './prefs';
import { notifyError, notifyNotice, notifySuccess } from '../shell/notify';
import { owlieSettings, saveOwlieSettings, checkOwlie, OWLIE_CHANGED } from '../owlie/api';
import { confirmAction } from '../shell/confirm';
import { askForDesktopAlerts, desktopAlertPermission, playChime } from '../notifications/alerts';
import './settings.css';
import { readItem, writeItem } from '../shell/storage';

function Segmented({ ariaLabel, value, options, onChange }) {
    return (
        <div className="seg" role="radiogroup" aria-label={ariaLabel}>
            {options.map(opt => (
                <button
                    key={opt.value}
                    type="button"
                    role="radio"
                    aria-checked={value === opt.value}
                    className={`seg-btn${value === opt.value ? ' active' : ''}`}
                    onClick={() => onChange(opt.value)}
                >
                    <span>{opt.label}</span>
                    {opt.hint && <small>{opt.hint}</small>}
                </button>
            ))}
        </div>
    );
}

function Toggle({ label, checked, onChange }) {
    return (
        <button
            type="button"
            role="switch"
            aria-checked={checked}
            aria-label={label}
            className={`switch${checked ? ' on' : ''}`}
            onClick={onChange}
        >
            <span className="switch-knob" />
        </button>
    );
}

function SettingRow({ title, desc, children }) {
    return (
        <div className="setting-row">
            <div className="setting-info">
                <strong>{title}</strong>
                <p>{desc}</p>
            </div>
            {children}
        </div>
    );
}

const TABS = [
    { id: 'appearance', label: 'Appearance', icon: 'sliders' },
    { id: 'tables', label: 'Tables', icon: 'listcheck' },
    { id: 'behavior', label: 'Behavior', icon: 'bolt' },
    { id: 'notifications', label: 'Notifications', icon: 'bell' },
    { id: 'schedule', label: 'Schedule', icon: 'calendar' },
    { id: 'device', label: 'This device', icon: 'gear' },
    // System-wide, not per device: only the Super Admin sees it (FR-HELP-01).
    { id: 'owlie', label: 'Owlie AI', icon: 'help', superAdminOnly: true }
];

/* The Super Admin's switch for Owlie AI. Off by default; turning it on shows the Owlie button to
   everyone signed in, and their questions go to the AI service the server is set up with. */
function OwlieSwitch() {
    const [state, setState] = useState(null);
    const [saving, setSaving] = useState(false);
    const [loadError, setLoadError] = useState('');
    const [checking, setChecking] = useState(false);
    const [check, setCheck] = useState(null); // { ok, message } from the last check

    useEffect(() => {
        let active = true;
        owlieSettings()
            .then(s => { if (active) setState(s); })
            .catch(err => { if (active) setLoadError(err.message); });
        return () => { active = false; };
    }, []);

    const flip = async () => {
        const turnOn = !state.enabled;
        if (turnOn) {
            const ok = await confirmAction({
                title: 'Turn on Owlie AI?',
                message: 'Everyone signed in will see the Owlie button. What they type to Owlie is sent to Anthropic’s Claude AI service, outside the Philippines, '
                    + 'to be answered, along with their role and the page they are on; never their name or student records. Emails, phone numbers, ID numbers '
                    + 'and passwords are taken out first, and each person reads a privacy notice before their first question. '
                    + 'Check with the school’s Data Protection Officer before turning it on.',
                confirmLabel: 'Turn on Owlie'
            });
            if (!ok) return;
        }
        setSaving(true);
        try {
            const result = await saveOwlieSettings(turnOn);
            setState(current => ({ ...current, enabled: result.enabled }));
            window.dispatchEvent(new Event(OWLIE_CHANGED));
            notifySuccess(result.message);
        } catch (err) {
            notifyError(err.message);
        } finally {
            setSaving(false);
        }
    };

    const runCheck = async () => {
        setChecking(true);
        try {
            setCheck(await checkOwlie());
        } catch (err) {
            setCheck({ ok: false, message: err.message });
        } finally {
            setChecking(false);
        }
    };

    return (
        <section className="card settings-card">
            <h3>Owlie AI</h3>
            <p className="settings-card-sub">
                The help assistant behind the round button at the bottom right of every page. This applies to
                everyone signed in, not only this device.
            </p>
            {loadError && <p className="alert" role="alert">{loadError}</p>}
            {state && (
                <>
                    <SettingRow
                        title="Show Owlie AI"
                        desc={state.enabled
                            ? 'On. Students and staff can ask Owlie how to use SEN-GEN.'
                            : 'Off. Nobody sees the Owlie button, and nothing is sent to the AI service.'}
                    >
                        <Toggle label="Show Owlie AI" checked={state.enabled} onChange={saving ? () => {} : flip} />
                    </SettingRow>
                    <SettingRow
                        title="Connection to the AI service"
                        desc={check
                            ? check.message
                            : state.hasKey
                                ? `A key is on the server. Owlie answers with ${state.model}. Check that it works before turning Owlie on; checking costs nothing.`
                                : 'No key found on the server. Add Owlie:ApiKey to the server settings, or set ANTHROPIC_API_KEY; until then Owlie tells people it isn’t set up.'}
                    >
                        <div className="owlie-check">
                            {check && (
                                <span className={`chip ${check.ok ? 'chip-blue' : 'chip-yellow'}`}>{check.ok ? 'Working' : 'Not working'}</span>
                            )}
                            <button type="button" className="btn btn-ghost btn-sm" onClick={runCheck} disabled={checking}>
                                {checking ? 'Checking…' : check ? 'Check again' : 'Check connection'}
                            </button>
                        </div>
                    </SettingRow>
                    <p className="settings-card-sub">
                        Owlie answers from SEN-GEN’s help guide and knows only the person’s role, the page they are on and the pages
                        they can open, plus how things stand for everyone today: the term, whether enlistment is open, the clearance
                        period and the unit limit. It never gets names or student records; emails, phone numbers, ID numbers and
                        passwords are taken out of questions, and chats are erased at sign-out. Conversations are not saved on the server. Each person can ask up
                        to {state.questionsPerWindow} questions every {state.windowMinutes} minutes.
                    </p>
                </>
            )}
        </section>
    );
}

function SettingsPage() {
    const { user } = useAuth();
    const [tab, setTab] = useState('appearance');
    const [prefs, setPrefs] = useState(getPrefs);
    const [sidebarCollapsed, setSidebarCollapsed] = useState(
        () => readItem('sengen.sidebar') === 'collapsed'
    );
    const [saved, setSaved] = useState(false);
    const savedTimer = useRef(null);

    useEffect(() => () => clearTimeout(savedTimer.current), []);

    const flashSaved = () => {
        setSaved(true);
        clearTimeout(savedTimer.current);
        savedTimer.current = setTimeout(() => setSaved(false), 1800);
    };

    const set = patch => {
        const next = { ...prefs, ...patch };
        setPrefs(next);
        savePrefs(next);
        flashSaved();
    };

    const setSidebar = collapsed => {
        writeItem('sengen.sidebar', collapsed ? 'collapsed' : 'expanded');
        window.dispatchEvent(new Event('sengen:sidebar'));
        setSidebarCollapsed(collapsed);
        flashSaved();
    };

    // Desktop alerts need the browser's permission, asked for the first time they are turned on.
    const [alertPermission, setAlertPermission] = useState(desktopAlertPermission);
    const toggleDesktopAlerts = async () => {
        if (prefs.desktopAlerts) { set({ desktopAlerts: false }); return; }
        const result = await askForDesktopAlerts();
        setAlertPermission(result);
        if (result === 'granted') set({ desktopAlerts: true });
    };
    const alertNote = {
        denied: ' This browser has blocked alerts from SEN-GEN; allow them in the browser\'s site settings first.',
        unsupported: ' This browser does not offer desktop alerts.'
    }[alertPermission] ?? '';

    const toggleNoticeSound = () => {
        if (!prefs.noticeSound) playChime(); // a sample, so the person hears what they turned on
        set({ noticeSound: !prefs.noticeSound });
    };

    const reset = () => {
        setPrefs(defaultPrefs);
        savePrefs(defaultPrefs);
        setSidebar(false);
    };

    // Pages this role can open — offered as post-sign-in landing choices.
    const landingChoices = searchableItems(user.role);

    return (
        <div className="settings-page">
            <header className="settings-head rise">
                <div>
                    <h2>Settings</h2>
                    <p>Tune how SEN-GEN looks and behaves on this device. Changes apply instantly.</p>
                </div>
                <span className={`chip chip-blue settings-saved${saved ? ' show' : ''}`} aria-live="polite">
                    {saved ? 'Preferences saved' : ''}
                </span>
            </header>

            <div className="settings-layout rise rise-1">
                <nav className="settings-tabs" aria-label="Settings sections">
                    {TABS.filter(t => !t.superAdminOnly || user.role === 'SuperAdmin').map(t => (
                        <button
                            key={t.id}
                            type="button"
                            className={`settings-tab${tab === t.id ? ' active' : ''}`}
                            aria-current={tab === t.id ? 'page' : undefined}
                            onClick={() => setTab(t.id)}
                        >
                            <Icon name={t.icon} />
                            <span>{t.label}</span>
                        </button>
                    ))}
                </nav>

                <div className="settings-panels">
                    {tab === 'appearance' && (
                        <section className="card settings-card">
                            <h3>Appearance</h3>
                            <p className="settings-card-sub">Theme, layout density, and navigation.</p>

                            <SettingRow
                                title="Theme"
                                desc="Dark keeps the STI identity on a deep navy surface. System follows your operating system's setting."
                            >
                                <Segmented
                                    ariaLabel="Theme"
                                    value={prefs.theme}
                                    onChange={theme => set({ theme })}
                                    options={[
                                        { value: 'light', label: 'Light' },
                                        { value: 'dark', label: 'Dark' },
                                        { value: 'system', label: 'System' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Interface density"
                                desc="Compact shrinks text and spacing across every page — handy when reviewing long registration or schedule tables."
                            >
                                <Segmented
                                    ariaLabel="Interface density"
                                    value={prefs.density}
                                    onChange={density => set({ density })}
                                    options={[
                                        { value: 'comfortable', label: 'Comfortable', hint: 'Default' },
                                        { value: 'compact', label: 'Compact', hint: 'Fits more' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Collapsed sidebar"
                                desc="Keep the navigation rail minimized to icons. You can still expand it any time with the chevron button."
                            >
                                <Toggle
                                    label="Collapsed sidebar"
                                    checked={sidebarCollapsed}
                                    onChange={() => setSidebar(!sidebarCollapsed)}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Accent color"
                                desc="The highlight color for buttons, links, and active items. The STI wordmark keeps its brand blue."
                            >
                                <Segmented
                                    ariaLabel="Accent color"
                                    value={prefs.accent}
                                    onChange={accent => set({ accent })}
                                    options={[
                                        { value: 'blue', label: 'STI blue' },
                                        { value: 'teal', label: 'Teal' },
                                        { value: 'violet', label: 'Violet' },
                                        { value: 'crimson', label: 'Crimson' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Text size"
                                desc="Scales every page's type up or down. Combine with Compact density to fit even more on screen."
                            >
                                <Segmented
                                    ariaLabel="Text size"
                                    value={prefs.fontScale}
                                    onChange={fontScale => set({ fontScale })}
                                    options={[
                                        { value: 'small', label: 'Small' },
                                        { value: 'medium', label: 'Medium', hint: 'Default' },
                                        { value: 'large', label: 'Large' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Corner style"
                                desc="Rounded is the STI default; Square flattens cards, inputs, and buttons for a tighter, more clerical look."
                            >
                                <Segmented
                                    ariaLabel="Corner style"
                                    value={prefs.corners}
                                    onChange={corners => set({ corners })}
                                    options={[
                                        { value: 'rounded', label: 'Rounded' },
                                        { value: 'square', label: 'Square' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="High contrast"
                                desc="Strengthens borders and secondary text for easier reading in bright rooms or on low-quality displays."
                            >
                                <Toggle
                                    label="High contrast"
                                    checked={prefs.contrast === 'high'}
                                    onChange={() => set({ contrast: prefs.contrast === 'high' ? 'normal' : 'high' })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Reduce transparency"
                                desc="Makes menus, dialogs, and cards fully opaque instead of frosted — clearer over busy tables."
                            >
                                <Toggle
                                    label="Reduce transparency"
                                    checked={prefs.transparency === 'off'}
                                    onChange={() => set({ transparency: prefs.transparency === 'off' ? 'on' : 'off' })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Typeface"
                                desc="IBM Plex Sans is the SEN-GEN typeface. System uses your device's own interface font, which some screens show more sharply."
                            >
                                <Segmented
                                    ariaLabel="Typeface"
                                    value={prefs.typeface}
                                    onChange={typeface => set({ typeface })}
                                    options={[
                                        { value: 'plex', label: 'IBM Plex Sans', hint: 'Default' },
                                        { value: 'system', label: 'System font' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Line spacing"
                                desc="Relaxed adds room between lines in paragraphs, lists, and table cells, for easier reading of long notices and records."
                            >
                                <Segmented
                                    ariaLabel="Line spacing"
                                    value={prefs.lineSpacing}
                                    onChange={lineSpacing => set({ lineSpacing })}
                                    options={[
                                        { value: 'normal', label: 'Normal', hint: 'Default' },
                                        { value: 'relaxed', label: 'Relaxed' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Underline links"
                                desc="Underlines every link inside a page, not only when you point at it, so links stand out from plain text."
                            >
                                <Toggle
                                    label="Underline links"
                                    checked={prefs.underlineLinks}
                                    onChange={() => set({ underlineLinks: !prefs.underlineLinks })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Bold focus outline"
                                desc="A heavier keyboard-focus ring, useful when navigating forms and tables entirely by keyboard."
                            >
                                <Toggle
                                    label="Bold focus outline"
                                    checked={prefs.focusRing === 'bold'}
                                    onChange={() => set({ focusRing: prefs.focusRing === 'bold' ? 'default' : 'bold' })}
                                />
                            </SettingRow>
                        </section>
                    )}

                    {tab === 'tables' && (
                        <section className="card settings-card">
                            <h3>Tables</h3>
                            <p className="settings-card-sub">How the lists of students, sections, requests, and records are shown.</p>

                            <SettingRow
                                title="Rows per page"
                                desc="How many rows a table shows when it opens. Auto keeps each table's own number. The menu under a table still changes it for that visit."
                            >
                                <Segmented
                                    ariaLabel="Rows per page"
                                    value={prefs.rowsPerPage}
                                    onChange={rowsPerPage => set({ rowsPerPage })}
                                    options={[
                                        { value: 'auto', label: 'Auto', hint: 'Default' },
                                        { value: '10', label: '10' },
                                        { value: '25', label: '25' },
                                        { value: '50', label: '50' },
                                        { value: '100', label: '100' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Striped table rows"
                                desc="Tints every other row on data tables — easier to track a student or section across wide columns."
                            >
                                <Toggle
                                    label="Striped table rows"
                                    checked={prefs.tableStripes === 'on'}
                                    onChange={() => set({ tableStripes: prefs.tableStripes === 'on' ? 'off' : 'on' })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Sticky table headers"
                                desc="Keeps column labels in view while you scroll long registration, approval, or schedule tables."
                            >
                                <Toggle
                                    label="Sticky table headers"
                                    checked={prefs.stickyHeaders === 'on'}
                                    onChange={() => set({ stickyHeaders: prefs.stickyHeaders === 'on' ? 'off' : 'on' })}
                                />
                            </SettingRow>
                        </section>
                    )}

                    {tab === 'behavior' && (
                        <section className="card settings-card">
                            <h3>Behavior</h3>
                            <p className="settings-card-sub">Motion, confirmations, and notifications.</p>

                            <SettingRow
                                title="Reduce animations"
                                desc="Turns off entrance animations, hover lifts, and other movement. Your operating system's reduced-motion setting is always honored regardless of this switch."
                            >
                                <Toggle
                                    label="Reduce animations"
                                    checked={prefs.motion === 'reduced'}
                                    onChange={() => set({ motion: prefs.motion === 'reduced' ? 'full' : 'reduced' })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Dialog animation"
                                desc={prefs.motion === 'reduced'
                                    ? 'How dialogs and confirmation boxes open and close. Reduce animations is on, so they appear and disappear without movement.'
                                    : 'How dialogs and confirmation boxes open and close. Pop grows in gently, Slide rises from below, Fade only fades, None shows them at once.'}
                            >
                                <Segmented
                                    ariaLabel="Dialog animation"
                                    value={prefs.dialogAnimation}
                                    onChange={dialogAnimation => set({ dialogAnimation })}
                                    options={[
                                        { value: 'pop', label: 'Pop', hint: 'Default' },
                                        { value: 'slide', label: 'Slide' },
                                        { value: 'fade', label: 'Fade' },
                                        { value: 'none', label: 'None' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Dialog speed"
                                desc="How quickly dialogs open and close. Press Preview to see your choice."
                            >
                                <div className="setting-controls">
                                    <button
                                        type="button"
                                        className="btn btn-ghost btn-sm"
                                        onClick={() => confirmAction({
                                            title: 'Dialog preview',
                                            message: 'This is how dialogs open and close with your settings. Close it to see the closing animation.',
                                            confirmLabel: 'Close',
                                            cancelLabel: 'Cancel'
                                        })}
                                    >
                                        Preview
                                    </button>
                                    <Segmented
                                        ariaLabel="Dialog speed"
                                        value={prefs.dialogSpeed}
                                        onChange={dialogSpeed => set({ dialogSpeed })}
                                        options={[
                                            { value: 'fast', label: 'Fast' },
                                            { value: 'normal', label: 'Normal', hint: 'Default' },
                                            { value: 'slow', label: 'Slow' }
                                        ]}
                                    />
                                </div>
                            </SettingRow>

                            <SettingRow
                                title="Confirm before deleting"
                                desc="Ask “are you sure?” before anything destructive. Turning this off makes delete buttons act immediately."
                            >
                                <Toggle
                                    label="Confirm before deleting"
                                    checked={prefs.confirmDelete}
                                    onChange={() => set({ confirmDelete: !prefs.confirmDelete })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Confirm before signing out"
                                desc="Ask for a second thought before ending your session. Turn off to sign out in one click."
                            >
                                <Toggle
                                    label="Confirm before signing out"
                                    checked={prefs.confirmSignout}
                                    onChange={() => set({ confirmSignout: !prefs.confirmSignout })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Confirm heavy actions"
                                desc="Ask before slow or bulk operations — generating a schedule or emailing document reminders to every enrollee."
                            >
                                <Toggle
                                    label="Confirm heavy actions"
                                    checked={prefs.confirmHeavy}
                                    onChange={() => set({ confirmHeavy: !prefs.confirmHeavy })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Notification position"
                                desc="Which corner the small pop-up notifications appear in."
                            >
                                <Segmented
                                    ariaLabel="Notification position"
                                    value={prefs.toastPosition}
                                    onChange={toastPosition => set({ toastPosition })}
                                    options={[
                                        { value: 'top-right', label: 'Top right' },
                                        { value: 'bottom-right', label: 'Bottom right' },
                                        { value: 'bottom-left', label: 'Bottom left' },
                                        { value: 'top-center', label: 'Top center' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Countdown bar"
                                desc="The thin bar along the bottom of a pop-up that shows how long it stays. Pointing at a pop-up pauses it either way."
                            >
                                <Toggle
                                    label="Countdown bar"
                                    checked={prefs.toastProgress}
                                    onChange={() => set({ toastProgress: !prefs.toastProgress })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Notification duration"
                                desc="How long the small pop-up notifications stay on screen after a save, delete, or error."
                            >
                                <Segmented
                                    ariaLabel="Notification duration"
                                    value={prefs.toastDuration}
                                    onChange={toastDuration => set({ toastDuration })}
                                    options={[
                                        { value: 'short', label: 'Short', hint: '2 s' },
                                        { value: 'normal', label: 'Normal', hint: '3.5 s' },
                                        { value: 'long', label: 'Long', hint: '6 s' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Keyboard shortcuts"
                                desc="Press Ctrl+K, or / when you are not typing in a box, to jump to “Find a function” at the top of every page."
                            >
                                <Toggle
                                    label="Keyboard shortcuts"
                                    checked={prefs.shortcuts}
                                    onChange={() => set({ shortcuts: !prefs.shortcuts })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Start page after sign-in"
                                desc="The page SEN-GEN opens right after you sign in on this device."
                            >
                                <select
                                    aria-label="Start page after sign-in"
                                    value={prefs.landing}
                                    onChange={e => set({ landing: e.target.value })}
                                >
                                    {landingChoices.map(item => (
                                        <option key={item.to} value={item.to}>{item.label}</option>
                                    ))}
                                </select>
                            </SettingRow>
                        </section>
                    )}

                    {tab === 'notifications' && (
                        <section className="card settings-card">
                            <h3>Notifications</h3>
                            <p className="settings-card-sub">The bell, the sidebar number badges, and how they refresh.</p>

                            <SettingRow
                                title="Show number badges"
                                desc="The unread count on the bell and the pending-work counts beside sidebar functions. Turn off for a quieter, number-free rail."
                            >
                                <Toggle
                                    label="Show number badges"
                                    checked={prefs.showBadges}
                                    onChange={() => set({ showBadges: !prefs.showBadges })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Refresh frequency"
                                desc="How often the bell and badges poll for updates. Live pushes still arrive instantly; this is the fallback cadence."
                            >
                                <Segmented
                                    ariaLabel="Refresh frequency"
                                    value={prefs.bellRefresh}
                                    onChange={bellRefresh => set({ bellRefresh })}
                                    options={[
                                        { value: 'realtime', label: 'Frequent', hint: '20 s' },
                                        { value: 'normal', label: 'Normal', hint: '1 min' },
                                        { value: 'relaxed', label: 'Relaxed', hint: '5 min' }
                                    ]}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Mark read on open"
                                desc="Opening a notice from the bell clears its unread dot automatically. Turn off to mark notices read yourself."
                            >
                                <Toggle
                                    label="Mark read on open"
                                    checked={prefs.markReadOnOpen}
                                    onChange={() => set({ markReadOnOpen: !prefs.markReadOnOpen })}
                                />
                            </SettingRow>

                            <SettingRow
                                title="Pop-up for new notices"
                                desc="When a notice arrives while SEN-GEN is on screen, it also appears as a pop-up with its title and text. Click it to open the notice."
                            >
                                <div className="setting-controls">
                                    <button
                                        type="button"
                                        className="btn btn-ghost btn-sm"
                                        onClick={() => notifyNotice(
                                            { id: `sample-${Date.now()}`, title: 'Sample notice', body: 'New notices look like this while SEN-GEN is open.' },
                                            () => { }
                                        )}
                                    >
                                        Preview
                                    </button>
                                    <Toggle
                                        label="Pop-up for new notices"
                                        checked={prefs.noticePopups}
                                        onChange={() => set({ noticePopups: !prefs.noticePopups })}
                                    />
                                </div>
                            </SettingRow>

                            <SettingRow
                                title="Sound for new notices"
                                desc="A short, soft chime when a new notice arrives while SEN-GEN is open. Turning it on plays a sample."
                            >
                                <div className="setting-controls">
                                    {prefs.noticeSound && (
                                        <button type="button" className="btn btn-ghost btn-sm" onClick={playChime}>
                                            Play sample
                                        </button>
                                    )}
                                    <Toggle
                                        label="Sound for new notices"
                                        checked={prefs.noticeSound}
                                        onChange={toggleNoticeSound}
                                    />
                                </div>
                            </SettingRow>

                            <SettingRow
                                title="Desktop alerts"
                                desc={`Shows a notice as an alert on your computer or phone when SEN-GEN is open in a tab you are not looking at. Your browser asks for permission the first time.${alertNote}`}
                            >
                                <Toggle
                                    label="Desktop alerts"
                                    checked={prefs.desktopAlerts && alertPermission === 'granted'}
                                    onChange={toggleDesktopAlerts}
                                />
                            </SettingRow>
                        </section>
                    )}

                    {tab === 'schedule' && (
                        <section className="card settings-card">
                            <h3>Schedule display</h3>
                            <p className="settings-card-sub">How times read on the timetable calendars and class lists.</p>

                            <SettingRow
                                title="Time format"
                                desc="Applies to My schedule, the Schedule board, and day-by-day class lists."
                            >
                                <Segmented
                                    ariaLabel="Time format"
                                    value={prefs.timeFormat}
                                    onChange={timeFormat => set({ timeFormat })}
                                    options={[
                                        { value: '24h', label: '24-hour', hint: '13:00' },
                                        { value: '12h', label: '12-hour', hint: '1:00 PM' }
                                    ]}
                                />
                            </SettingRow>
                        </section>
                    )}

                    {tab === 'owlie' && user.role === 'SuperAdmin' && <OwlieSwitch />}

                    {tab === 'device' && (
                        <section className="card settings-card">
                            <h3>This device</h3>
                            <p className="settings-card-sub">
                                Preferences are saved in this browser only — they do not follow your account to other
                                computers. Your name, email, and password live in <a href="/profile">Profile settings</a>.
                            </p>
                            <div className="settings-actions">
                                <button
                                    type="button"
                                    className="btn btn-ghost"
                                    onClick={() => { exportPrefs(); notifySuccess('Preferences downloaded.'); }}
                                >
                                    Export preferences
                                </button>
                                <button type="button" className="btn btn-ghost" onClick={reset}>
                                    Reset to defaults
                                </button>
                            </div>
                        </section>
                    )}
                </div>
            </div>
        </div>
    );
}

export default SettingsPage;
