import { Link } from 'react-router-dom';
import logo from '../../assets/SENGENlogo.webp';
import StudentAppReleases from './StudentAppReleases';
import '../registration/registration.css';

/** /student-app — inside the signed-in student's pages. */
export default function StudentAppPage() {
    return (
        <div className="reg-page">
            <header className="reg-head"><div><h2>SEN-GEN app</h2></div></header>
            <StudentAppReleases />
        </div>
    );
}

/** /get-app — the public download page, the address to give students. */
export function GetAppPage() {
    return (
        <main className="sapp-public">
            <div className="sapp-public-inner">
                <Link to="/" className="sapp-home"><img src={logo} alt="" />SEN-GEN</Link>
                <h1>Get the student app</h1>
                <StudentAppReleases />
            </div>
        </main>
    );
}
