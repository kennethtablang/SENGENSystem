import { Link } from 'react-router-dom';
import logo from '../../assets/SENGENlogo.webp';
import { LegalLinks } from '../legal/ConsentNotice';
import Wordmark from '../shell/Wordmark';
import './auth.css';

function AuthLayout({ children }) {
    return (
        <div className="auth-shell">
            <aside className="auth-brand">
                <img className="auth-brand-watermark" src={logo} alt="" aria-hidden="true" />
                <Link to="/" aria-label="SEN-GEN home" className="auth-brand-home">
                    <Wordmark light />
                </Link>
                <div className="auth-brand-body">
                    <h2>
                        Your enrollment at STI Alaminos,{' '}
                        <span className="text-brand">all in one place</span>.
                    </h2>
                    <p>
                        Track your requirements, choose your subjects, and get a class
                        schedule with no time conflicts. SEN&#8209;GEN checks your
                        prerequisites and unit load for you.
                    </p>
                </div>
                {/* Same order as the enrollment stages (Registration → Documents → Enlistment). */}
                <ol className="auth-pipeline" aria-label="Enrollment steps">
                    <li><i>01</i> Register</li>
                    <li><i>02</i> Submit documents</li>
                    <li><i>03</i> Enlist subjects</li>
                </ol>
            </aside>
            <div className="auth-main">
                <header className="auth-main-header">
                    <Link to="/" aria-label="SEN-GEN home">
                        <Wordmark />
                    </Link>
                </header>
                <div className="auth-form-wrap">{children}</div>
                <footer className="auth-footer">
                    <span>© 2026 STI College Alaminos</span>
                    <LegalLinks />
                    <span>Personal data handled under RA 10173</span>
                </footer>
            </div>
        </div>
    );
}

export default AuthLayout;
