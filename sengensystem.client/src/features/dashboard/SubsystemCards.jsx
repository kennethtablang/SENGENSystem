import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { getSubsystemCards } from './api';
import { Meter } from './charts';
import { isTurnedOff } from '../shell/nav';

/* What one subsystem (OJT Monitoring or Student Clearance) has for the person signed in, on that
   subsystem's overview page. The server decides the cards, so a role with nothing there shows
   nothing. A failure hides the row: the rest of the page does not depend on it. */
export default function SubsystemCards({ subsystem, title = 'Right now', refreshTick = 0, children }) {
    const [cards, setCards] = useState([]);

    useEffect(() => {
        let active = true;
        getSubsystemCards(subsystem)
            .then(data => { if (active) setCards(data.cards.filter(c => !isTurnedOff(c.to.split('?')[0]))); })
            .catch(() => {});
        return () => { active = false; };
    }, [subsystem, refreshTick]);

    if (cards.length === 0 && !children) return null;
    return (
        <section className="dash-subsystems" aria-label={title}>
            <h3>{title}</h3>
            <div className="dash-grid">
                {cards.map(card => (
                    <Link className={`card dash-tile${card.needsYou ? ' needs-you' : ''}`} to={card.to} key={card.title}>
                        <h3>{card.title}</h3>
                        <strong className="dash-tile-value">{card.value}</strong>
                        {card.percent != null && <Meter pct={card.percent} />}
                        <p>{card.detail}</p>
                    </Link>
                ))}
                {children}
            </div>
        </section>
    );
}
