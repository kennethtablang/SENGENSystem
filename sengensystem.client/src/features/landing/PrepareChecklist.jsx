import { useState } from 'react';
import { useTabGlide } from '../shell/useTabGlide';

/* "What to prepare", from the Registrar's live requirement catalog: the student picks new student
   or transferee and their program, and gets exactly the papers asked of them, in the catalog's
   order. Papers the Admission Office needs before pre-authorization are marked, because those are
   the ones that hold up choosing subjects. The parent shows the fixed list instead when the
   catalog can't be read. */

const TYPES = [
    { value: 'new', label: 'New student' },
    { value: 'transferee', label: 'Transferee' }
];

export const NEEDED_TO_ENLIST = 'Needed before you choose subjects';

function Choice({ name, legend, options, value, onChange }) {
    const glide = useTabGlide();
    return (
        <fieldset className="landing-choice-group">
            <legend>{legend}</legend>
            <div className="landing-choice" ref={glide}>
                {options.map(o => (
                    <label key={o.value} className={o.value === value ? 'active' : ''} title={o.title}>
                        <input
                            type="radio"
                            className="sr-only"
                            name={name}
                            value={o.value}
                            checked={o.value === value}
                            onChange={() => onChange(o.value)}
                        />
                        {o.label}
                    </label>
                ))}
            </div>
        </fieldset>
    );
}

export default function PrepareChecklist({ programs, requirements }) {
    const [type, setType] = useState('new');
    const [program, setProgram] = useState(programs[0]?.code ?? '');

    const chosen = programs.find(p => p.code === program);
    const papers = requirements.filter(r =>
        r.programs.includes(program) && (type === 'new' ? r.newStudents : r.transferees));

    return (
        <div className="landing-checklist">
            <div className="landing-checklist-pick">
                <Choice name="prepare-type" legend="I’m a" options={TYPES} value={type} onChange={setType} />
                <Choice
                    name="prepare-program"
                    legend="In the program"
                    options={programs.map(p => ({ value: p.code, label: p.code, title: p.name }))}
                    value={program}
                    onChange={setProgram}
                />
            </div>

            <div className="landing-checklist-list">
                <h3 aria-live="polite">
                    {papers.length} {papers.length === 1 ? 'paper' : 'papers'} for {type === 'new' ? 'a new student' : 'a transferee'} in {chosen?.name ?? program}
                </h3>
                {papers.length === 0 ? (
                    <p className="landing-checklist-empty">
                        Nothing is listed for this program yet. Ask the Admission Office what to bring.
                    </p>
                ) : (
                    <ul>
                        {papers.map(r => (
                            <li key={r.name}>
                                <span className="landing-checklist-name">{r.name}</span>
                                {r.neededToEnlist && <span className="landing-checklist-tag">{NEEDED_TO_ENLIST}</span>}
                                {r.description && <span className="landing-checklist-detail">{r.description}</span>}
                            </li>
                        ))}
                    </ul>
                )}
            </div>
        </div>
    );
}
