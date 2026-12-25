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
