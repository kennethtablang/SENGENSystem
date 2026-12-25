import PhoneShowcase from '../student-app/PhoneShowcase';
import AppDownload from '../student-app/AppDownload';
import { useAppRelease } from '../student-app/appRelease';
import '../student-app/appPromo.css';

/* The landing page's case for the Android app: what students do with it during enrollment, the
   download, and a drawn phone showing their enrollment and today's classes. It is a blue panel on the white body, the one place below
   the hero that uses the hero's colours, so it reads as a separate thing to get. */

const FEATURES = [
    {
        icon: 'M9 12l2 2 4-4M21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0Z',
        title: 'Follow your enrollment',
        body: 'See where your registration is, which documents the Admission Office has received, and what to do next.'
    },
    {
        icon: 'M4 6h16M4 12h10M4 18h7M17 15l2 2 4-4',
        title: 'Choose your subjects',
        body: 'Enlist in sections from your phone. SEN-GEN checks for time conflicts before you confirm.'
    },
    {
        icon: 'M7 3v3m10-3v3M4 9h16M5 5h14a1 1 0 0 1 1 1v13a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1Z',
        title: 'See your class schedule',
        body: 'Your week with rooms and times, a tap from your home screen.'
    },
    {
        icon: 'M20 11a8 8 0 0 0-14.9-3M4 5v3h3m-3 5a8 8 0 0 0 14.9 3M20 19v-3h-3',
        title: 'Stays up to date',
        body: 'It installs new versions by itself, and files you download save to the SEN-GEN folder in Downloads.'
    }
];

export default function AppSection() {
    const release = useAppRelease();
    return (
        <section className="landing-app-band" aria-labelledby="app-title">
            <div className="landing-app-copy">
                <h2 id="app-title">The SEN-GEN app for Android</h2>
                <p className="landing-app-lede">
                    Your student account in an app: follow your enrollment and your classes from
                    your phone. For student accounts only.
                </p>
                <ul className="landing-app-features">
                    {FEATURES.map(f => (
                        <li key={f.title}>
                            <svg viewBox="0 0 24 24" aria-hidden="true" focusable="false"><path d={f.icon} /></svg>
                            <div>
                                <h3>{f.title}</h3>
                                <p>{f.body}</p>
                            </div>
                        </li>
                    ))}
                </ul>
                <AppDownload release={release} installLink />
            </div>
            <div className="landing-app-visual">
                <PhoneShowcase />
            </div>
        </section>
    );
}
