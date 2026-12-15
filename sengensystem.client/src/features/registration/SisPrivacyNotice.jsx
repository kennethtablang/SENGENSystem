import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { Link } from 'react-router-dom';
import { useModalFocus } from '../shell/useModalFocus';
import { CONSENT_EVENT, hasAgreed } from '../legal/consent';
import { PRIVACY_URL, externalLinkProps } from '../legal/policy';

/* Privacy and security reminders shown every time someone opens the public SIS form, before they
   type any personal data. The form needs no account, so it is the one page where anyone, on any
   device, can enter a student's personal information: the reminders are about using it safely
   (their own data, a trusted device, the real site, an inbox only they can read).

   It is a notice, not a second consent: agreement to the terms is still the checkbox at the end
   of the form. So it is not remembered between visits, and the visitor either continues or goes
   back. Esc and clicking outside do nothing, so it cannot be skipped by accident. */
function NoticeDialog({ onContinue }) {
    const dialogRef = useModalFocus({ onEscape: () => {} });
    const continueRef = useRef(null);
    const bodyRef = useRef(null);

    useEffect(() => {
        document.body.style.overflow = 'hidden';
        // The focus hook lands on the first control, the Privacy Policy link at the bottom, which
        // scrolls the text to its end on a small screen. Start on the action, and back at the top
        // so the reminders are read from the first one.
        continueRef.current?.focus({ preventScroll: true });
        if (bodyRef.current) bodyRef.current.scrollTop = 0;
        return () => { document.body.style.overflow = ''; };
    }, []);

    return createPortal(
        <div className="modal-overlay" role="presentation">
            <div
                ref={dialogRef}
                className="modal sis-notice"
                role="dialog"
                aria-modal="true"
                aria-labelledby="sis-notice-title"
                aria-describedby="sis-notice-intro"
            >
                <header className="modal-head">
                    <h2 id="sis-notice-title">Your privacy and security</h2>
                </header>

                <div className="modal-body" ref={bodyRef}>
                    <p id="sis-notice-intro">
                        The Student Information Sheet asks for your personal information. Before you
                        begin, please read these reminders to keep it private and secure.
                    </p>

                    <ol className="sis-notice-list">
                        <li>
                            <strong>Fill it out yourself.</strong> Enter only your own information,
                            with your parent or guardian if you need help. Do not register on behalf of
                            another person.
                        </li>
                        <li>
                            <strong>Use a device you trust.</strong> On a shared or public computer,
                            such as a computer laboratory or an internet café, do not let the browser
                            save what you type, and close the browser when you are done.
                        </li>
                        <li>
                            <strong>Check that this is the official site.</strong> You are on{' '}
                            <span className="sis-notice-host">{window.location.host}</span>. STI College
                            Alaminos will never ask you for this information through social media,
                            chat, or text messages.
                        </li>
                        <li>
                            <strong>Use an email address that only you can open.</strong> Your sign-in
                            details, including a temporary password, are sent to the email you enter.
                            You will be asked to change that password the first time you sign in.
                        </li>
                        <li>
                            <strong>Keep your password and registration number private.</strong> School
                            staff will never ask for your password. Do not post your registration
                            number or the confirmation email online.
                        </li>
                    </ol>

                    <p className="sis-notice-law">
                        Your information is sent over an encrypted connection, is seen only by the
                        school offices that need it, and is used only for your enrollment, under the
                        Data Privacy Act of 2012 (Republic Act No. 10173). See the{' '}
                        <a href={PRIVACY_URL} {...externalLinkProps}>Privacy Policy</a>.
                    </p>
                </div>

                <footer className="modal-foot">
                    <Link className="btn btn-ghost" to="/">Go back</Link>
                    <button ref={continueRef} type="button" className="btn btn-primary" onClick={onContinue}>
                        I understand, continue
                    </button>
                </footer>
            </div>
        </div>,
        document.body
    );
}

export default function SisPrivacyNotice() {
    const [open, setOpen] = useState(true);
    // On a first visit the site-wide Terms and Privacy pop-up is still up. Two focus-trapping dialogs
    // at once would fight over the keyboard, so this one waits until that one is agreed to.
    const [consented, setConsented] = useState(hasAgreed);

    useEffect(() => {
        if (consented) return undefined;
        const onAgree = () => setConsented(true);
        window.addEventListener(CONSENT_EVENT, onAgree);
        return () => window.removeEventListener(CONSENT_EVENT, onAgree);
    }, [consented]);

    if (!open || !consented) return null;
    return <NoticeDialog onContinue={() => setOpen(false)} />;
}
