/* Ready-made quick notes for OJT monitoring: the Academic Head and the OJT Coordinators click one instead
   of typing. Notes they save, and what they wrote for several students, come from /api/ojt/admin/notes. */

export const OJT_NOTES = {
    ReturnDay: [
        { title: 'Time missing', message: 'A time in or time out is missing. Correct the time with a reason, then submit the day again.' },
        { title: 'Journal too short', message: 'Describe what you did in more detail: the tasks, the tools you used and what you learned.' },
        { title: 'Reflection missing', message: 'Add your reflection for the day, then submit it again.' },
        { title: 'Photo not allowed', message: 'Remove the photo that shows company documents or people\u2019s faces, then submit the day again.' },
        { title: 'Hours do not match', message: 'The hours do not match your duty hours. Check the times with your agency coordinator, correct them, and submit again.' }
    ],
    ReopenDay: [
        { title: 'Approved by mistake', message: 'Approved by mistake before the journal was checked.' },
        { title: 'Agency reported other hours', message: 'The agency reported different hours for this day.' }
    ],
    ReturnAgency: [
        { title: 'Address incomplete', message: 'Complete the agency\u2019s address: street, barangay, city or town, and province.' },
        { title: 'Head\u2019s name or position', message: 'Enter the full name and position of the agency head who will sign the MOA.' },
        { title: 'Contact number', message: 'Enter a working contact number for the agency.' },
        { title: 'Agency not suitable', message: 'This agency cannot take OJT students for your program. Choose another agency and enter its details.' }
    ],
    ReturnTerms: [
        { title: 'Clause not accepted', message: 'The school cannot accept one or more clauses in these terms. Ask the agency to revise them, or use the school\u2019s MOA instead.' },
        { title: 'Pages unreadable', message: 'Some pages cannot be read. Upload a clearer copy of every page.' },
        { title: 'Pages missing', message: 'Some pages are missing. Upload every page of the terms.' }
    ],
    ReturnMoa: [
        { title: 'Signature missing', message: 'A signature is missing. Both the agency and the school must sign wherever the MOA asks for it.' },
        { title: 'Pages unreadable', message: 'Some pages cannot be read. Upload a clearer copy of every page.' },
        { title: 'Pages missing', message: 'Some pages are missing. Upload every page of the signed MOA.' }
    ],
    CancelMoa: [
        { title: 'Agency details wrong', message: 'The agency\u2019s details on the MOA are wrong. The student corrects them and a new MOA is generated.' },
        { title: 'Agency changed', message: 'The student moved to another agency before the MOA was signed.' }
    ],
    DeclineEnd: [
        { title: 'Talk first', message: 'Please see the Academic Head first so we can talk about what happened at your agency.' },
        { title: 'Reason not enough', message: 'The reason given is not enough to end the placement. Continue your OJT, and tell us if anything changes.' }
    ],
    Terminate: [
        { title: 'Agency closed', message: 'The agency closed or stopped taking OJT students.' },
        { title: 'Agency asked', message: 'The agency asked to end the placement.' },
        { title: 'Student asked', message: 'The student asked to move to another agency, and the school agreed.' }
    ]
};

/** Adds a note to what is already in the box, on a new line, unless it is there already. */
export function addOjtNote(current, text) {
    const now = (current ?? '').trim();
    if (!now) return text;
    return now.includes(text) ? current : `${now}\n${text}`;
}
