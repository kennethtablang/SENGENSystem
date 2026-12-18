import { useState } from 'react';
import { notifySuccess, notifyError } from '../shell/notify';
import { Modal } from './shared';
import { endsNextDay } from './format';

/* A placement's weekly duty hours (INT-03), shared by the student's Agency tab and the Academic
   Head's panel: how they read, which classes they overlap, and the form that changes them. */

const DAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];

const clock = (hhmm) => {
    const [h, m] = hhmm.split(':').map(Number);
    return `${h % 12 || 12}:${String(m).padStart(2, '0')} ${h < 12 ? 'AM' : 'PM'}`;
};

/** Days with the same hours on one line: "Mon, Tue, Wed 8:00 AM – 5:00 PM". */
export function DutyHours({ schedule }) {
    if (schedule.length === 0) return <span className="sx-muted">No fixed duty hours entered.</span>;
    const groups = new Map();
    for (const d of schedule) {
        const hours = `${clock(d.start)} – ${clock(d.end)}${d.end <= d.start ? ' (next day)' : ''}`;
        groups.set(hours, [...(groups.get(hours) ?? []), d.day.slice(0, 3)]);
    }
    return [...groups].map(([hours, days]) => <div key={hours}><strong>{days.join(', ')}</strong> {hours}</div>);
}

export function DutyOverlaps({ overlaps, children }) {
    if (!overlaps?.length) return null;
    return (
        <div className="sx-note is-danger">
            {children}
            <ul className="sx-overlaps">{overlaps.map(o => <li key={o}>{o}</li>)}</ul>
        </div>
    );
}

/** `save(days)` sends the schedule; the window stays open when it is refused. */
export function DutyScheduleModal({ schedule, save, onClose, onSaved }) {
    const [days, setDays] = useState(() => Object.fromEntries(schedule.map(d => [d.day, { start: d.start, end: d.end }])));
    const [busy, setBusy] = useState(false);

    // A newly ticked day starts with the hours of the last one above it: most weeks repeat.
    function toggle(day) {
        setDays(current => {
            const next = { ...current };
            if (next[day]) {
                delete next[day];
            } else {
                const above = DAYS.slice(0, DAYS.indexOf(day)).reverse().find(d => next[d]);
                next[day] = above ? { ...next[above] } : { start: '08:00', end: '17:00' };
            }
            return next;
        });
    }

    const set = (day, key) => (e) => setDays(c => ({ ...c, [day]: { ...c[day], [key]: e.target.value } }));

    async function submit() {
        setBusy(true);
        try {
            const result = await save(DAYS.filter(d => days[d]).map(d => ({ day: d, ...days[d] })));
            notifySuccess(result.message);
            onSaved();
        } catch (err) {
            notifyError(err.message);
            setBusy(false);
        }
    }

    return (
        <Modal title="Weekly duty schedule" onClose={onClose}
            footer={<>
                <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
                <button type="button" className="btn btn-primary" disabled={busy} onClick={submit}>Save schedule</button>
            </>}>
            <p className="modal-hint">
                Tick the days on duty and enter the hours agreed with the agency. Leave every day unticked if there are no fixed hours.
            </p>
            <ul className="sx-week">
                {DAYS.map(day => (
                    <li key={day}>
                        <label className="sx-check">
                            <input type="checkbox" checked={!!days[day]} onChange={() => toggle(day)} />
                            {day}
                        </label>
                        {days[day] && (
                            <span className="sx-week-hours">
                                <input type="time" aria-label={`${day} start`} value={days[day].start} onChange={set(day, 'start')} />
                                <span>to</span>
                                <input type="time" aria-label={`${day} end`} value={days[day].end} onChange={set(day, 'end')} />
                                {endsNextDay(days[day].start, days[day].end) && <small className="sx-muted">ends the next day</small>}
                            </span>
                        )}
                    </li>
                ))}
            </ul>
        </Modal>
    );
}
