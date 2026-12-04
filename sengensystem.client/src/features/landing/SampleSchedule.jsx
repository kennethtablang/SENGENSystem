import { useMemo, useRef, useState } from 'react';

/* The landing page's "My class schedule" card: a small, hands-on demo of what SEN-GEN does.
   A student can drag a class (mouse or touch) or move it with the arrow keys; the card snaps it
   to the hour grid and checks it the way enlistment does, flagging any time overlap and saying in
   plain words why it would be refused. Nothing is saved or sent anywhere; Reset restores the
   original week.

   Rows are hours starting at 7:30; a block is [day 1–5, start row 1–6, span in rows]. Lab meetings
   sit in lab rooms and lectures in lecture rooms, as the scheduler places them. */

const DAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri'];
const DAY_NAMES = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'];
const ROWS = 6;
const FIRST_HOUR = 7;

const timeAt = (rowIndex) => {
    const hour = FIRST_HOUR + rowIndex;
    return `${hour > 12 ? hour - 12 : hour}:30`;
};

const INITIAL = [
    { id: 'cc101-mon', day: 1, row: 1, span: 2, subject: 'CC 101', room: 'Rm 204', tone: 'a' },
    { id: 'cc101-wed', day: 3, row: 1, span: 2, subject: 'CC 101', room: 'Rm 204', tone: 'a' },
    { id: 'cc102-tue', day: 2, row: 2, span: 3, subject: 'CC 102 Lab', room: 'ComLab 2', tone: 'b' },
    { id: 'ge1-thu', day: 4, row: 3, span: 2, subject: 'GE 1', room: 'Rm 105', tone: 'c' },
    { id: 'pe1-mon', day: 1, row: 4, span: 2, subject: 'PE 1', room: 'Gym', tone: 'd' },
    { id: 'nstp-fri', day: 5, row: 1, span: 2, subject: 'NSTP 1', room: 'Rm 110', tone: 'c' },
    { id: 'ge4-wed', day: 3, row: 5, span: 2, subject: 'GE 4', room: 'Rm 105', tone: 'd' },
    { id: 'cc102-fri', day: 5, row: 4, span: 3, subject: 'CC 102 Lab', room: 'ComLab 2', tone: 'b' }
];

const DEFAULT_HINT = 'Drag a class to a new time to see how SEN-GEN checks for conflicts.';

function overlaps(a, b) {
    return a.id !== b.id && a.day === b.day && a.row < b.row + b.span && b.row < a.row + a.span;
}

function findConflicts(blocks) {
    const ids = new Set();
    let pairs = 0;
    for (let i = 0; i < blocks.length; i++) {
        for (let j = i + 1; j < blocks.length; j++) {
            if (overlaps(blocks[i], blocks[j])) {
                ids.add(blocks[i].id);
                ids.add(blocks[j].id);
                pairs++;
            }
        }
    }
    return { ids, pairs };
}

/* Overlapping classes share their slot side by side, as in a calendar app, so neither hides the
   other: a block gets one lane per class it collides with, ordered as they appear in the week. */
function lanesFor(blocks) {
    const lanes = new Map();
    for (const b of blocks) {
        const group = blocks.filter(o => o.id === b.id || overlaps(b, o));
        lanes.set(b.id, { lane: group.indexOf(b), of: group.length });
    }
    return lanes;
}

const clampDay = (day) => Math.min(DAYS.length, Math.max(1, day));
const clampRow = (row, span) => Math.min(ROWS - span + 1, Math.max(1, row));
const timeRange = (b) => `${timeAt(b.row - 1)}–${timeAt(b.row - 1 + b.span)}`;

function SampleSchedule() {
    const [blocks, setBlocks] = useState(INITIAL);
    const [drag, setDrag] = useState(null); // { id, dx, dy, day, row } while a pointer drag is live
    const [status, setStatus] = useState({ text: DEFAULT_HINT, conflict: false });
    const gridRef = useRef(null);
    const pointer = useRef(null);

    const { ids: conflictIds, pairs } = useMemo(() => findConflicts(blocks), [blocks]);
    const lanes = useMemo(() => lanesFor(blocks), [blocks]);
    const changed = blocks !== INITIAL;

    // One grid step in px, read from the laid-out grid so it stays right at every screen width.
    function gridSteps() {
        const cs = getComputedStyle(gridRef.current);
        const cols = cs.gridTemplateColumns.split(' ').map(parseFloat);
        const rows = cs.gridTemplateRows.split(' ').map(parseFloat);
        return {
            col: cols[1] + parseFloat(cs.columnGap),
            row: rows[1] + parseFloat(cs.rowGap)
        };
    }

    function moveTo(id, day, row) {
        const next = blocks.map(b => (b.id === id ? { ...b, day, row } : b));
        const moved = next.find(b => b.id === id);
        const original = blocks.find(b => b.id === id);
        if (moved.day === original.day && moved.row === original.row) return;

        setBlocks(next);
        const clash = next.find(b => overlaps(moved, b));
        if (clash) {
            setStatus({
                conflict: true,
                text: `${moved.subject} overlaps ${clash.subject} on ${DAY_NAMES[moved.day - 1]}. SEN-GEN won’t let you enlist in both.`
            });
            return;
        }
        const remaining = findConflicts(next).pairs;
        setStatus({
            conflict: remaining > 0,
            text: `${moved.subject} now meets ${DAY_NAMES[moved.day - 1]} ${timeRange(moved)}. ` +
                (remaining > 0
                    ? `${remaining} other ${remaining === 1 ? 'conflict is' : 'conflicts are'} still on your schedule.`
                    : 'No conflicts.')
        });
    }

    function reset() {
        setBlocks(INITIAL);
        setStatus({ text: 'Your schedule is back to the original week. No conflicts.', conflict: false });
    }

    function onPointerDown(e, block) {
        if (e.button !== 0) return;
        e.currentTarget.setPointerCapture(e.pointerId);
        pointer.current = {
            id: block.id, span: block.span, day: block.day, row: block.row,
            x: e.clientX, y: e.clientY, steps: gridSteps(), dragging: false, target: null
        };
    }

    function onPointerMove(e) {
        const p = pointer.current;
        if (!p) return;
        const dx = e.clientX - p.x;
        const dy = e.clientY - p.y;
        // A few pixels of slack so a tap or click doesn't count as a move.
        if (!p.dragging && Math.hypot(dx, dy) < 5) return;
        p.dragging = true;
        p.target = {
            day: clampDay(p.day + Math.round(dx / p.steps.col)),
            row: clampRow(p.row + Math.round(dy / p.steps.row), p.span)
        };
        setDrag({ id: p.id, dx, dy, ...p.target });
    }

    function onPointerUp() {
        const p = pointer.current;
        pointer.current = null;
        setDrag(null);
        if (p?.dragging && p.target) moveTo(p.id, p.target.day, p.target.row);
    }

    function onPointerCancel() {
        pointer.current = null;
        setDrag(null);
    }

    function onKeyDown(e, block) {
        const moves = {
            ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1]
        };
        const step = moves[e.key];
        if (!step) return;
        e.preventDefault();
        moveTo(block.id, clampDay(block.day + step[0]), clampRow(block.row + step[1], block.span));
    }

    const dragged = drag && blocks.find(b => b.id === drag.id);
    const landing = dragged && { ...dragged, day: drag.day, row: drag.row };
    const dropClash = landing && blocks.find(b => overlaps(landing, b));
    const dropClashes = Boolean(dropClash);
    // While dragging, the visible line previews the drop; the live region only hears the result.
    const shown = landing
        ? {
            conflict: dropClashes,
            text: dropClash
                ? `Drop here: overlaps ${dropClash.subject} on ${DAY_NAMES[landing.day - 1]}.`
                : `Drop here: ${DAY_NAMES[landing.day - 1]} ${timeRange(landing)}.`
        }
        : status;

    return (
        <figure className="landing-week">
            <figcaption className="landing-week-head">
                <span id="week-title">My class schedule</span>
                <span className="landing-week-actions">
                    {changed && (
                        <button type="button" className="landing-week-reset" onClick={reset}>Reset</button>
                    )}
                    <span className={`landing-week-badge${pairs ? ' is-conflict' : ''}`}>
                        {pairs ? `${pairs} conflict${pairs === 1 ? '' : 's'}` : 'No conflicts'}
                    </span>
                </span>
            </figcaption>

            <div
                ref={gridRef}
                className={`landing-week-grid${drag ? ' is-dragging' : ''}`}
                role="group"
                aria-labelledby="week-title"
                aria-describedby="week-help"
            >
                {DAYS.map((d, i) => (
                    <span key={d} className="landing-week-day" style={{ gridColumn: i + 2 }} aria-hidden="true">{d}</span>
                ))}
                {Array.from({ length: ROWS }, (_, i) => (
                    <span key={i} className="landing-week-time" style={{ gridRow: i + 2 }} aria-hidden="true">{timeAt(i)}</span>
                ))}

                {dragged && (
                    <span
                        className={`landing-week-drop${dropClashes ? ' is-conflict' : ''}`}
                        style={{ gridColumn: drag.day + 1, gridRow: `${drag.row + 1} / span ${dragged.span}` }}
                        aria-hidden="true"
                    />
                )}

                {blocks.map((b, i) => {
                    const isDragging = drag?.id === b.id;
                    const inConflict = conflictIds.has(b.id);
                    const { lane, of } = lanes.get(b.id);
                    return (
                        <button
                            key={b.id}
                            type="button"
                            className={`landing-week-block tone-${b.tone}${inConflict ? ' is-conflict' : ''}${isDragging ? ' is-dragging' : ''}`}
                            style={{
                                gridColumn: b.day + 1,
                                gridRow: `${b.row + 1} / span ${b.span}`,
                                animationDelay: `${0.25 + i * 0.09}s`,
                                width: of > 1 ? `calc(100% / ${of})` : undefined,
                                marginLeft: of > 1 ? `calc(100% * ${lane} / ${of})` : undefined,
                                translate: isDragging ? `${drag.dx}px ${drag.dy}px` : undefined
                            }}
                            aria-label={`${b.subject}, ${b.room}, ${DAY_NAMES[b.day - 1]} ${timeRange(b)}${inConflict ? ', overlaps another class' : ''}`}
                            onPointerDown={e => onPointerDown(e, b)}
                            onPointerMove={onPointerMove}
                            onPointerUp={onPointerUp}
                            onPointerCancel={onPointerCancel}
                            onKeyDown={e => onKeyDown(e, b)}
                        >
                            <b>{b.subject}</b>
                            <span>{b.room}</span>
                        </button>
                    );
                })}
            </div>

            <p id="week-help" className="sr-only">Select a class and use the arrow keys to move it.</p>
            <p className={`landing-week-status${shown.conflict ? ' is-conflict' : ''}`} aria-hidden="true">
                {shown.text}
            </p>
            <p className="sr-only" aria-live="polite">{status.text === DEFAULT_HINT ? '' : status.text}</p>
        </figure>
    );
}

export default SampleSchedule;
