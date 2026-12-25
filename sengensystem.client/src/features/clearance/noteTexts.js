/* Ready-made quick notes (CLR-30): staff click one instead of typing. {office} and {item} are filled in
   when the note is used: the office's name, and the deficiency it is about. An office adds its own on the
   Signing queue's Quick notes tab; the server also offers what the office has written for several students. */

const ANY_OFFICE = {
    Hold: [
        { title: 'Come in person', message: 'Please come to the {office} during office hours so we can check your record with you.' },
        { title: 'Unreturned items', message: 'You still have items borrowed from the {office}. Return them, then request the signature again.' }
    ],
    Deficiency: [
        { title: 'Unreturned items', message: 'Items borrowed from the {office} are not yet returned.', howToSettle: 'Return the items to the {office}.' }
    ],
    ReturnProof: [
        { title: 'Not readable', message: 'The photo or scan cannot be read. Upload a clearer copy where every word shows.' },
        { title: 'Wrong document', message: 'This is not the document we asked for. Upload proof for "{item}".' },
        { title: 'Pages missing', message: 'Some pages are missing. Upload every page of the document.' },
        { title: 'Amount does not match', message: 'The amount on the proof does not match what is owed. Check the balance with the {office} and upload the right receipt.' }
    ],
    Settle: [
        { title: 'Settled in person', message: 'Settled in person at the {office}.' },
        { title: 'Original received', message: 'Original document received and checked.' },
        { title: 'Items returned', message: 'Borrowed items returned in good condition.' }
    ]
};

const BY_KIND = {
    Cashier: {
        Hold: [
            { title: 'Unpaid balance', message: 'You still have an unpaid balance for this term. Pay it at the Cashier, or ask about a promissory note, then request the signature again.' },
            { title: 'Receipt not found', message: 'We could not find the official receipt for your payment. Bring the receipt, or a clear photo of it, to the Cashier.' },
            { title: 'Other fees unpaid', message: 'You have unpaid fees, such as ID, laboratory or uniform fees. Pay them at the Cashier, then request the signature again.' }
        ],
        Deficiency: [
            { title: 'Unpaid balance', message: 'Unpaid tuition balance for this term.', howToSettle: 'Pay at the Cashier or ask for a promissory note, then upload the official receipt.' },
            { title: 'Other fees unpaid', message: 'Unpaid miscellaneous fees (ID, laboratory or uniform).', howToSettle: 'Pay at the Cashier and upload the official receipt.' }
        ],
        Settle: [
            { title: 'Paid in full', message: 'Paid in full. Official receipt checked.' }
        ]
    },
    Admission: {
        Hold: [
            { title: 'Admission papers missing', message: 'Some of your admission requirements are still missing. Submit them at the Admission Office, then request the signature again.' },
            { title: 'Form 138 missing', message: 'We still need your original Form 138 (report card). Submit it at the Admission Office.' },
            { title: 'Good moral missing', message: 'We still need your certificate of good moral character. Submit it at the Admission Office.' }
        ],
        Deficiency: [
            { title: 'Form 138 missing', message: 'Original Form 138 (report card) not yet submitted.', howToSettle: 'Submit the original at the Admission Office.' },
            { title: 'Good moral missing', message: 'Certificate of good moral character not yet submitted.', howToSettle: 'Submit the original at the Admission Office.' }
        ]
    },
    Registrar: {
        Hold: [
            { title: 'PSA birth certificate missing', message: 'We still need your PSA birth certificate. Submit it at the Registrar, then request the signature again.' },
            { title: 'Form 137 not received', message: 'We have not received your Form 137 from your previous school yet. Follow it up with that school, then request the signature again.' },
            { title: 'Records incomplete', message: 'Your school records are incomplete. See the Registrar to complete them.' }
        ],
        Deficiency: [
            { title: 'PSA birth certificate missing', message: 'PSA birth certificate not yet submitted.', howToSettle: 'Submit a PSA copy at the Registrar.' },
            { title: 'Form 137 not received', message: 'Form 137 not yet received from the previous school.', howToSettle: 'Ask your previous school to send it, then tell the Registrar.' }
        ]
    },
    AcademicHead: {
        Hold: [
            { title: 'Incomplete grade', message: 'You have an incomplete (INC) grade. Finish what your instructor asked for, then request the signature again.' },
            { title: 'Unreturned school property', message: 'You still have school equipment or books on record. Return them, then request the signature again.' }
        ],
        Deficiency: [
            { title: 'Incomplete grade', message: 'Incomplete (INC) grade still open.', howToSettle: 'Complete the requirements with the instructor.' }
        ]
    },
    SchoolAdmin: {
        Hold: [
            { title: 'Earlier note open', message: 'An earlier office still has a note on your clearance. Settle it first, then request the final approval again.' }
        ]
    }
};

/** Ready-made notes for an office kind and a box (Hold, Deficiency, ReturnProof, Settle). */
export function readyMade(kind, use) {
    return [...(BY_KIND[kind]?.[use] ?? []), ...(ANY_OFFICE[use] ?? [])];
}

/* Reasons for the boxes that belong to no office. */
export const REASONS = {
    decline: [
        { title: 'Not enrolled this term', message: 'You are not enrolled this term, so there is no clearance to process. See the Registrar if this is wrong.' },
        { title: 'Too early', message: 'Clearance requests are taken during the clearance period. Request again once it opens.' },
        { title: 'Records being updated', message: 'Your records are being updated. Request again in a few days.' }
    ],
    allow: [
        { title: 'Promissory note', message: 'A promissory note is on file for the remaining balance.' },
        { title: 'Settling the rest', message: 'The student is settling the remaining items; allowed so enrollment is not delayed.' },
        { title: 'Office closed', message: 'The office that had to sign was closed during the clearance period.' }
    ],
    waive: [
        { title: 'Does not apply', message: 'This office\u2019s requirement does not apply to this student.' },
        { title: 'Signatory away', message: 'The signatory is away for the rest of the period; waived so the student is not delayed.' },
        { title: 'Checked elsewhere', message: 'Already checked by another office.' }
    ],
    reverse: [
        { title: 'Signed by mistake', message: 'Signed by mistake before the record was checked.' },
        { title: 'Deficiency found', message: 'A deficiency was found after signing.' }
    ],
    revoke: [
        { title: 'Issued in error', message: 'The certificate was issued in error.' },
        { title: 'Deficiency found', message: 'A deficiency was found after the final approval.' }
    ]
};

/** The note with {office} and {item} filled in. */
export function fillNote(text, values = {}) {
    return (text ?? '').replace(/\{(office|item|student)\}/g, (all, key) => values[key] || all);
}

/** Adds a note to what is already in the box, on a new line, unless it is there already. */
export function addNote(current, text) {
    const now = (current ?? '').trim();
    if (!now) return text;
    return now.includes(text) ? current : `${now}\n${text}`;
}
