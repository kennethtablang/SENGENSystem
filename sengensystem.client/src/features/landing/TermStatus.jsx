import { openNowSentence } from '../enrollment-stage/publicEnrollment';

/* The hero's live line: the current term, its enrollment stages as a track with today's stage in
   gold (the same track as the signed-in top bar), and one sentence on what students can do now.
   Nothing shows while loading, on an error, or with no term set up: the page reads fine without it,
   and a guess would be worse than nothing. */
export default function TermStatus({ enrollment }) {
    const term = enrollment.data?.term;
    if (enrollment.status !== 'ready' || !term) return null;

    const current = term.stages.findIndex(s => s.value === term.stage);
    const sentence = openNowSentence(enrollment.data);
    const anythingOpen = enrollment.data.registration.open || enrollment.data.termActivation.open;

    return (
        <section className="landing-term" aria-labelledby="term-title">
            <h2 id="term-title" className="landing-term-name">
                {term.name}
                {/* Phones have no room for every stage's name under the track: just today's. */}
                <span className="landing-term-now" aria-hidden="true">Now: {term.stageLabel}</span>
            </h2>
            <ol className="landing-term-track">
                {term.stages.map((s, i) => (
                    <li
                        key={s.value}
                        className={i < current ? 'is-done' : i === current ? 'is-current' : ''}
                        aria-current={i === current ? 'step' : undefined}
                    >
                        <span className="landing-term-bar" aria-hidden="true" />
                        <span className="landing-term-label">
                            {s.label}
                            {i === current && <span className="sr-only"> (now)</span>}
                        </span>
                    </li>
                ))}
            </ol>
            {sentence && (
                <p className={`landing-term-note${anythingOpen ? ' is-open' : ''}`}>{sentence}</p>
            )}
        </section>
    );
}
