import { Link } from 'react-router-dom';
import logo from '../../assets/SENGENlogo.webp';
import { offerApp } from '../student-app/appRelease';

/* The top bar of the public pages on STI blue (the landing page and /get-app): the one brand mark,
   the full-colour logo on a white tile, then the way to the app and to sign in. The app link is left
   out inside the app and on iPhones, where there is nothing to install. */
export default function LandingNav({ appLink = true }) {
    return (
        <nav className="landing-top" aria-label="Site">
            <Link to="/" className="landing-brand" aria-label="SEN-GEN home">
                <span className="landing-brand-tile"><img src={logo} alt="" /></span>
                <span className="landing-brand-text">
                    <strong>SEN-GEN</strong>
                    <span>STI College Alaminos</span>
                </span>
            </Link>
            <div className="landing-top-links">
                {appLink && offerApp() && <Link className="landing-top-app" to="/get-app">Get the app</Link>}
                <Link className="btn btn-sm landing-top-signin" to="/login">Sign in</Link>
            </div>
        </nav>
    );
}
