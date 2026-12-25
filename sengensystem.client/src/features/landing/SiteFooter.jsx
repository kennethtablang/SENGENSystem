import { Link } from 'react-router-dom';
import logo from '../../assets/SENGENlogo.webp';
import Wordmark from '../shell/Wordmark';
import { PRIVACY_URL, TERMS_URL, externalLinkProps } from '../legal/policy';
import { offerApp } from '../student-app/appRelease';

/* The full public footer: solid STI blue on the white-on-blue timetable grid, gold top rule.
   Campus contact details are the ones the school supplied (2026-12-04); keep them in this one
   place so a change of number or address is a one-file edit. Self-contained so other public
   pages can reuse it; its styles live in landing.css. */
const CAMPUS = {
    name: 'STI College Alaminos',
    address: ['8 Marcos Avenue', 'Alaminos City, 2404 Pangasinan'],
    phone: { display: '(075) 540-9198', international: '+63 75 540 9198', tel: '+63755409198' },
    email: 'academic.head@alaminos.sti.edu',
    website: { label: 'sti.edu/campuses/alaminos', url: 'https://www.sti.edu/campuses/alaminos' },
    facebook: { label: 'STI College Alaminos on Facebook', url: 'https://www.facebook.com/alaminos.sti.edu/' }
};

// Small line icons (24px grid, stroked) so each contact line can be found at a glance.
const ICONS = {
    pin: 'M12 21s-7-6.2-7-11.5A7 7 0 0 1 19 9.5C19 14.8 12 21 12 21Zm0-9a2.5 2.5 0 1 0 0-5 2.5 2.5 0 0 0 0 5Z',
    phone: 'M5 4h4l2 5-2.5 1.5a11 11 0 0 0 5 5L15 13l5 2v4a2 2 0 0 1-2 2A16 16 0 0 1 3 6a2 2 0 0 1 2-2Z',
    mail: 'M4 6h16v12H4zM4 7l8 6 8-6',
    globe: 'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18Zm-9 9h18M12 3c2.5 2.6 3.8 5.6 3.8 9s-1.3 6.4-3.8 9c-2.5-2.6-3.8-5.6-3.8-9S9.5 5.6 12 3Z',
    chat: 'M4 5h16v11H9l-5 4V5Z'
};

function Icon({ name }) {
    return (
        <svg className="site-footer-icon" width="18" height="18" viewBox="0 0 24 24" fill="none"
            stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round"
            aria-hidden="true">
            <path d={ICONS[name]} />
        </svg>
    );
}

function SiteFooter({ appLink = true }) {
    return (
        <footer className="site-footer">
            <img className="site-footer-mark" src={logo} alt="" aria-hidden="true" />
            <div className="site-footer-inner">
                <div className="site-footer-brand">
                    <Link to="/" aria-label="SEN-GEN home"><Wordmark light /></Link>
                    <p>Online enrollment for students of {CAMPUS.name}.</p>
                    <address className="site-footer-line">
                        <Icon name="pin" />
                        <span>
                            {CAMPUS.address.map((line, i) => (
                                <span key={line}>{i > 0 && <br />}{line}</span>
                            ))}
                        </span>
                    </address>
                </div>

                <nav className="site-footer-col" aria-labelledby="footer-enroll">
                    <h2 id="footer-enroll">Enroll</h2>
                    <ul>
                        <li><Link to="/register-sis">Register as a new student</Link></li>
                        <li><Link to="/term-activation">Activate your term</Link></li>
                        <li><Link to="/login">Sign in</Link></li>
                        {appLink && offerApp() && <li><Link to="/get-app">Get the Android app</Link></li>}
                    </ul>
                </nav>

                <nav className="site-footer-col" aria-labelledby="footer-help">
                    <h2 id="footer-help">Account help</h2>
                    <ul>
                        <li><Link to="/forgot-password">Reset your password</Link></li>
                        <li><a href={TERMS_URL} {...externalLinkProps}>Terms and Conditions</a></li>
                        <li><a href={PRIVACY_URL} {...externalLinkProps}>Privacy Policy</a></li>
                    </ul>
                </nav>

                <div className="site-footer-col" id="contact">
                    <h2 id="footer-contact">Contact the campus</h2>
                    <ul className="site-footer-contact" aria-labelledby="footer-contact">
                        <li className="site-footer-line">
                            <Icon name="phone" />
                            <span>
                                <a href={`tel:${CAMPUS.phone.tel}`}>{CAMPUS.phone.display}</a>
                                <small>{CAMPUS.phone.international}</small>
                            </span>
                        </li>
                        <li className="site-footer-line">
                            <Icon name="mail" />
                            <a href={`mailto:${CAMPUS.email}`}>{CAMPUS.email}</a>
                        </li>
                        <li className="site-footer-line">
                            <Icon name="globe" />
                            <a href={CAMPUS.website.url} {...externalLinkProps}>{CAMPUS.website.label}</a>
                        </li>
                        <li className="site-footer-line">
                            <Icon name="chat" />
                            <a href={CAMPUS.facebook.url} {...externalLinkProps}>{CAMPUS.facebook.label}</a>
                        </li>
                    </ul>
                </div>
            </div>

            <div className="site-footer-bar">
                <span>© 2026 {CAMPUS.name}</span>
                <span>Personal data is handled under the Data Privacy Act of 2012 (RA 10173).</span>
            </div>
        </footer>
    );
}

export default SiteFooter;
