/* Ready-made reasons for the staff boxes of SEN-GEN's enrollment pages: one click fills the box instead of
   typing. OJT and clearance have their own (features/ojt/ojtNoteTexts.js, features/clearance/noteTexts.js). */

export const QUICK_REASONS = {
    rejectSeat: [
        { title: 'Section full', message: 'The section is full. Please request another section of this subject.' },
        { title: 'Schedule conflict', message: 'This class overlaps another class you hold. Choose a section at a different time.' },
        { title: 'Prerequisite not passed', message: 'You have not passed the prerequisite of this subject yet.' },
        { title: 'Not in your curriculum', message: 'This subject is not in your curriculum for this term. See the Registrar if you need it.' },
        { title: 'Unit limit', message: 'This subject would put you over your unit limit for the term. Ask the Registrar about an overload.' }
    ],
    releaseSeat: [
        { title: 'Student asked to drop', message: 'Released at the student\u2019s request.' },
        { title: 'Moved to another section', message: 'Moved to another section of the same subject.' },
        { title: 'Section closed', message: 'The section was closed for too few students.' },
        { title: 'Approved by mistake', message: 'Approved by mistake.' }
    ],
    rejectActivation: [
        { title: 'Documents incomplete', message: 'Your admission documents are incomplete. Submit them first, then request again.' },
        { title: 'Balance from last term', message: 'You still have a balance from last term. Settle it at the Cashier, then request again.' },
        { title: 'See the Registrar', message: 'Please see the Registrar about your records before requesting again.' }
    ],
    overload: [
        { title: 'Graduating this term', message: 'Graduating this term and needs the extra units to finish the curriculum.' },
        { title: 'Back subject', message: 'Taking a back subject alongside the regular load.' },
        { title: 'Shifted course', message: 'Shifted course and catching up with the new curriculum.' },
        { title: 'Transferee catching up', message: 'Transferee catching up on subjects not credited.' }
    ],
    shiftCourse: [
        { title: 'Shifting form approved', message: 'Approved shifting form on file.' },
        { title: 'Student\u2019s request', message: 'The student asked to shift; approved by the Academic Head.' }
    ],
    evaluation: [
        { title: 'Verified against the OTR', message: 'Credits verified against the official transcript of records.' },
        { title: 'Syllabus needed', message: 'Some subjects need the course syllabus before they can be credited.' },
        { title: 'Grades below passing', message: 'Subjects with grades below passing were not credited.' }
    ]
};

/** Adds a reason to what is already in the box, after a space or on a new line, unless it is there already. */
export function addReason(current, text, multiline = true) {
    const now = (current ?? '').trim();
    if (!now) return text;
    return now.includes(text) ? current : `${now}${multiline ? '\n' : ' '}${text}`;
}
