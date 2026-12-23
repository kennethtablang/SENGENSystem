import { useCallback, useEffect, useState } from 'react';
import { getEnrollmentStage, STAGE_EVENT } from './api';
import StageModal from './StageModal';
import './stage.css';

/* The top-bar banner: which term is active and where it sits in the enrollment cycle.
   Everyone sees it; the Academic Head and School Admin get a button that opens the phase
   control. Refreshes when any other mounted copy changes the stage. */

export default function EnrollmentTicker() {
    const [info, setInfo] = useState(null);
    const [open, setOpen] = useState(false);

    const load = useCallback(() => {
        getEnrollmentStage()
            .then(setInfo)
            .catch(() => setInfo(null)); // a banner is never worth breaking the shell over
    }, []);

    useEffect(() => {
        const timer = setTimeout(load, 0);
        window.addEventListener(STAGE_EVENT, load);
        return () => {
            clearTimeout(timer);
            window.removeEventListener(STAGE_EVENT, load);
        };
    }, [load]);

    if (!info) return <div className="shell-ticker" aria-hidden="true" />;

    if (!info.semesterId) {
        return (
            <div className="shell-ticker">
                <span className="term-rail-name">No active term</span>
            </div>
        );
    }

    // The term rail: the term, then its enrollment stages as a short track with the current one in
    // gold, so anyone can see where the term is at a glance. For the Academic Head and School Admin
    // the rail is the button that opens the stage control.
    const stages = info.stages ?? [];
    const current = stages.findIndex(s => s.value === info.stage);
    // Short enough to stay whole beside the search box; the full name is in the tooltip.
    const shortName = info.semesterName
        .replace(/\s*First Semester$/i, ', 1st sem')
        .replace(/\s*Second Semester$/i, ', 2nd sem');
    const rail = (
        <>
            <span className="term-rail-name" title={info.semesterName}>{shortName}</span>
            {stages.length > 0 && (
                <span className="term-rail-track" aria-hidden="true">
                    {stages.map((s, i) => (
                        <i
                            key={s.value}
                            className={i < current ? 'is-done' : i === current ? 'is-now' : undefined}
                            style={{ '--i': i }}
                        />
                    ))}
                </span>
            )}
            <span className="term-rail-stage">
                {info.stageLabel}
                {current >= 0 && <span className="sr-only">, stage {current + 1} of {stages.length}</span>}
            </span>
        </>
    );

    return (
        <>
            <div className="shell-ticker">
                {info.canChange ? (
                    <button
                        type="button"
                        className="term-rail term-rail-action"
                        onClick={() => setOpen(true)}
                        title={info.nextStageLabel
                            ? `Change the enrollment stage. Next: ${info.nextStageLabel}`
                            : 'Change the enrollment stage'}
                    >
                        {rail}
                        <svg className="term-rail-chevron" width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor"
                            strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                            <path d="m9 18 6-6-6-6" />
                        </svg>
                    </button>
                ) : (
                    <div className="term-rail">{rail}</div>
                )}
            </div>

            {open && (
                <StageModal
                    info={info}
                    onClose={() => setOpen(false)}
                    onChanged={load}
                />
            )}
        </>
    );
}
