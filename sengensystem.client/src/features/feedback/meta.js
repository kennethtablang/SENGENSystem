// Labels shared by the reporter's page and the admins' triage page.

export const KINDS = [
    {
        key: 'Bug',
        label: "Something isn't working",
        hint: 'An error, a wrong result, or a page that will not load.',
        titlePlaceholder: 'e.g. Enlistment page shows an error when I pick a section',
        descriptionLabel: 'What happened?',
        descriptionPlaceholder: 'What were you doing, what did you expect to happen, and what happened instead? '
            + 'Include any error message you saw.'
    },
    {
        key: 'Suggestion',
        label: 'I have a suggestion',
        hint: 'An idea that would make SEN-GEN easier or more useful.',
        titlePlaceholder: 'e.g. Let me download my schedule as a picture',
        descriptionLabel: 'Your idea',
        descriptionPlaceholder: 'What would you like SEN-GEN to do, and how would it help you?'
    },
    {
        key: 'General',
        label: 'Other feedback',
        hint: 'A question, a compliment, or anything else.',
        titlePlaceholder: 'e.g. The new schedule view is much clearer',
        descriptionLabel: 'Your feedback',
        descriptionPlaceholder: 'Tell us what is on your mind.'
    }
];

export const SEVERITIES = [
    { key: 'Minor', label: 'Minor', hint: 'Annoying, but I can still do my work.' },
    { key: 'Major', label: 'Major', hint: 'I can only finish with a workaround.' },
    { key: 'Blocking', label: 'Blocking', hint: "I can't continue at all." }
];

/** The path a report travels; Closed sits outside it. */
export const STEPS = ['New', 'InReview', 'InProgress', 'Resolved'];

export const STATUSES = ['New', 'InReview', 'InProgress', 'Resolved', 'Closed'];

export function statusLabel(status, kind) {
    switch (status) {
        case 'New': return 'Received';
        case 'InReview': return 'In review';
        case 'InProgress': return 'Being worked on';
        case 'Resolved': return kind === 'Bug' ? 'Fixed' : 'Done';
        case 'Closed': return 'Closed';
        default: return status;
    }
}

/** Status names for the admins, who think in workflow terms rather than the reporter's. */
export const adminStatusLabel = {
    New: 'New',
    InReview: 'In review',
    InProgress: 'In progress',
    Resolved: 'Resolved',
    Closed: 'Closed'
};

export function statusChip(status) {
    switch (status) {
        case 'New': return 'chip chip-yellow';
        case 'InReview':
        case 'InProgress': return 'chip chip-blue';
        case 'Resolved': return 'chip chip-green';
        default: return 'chip chip-muted';
    }
}

export function kindLabel(kind, short = false) {
    if (kind === 'Bug') return short ? 'Bug' : 'bug report';
    if (kind === 'Suggestion') return short ? 'Suggestion' : 'suggestion';
    return short ? 'Feedback' : 'feedback';
}
