// Sidebar navigation config. Every item lists the roles that can see it
// (FR-AUTH-08: users only reach functions appropriate to their role).
// The School Admin oversees the whole institution and sees EVERY function —
// enforced as a wildcard in visibleGroups(), so items never need to list it.

const ALL = ['Student', 'FacultyMember', 'AdmissionOfficer', 'Registrar', 'AcademicHead', 'Cashier'];

// The five clearance signatories' staff roles (the School Admin reaches them through the wildcard).
const CLEARANCE_STAFF = ['Cashier', 'AdmissionOfficer', 'Registrar', 'AcademicHead'];

export const navGroups = [
    {
        label: 'Overview',
        items: [
            {
                to: '/',
                end: true,
                label: 'Dashboard',
                icon: 'dashboard',
                roles: ALL,
                desc: 'Your semester at a glance.'
            },
            {
                to: '/notifications',
                label: 'Notifications',
                icon: 'bell',
                roles: ALL,
                badge: 'notifications',
                desc: 'Enrollment reminders, confirmations, and schedule alerts sent to you.'
            },
            {
                to: '/survey',
                label: 'Evaluation survey',
                icon: 'star',
                roles: ALL,
                badge: 'survey',
                // Only surfaces while this user actually owes a response (see canSee) — there is
                // nothing to open for someone who was never invited or already answered.
                onlyWhenBadge: 'survey',
                desc: 'Rate SEN-GEN using the ISO/IEC 25010 evaluation — questions in English and Filipino.'
            }
        ]
    },
    {
        label: 'Enrollment',
        items: [
            {
                to: '/documents',
                label: 'Document requirements',
                icon: 'file',
                roles: ['Student', 'AdmissionOfficer', 'Registrar'],
                desc: 'Form 137, birth certificate, and good moral certificate — track what the Admission Office has received.'
            },
            {
                to: '/my-registration',
                label: 'My SIS',
                icon: 'idcard',
                roles: ['Student'],
                desc: 'Your Student Information Sheet: update your personal details at any time.'
            },
            {
                to: '/registrations',
                label: 'Registration (SIS)',
                icon: 'idcard',
                roles: ['Registrar', 'AdmissionOfficer'],
                badge: 'registrations',
                desc: 'Review digital Student Information Sheets, correct student details, verify requirements, and confirm registrations.'
            },
            {
                to: '/term-activations',
                label: 'Term activations',
                icon: 'check',
                roles: ['AdmissionOfficer'],
                badge: 'termActivations',
                desc: 'Validate returning students’ requests to activate for the current term.'
            },
            {
                to: '/term-activation-control',
                label: 'Term activation control',
                icon: 'sliders',
                // The people who own the enrollment cycle decide when the window is open; the two
                // admin roles reach it through the wildcard. Not the Admission Officer, who
                // validates the requests rather than deciding when they may be filed.
                roles: ['Registrar', 'AcademicHead'],
                desc: 'Open or close the public term-activation form for returning students.'
            },
            {
                to: '/assign-student-number',
                label: 'Assign student number',
                icon: 'idcard',
                roles: ['AdmissionOfficer'],
                desc: 'Record the official student number (issued by the separate student system) against a registration.'
            },
            {
                to: '/evaluate-transferee',
                label: 'Evaluate transferee',
                icon: 'scale',
                roles: ['Registrar', 'AdmissionOfficer', 'AcademicHead'],
                badge: 'evaluations',
                desc: 'Rule subject by subject on a transferee’s credits from their previous school — '
                    + 'this sets the subjects they still take and the year level they enter at.'
            },
            {
                to: '/academic-records',
                label: 'Academic records',
                icon: 'history',
                // The Registrar owns the record; the Academic Head is here because it is read
                // against their curriculum and they answer when a prerequisite refuses a seat.
                roles: ['Registrar', 'AcademicHead'],
                desc: 'Record how each subject a student sat for ended — passed, failed, or dropped. '
                    + 'Prerequisites, repeat subjects, and year-level advancement are all answered from this.'
            },
            {
                to: '/prospectus',
                label: 'Curriculum prospectus',
                icon: 'book',
                roles: ['Registrar', 'AcademicHead', 'AdmissionOfficer'],
                desc: 'Download the subjects a year level takes, as a printable PDF.'
            },
            {
                to: '/pre-enrollment',
                label: 'Pre-enrollment import',
                icon: 'upload',
                roles: ['Registrar'],
                desc: 'Import prospective student lists from .xlsx files with validation and duplicate detection.'
            },
            {
                to: '/pre-authorization',
                label: 'Pre-authorization',
                icon: 'check',
                roles: ['AdmissionOfficer', 'Registrar'],
                desc: 'Authorize incoming and returning students for online slot selection.'
            }
        ]
    },
    {
        label: 'Enlistment',
        items: [
            {
                to: '/enlistment',
                label: 'Subject enlistment',
                icon: 'listcheck',
                roles: ['Student'],
                desc: 'Browse published sections with live slot counts and reserve your seats.'
            },
            {
                to: '/my-subjects',
                label: 'My subjects',
                icon: 'book',
                roles: ['Student'],
                desc: 'The subjects your year level takes, and a printable copy of the ones you are enrolled in.'
            },
            {
                to: '/approvals',
                label: 'Enlistment approvals',
                icon: 'check',
                roles: ['Registrar'],
                badge: 'approvals',
                desc: 'Review and approve student slot requests (40 per section).'
            }
        ]
    },
    {
        label: 'Scheduling',
        items: [
            {
                to: '/schedule',
                label: 'My schedule',
                icon: 'calendar',
                roles: ['Student', 'FacultyMember'],
                // The School Admin oversees institution-wide schedules, not a personal timetable —
                // exclude it from the wildcard so the admin sidebar doesn't show an empty page.
                hideFor: ['SchoolAdmin'],
                desc: 'Your weekly timetable for the active semester.'
            },
            {
                to: '/scheduling/board',
                label: 'Schedule board',
                icon: 'board',
                roles: ['AcademicHead'],
                desc: 'Build class schedules on a calendar by dragging allocated subjects into time slots.'
            },
            {
                to: '/scheduling/generate',
                label: 'Generate schedule',
                icon: 'bolt',
                roles: ['AcademicHead', 'SchoolAdmin'],
                desc: 'Run the CSP engine to place your faculty load allocation into rooms and time slots — '
                    + 'no room or faculty double-booking, capacity and unit ceilings respected, '
                    + 'time preferences and idle gaps optimised.'
            },
            {
                to: '/scheduling/review',
                label: 'Review & overrides',
                icon: 'edit',
                roles: ['AcademicHead'],
                desc: 'Inspect the generated schedule and apply manual overrides with conflict detection.'
            },
            {
                to: '/publishing',
                label: 'Schedule publishing',
                icon: 'send',
                roles: ['Registrar'],
                desc: 'Publish finalized schedules to students and faculty by week, day, and class.'
            },
            {
                to: '/faculty-load',
                label: 'Faculty load',
                icon: 'users',
                roles: ['AcademicHead'],
                desc: 'Allocate subjects to faculty per semester, against each member’s load ceiling. '
                    + 'Do this before generating a schedule — the engine places these allocations.'
            }
        ]
    },
    {
        label: 'Academic setup',
        items: [
            {
                to: '/school-years',
                label: 'School years',
                icon: 'calendar',
                roles: [],
                desc: 'Academic school years, key dates, and the active year.'
            },
            {
                to: '/semesters',
                label: 'Semesters',
                icon: 'clock',
                roles: [],
                desc: 'Semesters within each school year and the active term.'
            },
            {
                to: '/buildings',
                label: 'Buildings & rooms',
                icon: 'building',
                roles: [],
                desc: 'Campus buildings and the teaching rooms in each: capacities and room types.'
            },
            {
                to: '/class-sections',
                label: 'Class sections',
                icon: 'users',
                roles: ['AcademicHead'],
                desc: 'Student class blocks by course, year level, and section.'
            },
            {
                to: '/subjects',
                label: 'Subjects & curriculum',
                icon: 'book',
                roles: ['AcademicHead'],
                desc: 'Subject records, units, prerequisites, and program curricula.'
            }
        ]
    },
    {
        label: 'Administration',
        items: [
            {
                to: '/reports',
                label: 'Reports & analytics',
                icon: 'chart',
                roles: ['Registrar', 'AcademicHead'],
                desc: 'Live semester-aware enrollment, enlistment, room, and load statistics.'
            },
            {
                to: '/analytics/room-utilization',
                label: 'Room utilization',
                icon: 'door',
                roles: ['Registrar', 'AcademicHead'],
                desc: 'Classroom usage across the institution — spot critically underutilized rooms.'
            },
            {
                to: '/reports/faculty-load',
                label: 'Faculty load reports',
                icon: 'file',
                roles: ['Registrar', 'AcademicHead'],
                desc: 'Per-faculty academic load workbooks, consolidated loading, and grid schedules.'
            },
            {
                to: '/users',
                label: 'User management',
                icon: 'users',
                roles: ['SuperAdmin'],
                // Super-admin-only: kept from the School Admin wildcard.
                hideFor: ['SchoolAdmin'],
                desc: 'Create, update, and deactivate accounts across all roles.'
            },
            {
                to: '/role-access',
                label: 'Role access',
                icon: 'shield',
                roles: [],
                desc: 'Choose which functions each role can use.'
            },
            {
                to: '/survey-admin',
                label: 'Rating survey',
                icon: 'star',
                roles: ['SuperAdmin'],
                // Super-admin-only: kept from the School Admin wildcard.
                hideFor: ['SchoolAdmin'],
                desc: 'ISO 25010 usability report — overall scores, per-characteristic results, and comments.'
            },
            {
                to: '/survey-recipients',
                label: 'Survey recipients',
                icon: 'users',
                roles: ['SuperAdmin'],
                hideFor: ['SchoolAdmin'],
                desc: 'Choose which users receive the evaluation survey and push it to them.'
            },
            {
                to: '/parameters',
                label: 'System parameters',
                icon: 'gear',
                roles: ['SuperAdmin'],
                // Super-admin-only: kept from the School Admin wildcard.
                hideFor: ['SchoolAdmin'],
                desc: 'Unit-load limits, allowable time slots, and section capacities.'
            },
            {
                to: '/outbox',
                label: 'Email outbox',
                icon: 'send',
                // Operational, not academic — it answers "is the system delivering?", so it sits
                // with the admins rather than with the staff who trigger the sends.
                roles: [],
                desc: 'Every notification queued, delivered, or permanently failed — and a way to '
                    + 'retry the failures after a mail outage.'
            },
            {
                to: '/feedback-admin',
                label: 'Bug reports & feedback',
                icon: 'bug',
                // Admins triage what users report; the badge counts reports nobody has opened yet.
                roles: [],
                badge: 'feedback',
                desc: 'Problems and ideas sent in by users — review them, reply, and email the reporter '
                    + 'when a bug is fixed.'
            },
            {
                to: '/audit',
                label: 'Audit trail',
                icon: 'shield',
                roles: [],
                desc: 'Accountability log of registrations, approvals, overrides, and account changes.'
            }
        ]
    },
    {
        // OJT Monitoring subsystem. SH-03: shown to the Academic Head, to the Super Admin (who was
        // given the same OJT functions), and to students enrolled in an OJT subject this term. The
        // School Admin's wildcard is turned off here, and the student entry exists only while the
        // `ojt` gate says the student is enrolled in one.
        label: 'OJT Monitoring',
        items: [
            {
                // The subsystem's own overview: OJT work is not on the main dashboard (Dec 23 2026).
                // OJT Coordinators get it with OJT monitoring, as a person, from the server's role access.
                to: '/ojt/home',
                label: 'OJT overview',
                icon: 'dashboard',
                roles: ['AcademicHead'],
                hideFor: ['SchoolAdmin'],
                desc: 'What OJT Monitoring has waiting for you, and its pages, in one place.'
            },
            {
                to: '/ojt',
                label: 'My OJT',
                icon: 'briefcase',
                roles: ['Student'],
                onlyWhenBadge: 'ojt',
                hideFor: ['SchoolAdmin', 'SuperAdmin'],
                desc: 'Your resume, agency and MOA status, digital DTR, daily journal, and remaining OJT hours.'
            },
            {
                to: '/ojt/monitoring',
                label: 'OJT monitoring',
                icon: 'clipboard',
                roles: ['AcademicHead'],
                hideFor: ['SchoolAdmin'],
                badge: 'ojtReview',
                desc: 'Confirm agencies, generate MOAs, mark students ready, review duty days, and track hours.'
            },
            {
                to: '/ojt/setup',
                label: 'OJT hours & subjects',
                icon: 'clock',
                roles: ['AcademicHead'],
                hideFor: ['SchoolAdmin'],
                desc: 'Required OJT hours and the daily limit for each program, which subjects are OJT subjects, and the faculty who are OJT Coordinators.'
            },
            {
                to: '/file-backups',
                label: 'File backups',
                icon: 'file',
                roles: ['AcademicHead'],
                hideFor: ['SchoolAdmin'],
                badge: 'fileBackups',
                desc: 'Download finished OJT and clearance files as a ZIP, by day, week, or month, and free the system’s storage.'
            }
        ]
    },
    {
        label: 'Student Clearance',
        items: [
            {
                // The subsystem's own overview: clearance work is not on the main dashboard (Dec 23 2026).
                to: '/clearance/home',
                label: 'Clearance overview',
                icon: 'dashboard',
                roles: CLEARANCE_STAFF,
                desc: 'What Student Clearance has waiting for you, and its pages, in one place.'
            },
            {
                to: '/clearance',
                label: 'My clearance',
                icon: 'shieldcheck',
                roles: ['Student'],
                hideFor: ['SchoolAdmin', 'SuperAdmin'],
                desc: 'Request your semester clearance, then each signature in order — see holds, queue numbers, and your certificate.'
            },
            {
                to: '/clearance/requests',
                label: 'Clearance requests',
                icon: 'check',
                roles: ['AcademicHead'],
                badge: 'clearanceRequests',
                desc: 'Approve or decline clearance requests, and allow students with an unfinished clearance to enroll.'
            },
            {
                to: '/clearance/queue',
                label: 'Signing queue',
                icon: 'queue',
                roles: CLEARANCE_STAFF,
                badge: 'clearanceQueue',
                desc: 'Your office’s digital queue: check each student, then sign or hold with a note. Post deficiencies.'
            },
            {
                to: '/clearance/overview',
                label: 'Clearance status',
                icon: 'chart',
                roles: CLEARANCE_STAFF,
                desc: 'Every student’s clearance this term. Search a student to see what they still have to do and each office’s notes.'
            },
            {
                to: '/clearance/setup',
                label: 'Clearance setup',
                icon: 'sliders',
                roles: [],
                desc: 'Signatory offices and their order, who signs for each (and substitutes), and the clearance period.'
            }
        ]
    }
];

// Minor functions pinned to the sidebar footer.
export const navMinor = [
    {
        to: '/student-app',
        label: 'SEN-GEN app',
        icon: 'phone',
        roles: ['Student'],
        hideFor: ['SchoolAdmin', 'SuperAdmin'],
        desc: 'Install SEN-GEN on your Android phone, or check the app for updates.'
    },
    {
        to: '/settings',
        label: 'Settings',
        icon: 'sliders',
        roles: ALL,
        desc: 'Application preferences.'
    },
    {
        to: '/profile',
        label: 'Profile settings',
        icon: 'user',
        roles: ALL,
        desc: 'Your name, email, and password.'
    },
    {
        to: '/feedback',
        label: 'Report a problem',
        icon: 'bug',
        roles: ALL,
        desc: 'Report a bug or send a suggestion — we will email you when it is taken care of.'
    },
    {
        to: '/help',
        label: 'Help & about',
        icon: 'help',
        roles: ALL,
        desc: 'How SEN-GEN works, from enrollment to scheduling.'
    }
];

/* The pages an admin turned on or off for this user's role (Role access page), as the server reports
   them. Only the signed-in role's, so it applies whenever canSee is asked about that role. */
const NO_CHANGES = { on: [], off: [] };
let access = NO_CHANGES;

export function setAccess(next) {
    access = next?.on && next?.off ? next : NO_CHANGES;
}

/* A page turned off for this role: typing its address leads back to the dashboard. */
export const isTurnedOff = (path) => access.off.includes(path);

/* `badges` is the live count map from useNavBadges. It is optional: callers that don't have it
   simply won't see the badge-gated items, which is the safe default for a personal, transient
   entry nobody should be pointed at speculatively. */
export function canSee(item, role, badges = null) {
    // An explicit hideFor overrides everything, including the admin wildcards below.
    if (item.hideFor?.includes(role)) return false;
    // Badge-gated items (an open evaluation survey) exist only while their count says so.
    if (item.onlyWhenBadge && !(badges?.[item.onlyWhenBadge] > 0)) return false;
    // Super Admin and School Admin both reach every function (Super Admin also the super-admin-only
    // items, which are kept from School Admin with hideFor).
    if (role === 'SuperAdmin' || role === 'SchoolAdmin') return true;
    return !isTurnedOff(item.to) && (item.roles.includes(role) || access.on.includes(item.to));
}

export function visibleGroups(role, badges = null) {
    return navGroups
        .map(group => ({ ...group, items: group.items.filter(i => canSee(i, role, badges)) }))
        .filter(group => group.items.length > 0);
}

export function visibleMinor(role, badges = null) {
    return navMinor.filter(i => canSee(i, role, badges));
}

/* Everything the given role may open — powers the top-bar search. */
export function searchableItems(role, badges = null) {
    return allNavItems().filter(i => canSee(i, role, badges));
}

export function allNavItems() {
    return [...navGroups.flatMap(g => g.items), ...navMinor];
}

// Single-path stroke icons (24×24 viewBox).
export const iconPaths = {
    dashboard: 'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
    bell: 'M18 8a6 6 0 1 0-12 0c0 7-3 9-3 9h18s-3-2-3-9M13.7 21a2 2 0 0 1-3.4 0',
    file: 'M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8zM14 2v6h6',
    idcard: 'M2 5h20v14H2zM6 9.5h5M6 13h4M14 9.5h4M14 13h4',
    upload: 'M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4M7 9l5-5 5 5M12 4v12',
    check: 'M22 11.1V12a10 10 0 1 1-5.9-9.1M22 4 12 14l-3-3',
    listcheck: 'M10 6h11M10 12h11M10 18h11M3 6l1.5 1.5L7 5M3 12l1.5 1.5L7 11M3 18l1.5 1.5L7 17',
    calendar: 'M3 5h18v16H3zM3 9.5h18M8 3v4M16 3v4',
    board: 'M3 5h18v14H3zM3 9.5h18M9 9.5V19M15 9.5V19',
    bolt: 'M13 2 3 14h7l-1 8 10-12h-7z',
    edit: 'M12 20h9M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z',
    send: 'M22 2 11 13M22 2l-7 20-4-9-9-4z',
    users: 'M17 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2M9.5 3a4 4 0 1 0 0 8 4 4 0 0 0 0-8M22 21v-2a4 4 0 0 0-3-3.87M15.5 3.1a4 4 0 0 1 0 7.8',
    book: 'M4 19.5A2.5 2.5 0 0 1 6.5 17H20V2H6.5A2.5 2.5 0 0 0 4 4.5zM4 19.5A2.5 2.5 0 0 0 6.5 22H20v-2.5',
    building: 'M3 21h18M5 21V5a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2v16M9 7h1M14 7h1M9 11h1M14 11h1M9 15h1M14 15h1',
    door: 'M6 21V4a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v17M3 21h18M14 12h.01',
    clock: 'M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20M12 6v6l4 2',
    chart: 'M3 3v18h18M8 17v-6M13 17V7M18 17v-4',
    gear: 'M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6M19.4 15a1.7 1.7 0 0 0 .3 1.9l.1.1a2 2 0 1 1-2.9 2.9l-.1-.1a1.7 1.7 0 0 0-1.9-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1-1.6 1.7 1.7 0 0 0-1.9.3l-.1.1a2 2 0 1 1-2.9-2.9l.1-.1a1.7 1.7 0 0 0 .3-1.9 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.6-1 1.7 1.7 0 0 0-.3-1.9l-.1-.1a2 2 0 1 1 2.9-2.9l.1.1a1.7 1.7 0 0 0 1.9.3h.1a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.9-.3l.1-.1a2 2 0 1 1 2.9 2.9l-.1.1a1.7 1.7 0 0 0-.3 1.9v.1a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1',
    shield: 'M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10',
    sliders: 'M4 21v-7M4 10V3M12 21v-9M12 8V3M20 21v-5M20 12V3M1 14h6M9 8h6M17 16h6',
    user: 'M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2M12 3a4.5 4.5 0 1 0 0 9 4.5 4.5 0 0 0 0-9',
    chevrons: 'M11 17l-5-5 5-5M18 17l-5-5 5-5',
    help: 'M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20M9.1 9a3 3 0 0 1 5.8 1c0 2-3 3-3 3M12 17h.01',
    signout: 'M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4M16 17l5-5-5-5M21 12H9',
    star: 'M12 2l3.09 6.26L22 9.27l-5 4.87 1.18 6.88L12 17.77l-6.18 3.25L7 14.14l-5-4.87 6.91-1.01z',
    scale: 'M12 3v18M7 21h10M3 7h18M6.5 7 3 14h7zM17.5 7 14 14h7zM3 14a3.5 3.5 0 0 0 7 0M14 14a3.5 3.5 0 0 0 7 0',
    history: 'M3 12a9 9 0 1 0 3-6.7L3 8M3 3v5h5M12 7v5l3.5 2',
    briefcase: 'M3 7h18v13H3zM8 7V5a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2M3 12.5h18M11 12.5v2h2v-2',
    clipboard: 'M9 3h6v3H9zM9 4.5H6a1 1 0 0 0-1 1V20a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V5.5a1 1 0 0 0-1-1h-3M8.5 13l2.2 2.2 4.8-4.8',
    shieldcheck: 'M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10M8.5 12l2.5 2.5 4.5-4.5',
    queue: 'M9 6h12M9 12h12M9 18h12M4 5v2M3 6h2M3.5 11h1.5v2H3.5M3 17h2l-2 2h2',
    phone: 'M8 2h8a2 2 0 0 1 2 2v16a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2zM11 18h2',
    bug: 'M8 2l1.9 1.9M16 2l-1.9 1.9M9 7.1V6a3 3 0 0 1 6 0v1.1M12 20c-3.3 0-6-2.7-6-6v-3a4 4 0 0 1 4-4h4a4 4 0 0 1 4 4v3c0 3.3-2.7 6-6 6M12 20v-9M6.5 13H3M21 13h-3.5M6 9 3.5 7M18 9l2.5-2M6 17l-2.5 2M18 17l2.5 2'
};
