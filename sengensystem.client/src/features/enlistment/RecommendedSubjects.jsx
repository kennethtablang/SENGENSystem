import { Link } from 'react-router-dom';
import { hhmm } from '../scheduling/calendarUtils';
import { useTableControls } from '../shell/useTableControls';
import { SortHeader, Pagination } from '../shell/tableControls';

/* FR-ENL-24/25: what the student should enroll in this term, worked out from their curriculum (and a
   transferee's credit evaluation), with one class picked for each so that none overlap. They can ask for
   all of them at once or reserve them one by one. The server checks every seat again either way. */

const STATUS = {
    Approved: { chip: 'chip chip-green', label: 'Enrolled' },
    Requested: { chip: 'chip chip-yellow', label: 'Awaiting approval' },
    Ready: { chip: 'chip chip-blue', label: 'Recommended' },
    Locked: { chip: 'chip chip-muted', label: 'Not yet' },
    NoClass: { chip: 'chip chip-muted', label: 'No class yet' },
    Full: { chip: 'chip chip-muted', label: 'Full' },
    Conflict: { chip: 'chip chip-muted', label: 'Overlaps' },
    OverUnits: { chip: 'chip chip-muted', label: 'Over the limit' }
};

const subjects = n => `${n} ${n === 1 ? 'subject' : 'subjects'}`;

function Standing({ data }) {
    return (
        <p className="enl-standing">
            <span className={data.irregular ? 'chip chip-yellow' : 'chip chip-blue'}>
                {data.irregular ? 'Irregular student' : 'Regular student'}
            </span>
            {data.irregular
                ? `You transferred from another school, so your subjects come from the Registrar’s credit evaluation${
                    data.waitingForEvaluation ? '.' : `: ${subjects(data.creditedSubjects)} (${data.creditedUnits} units) credited.`}`
                : 'You take the subjects of your curriculum in order, with one block.'}
            {data.unitLimit != null && (
                <span className="enl-unit-limit">
                    {data.unitOverload
                        ? `The Registrar allowed you up to ${data.unitLimit} units this term; you have ${data.heldUnits}.`
                        : `You may take up to ${data.unitLimit} units this term; you have ${data.heldUnits}. For more, ask the Registrar for an overload.`}
                </span>
            )}
        </p>
    );
}

export default function RecommendedSubjects({ data, plan, eligible, autoApprove, busyId, onBlock, onEnrollAll, onReserve }) {
    const table = useTableControls(data.subjects, {
        columns: { code: s => s.code, units: s => s.units, status: s => STATUS[s.status]?.label },
        initialPageSize: 50
    });

    if (data.waitingForEvaluation) {
        return (
            <section className="card enl-plan">
                <header className="enl-plan-head"><h3>Your recommended subjects</h3></header>
                <Standing data={data} />
                <p className="enl-plan-sub">
                    Your list appears here once the Registrar finishes the evaluation. You can follow it
                    in <Link to="/my-subjects">My subjects</Link>.
                </p>
            </section>
        );
    }

    const ready = data.subjects.filter(s => s.status === 'Ready');
    const readyUnits = ready.reduce((sum, s) => sum + s.units, 0);
    const units = data.subjects.reduce((sum, s) => sum + s.units, 0);

    return (
        <section className="card enl-plan">
            <header className="enl-plan-head">
                <div>
                    <h3>Your recommended subjects</h3>
                    <p className="enl-plan-sub">
                        {plan.programName || plan.programCode} · {plan.yearLevelLabel} · {plan.termLabel} · <Link to="/my-subjects">See your whole curriculum</Link>
                    </p>
                </div>
                <span className="chip chip-blue">{subjects(data.subjects.length)} · {units} units</span>
            </header>
            <Standing data={data} />

            {ready.length > 0 && (
                <div className="enl-block">
                    <div className="enl-block-text">
                        <strong>{subjects(ready.length)} ready, {readyUnits} units, no overlapping classes</strong>
                        <span>
                            {!eligible
                                ? 'You can enroll once you are cleared to enlist.'
                                : autoApprove
                                    ? 'Your seats are confirmed at once and appear in My schedule.'
                                    : 'The Registrar approves your seats. Your classes then appear in My schedule.'}
                        </span>
                    </div>
                    {data.blocks.length > 1 && (
                        <label className="enl-block-pick">
                            Preferred block
                            <select value={data.block ?? ''} disabled={busyId !== null} onChange={e => onBlock(e.target.value)}>
                                {data.blocks.map(b => <option key={b.block} value={b.block}>{b.label}</option>)}
                            </select>
                        </label>
                    )}
                    <button className="btn btn-primary" type="button" disabled={busyId !== null || !eligible}
                        onClick={() => onEnrollAll(ready.map(s => s.class.sectionId))}>
                        {busyId === 'all' ? 'Enrolling…' : ready.length === 1 ? 'Enroll in this subject' : `Enroll in all ${ready.length} subjects`}
                    </button>
                </div>
            )}

            {data.subjects.length > 0 && (
                <div className="enl-table-wrap">
                    <table className="enl-table enl-rec">
                        <thead>
                            <tr>
                                <SortHeader label="Subject" sortKey="code" sort={table.sort} onSort={table.toggleSort} />
                                <SortHeader label="Units" sortKey="units" sort={table.sort} onSort={table.toggleSort} />
                                <th>Class and time</th>
                                <SortHeader label="Status" sortKey="status" sort={table.sort} onSort={table.toggleSort} />
                                <th></th>
                            </tr>
                        </thead>
                        <tbody>
                            {table.pageRows.map(s => {
                                const status = STATUS[s.status] ?? STATUS.Ready;
                                return (
                                    <tr key={s.subjectId}>
                                        <td>
                                            <strong>{s.code}</strong>
                                            {s.isRepeat && <span className="chip chip-yellow enl-back-chip">Take again</span>}
                                            {s.isBackSubject && !s.isRepeat && (
                                                <span className="chip chip-muted enl-back-chip">From year {s.yearLevel}</span>
                                            )}
                                            <span className="enl-subject-title">{s.title}</span>
                                            <span className="enl-rec-why">{s.reason}</span>
                                        </td>
                                        <td>{s.units}<span className="enl-rec-units"> {s.units === 1 ? 'unit' : 'units'}</span></td>
                                        <td>
                                            {s.class ? (
                                                <>
                                                    <span className="enl-mono">{s.class.sectionCode}</span>
                                                    {s.class.otherBlock && s.status === 'Ready' && (
                                                        <span className="chip chip-muted enl-back-chip">Block {s.class.block}</span>
                                                    )}
                                                    {s.class.meetings.map((m, i) => (
                                                        <span className="enl-rec-meeting" key={i}>
                                                            {m.day.slice(0, 3)} {hhmm(m.startMinutes)}–{hhmm(m.endMinutes)} · {m.room}
                                                        </span>
                                                    ))}
                                                </>
                                            ) : <span className="enl-rec-why">{s.note}</span>}
                                        </td>
                                        <td><span className={status.chip}>{status.label}</span></td>
                                        <td>
                                            {s.status === 'Ready' && (
                                                <button className="btn btn-sm" type="button" disabled={busyId !== null || !eligible}
                                                    aria-label={`Reserve a seat in ${s.code}`}
                                                    onClick={() => onReserve({ sectionId: s.class.sectionId })}>
                                                    {busyId === s.class.sectionId ? 'Reserving…' : 'Reserve seat'}
                                                </button>
                                            )}
                                        </td>
                                    </tr>
                                );
                            })}
                        </tbody>
                    </table>
                    <Pagination {...table} />
                </div>
            )}

            {data.noResult.length > 0 && (
                <p className="enl-rec-note">
                    <strong>No result on your record:</strong> {data.noResult.join(', ')}. If you have not taken one of
                    these, ask the Registrar to add it to your list.
                </p>
            )}
        </section>
    );
}
