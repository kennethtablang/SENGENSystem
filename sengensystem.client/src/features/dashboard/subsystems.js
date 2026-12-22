/* OJT Monitoring's and Student Clearance's queues (the sidebar's count names). They are separate
   subsystems with their own overview pages (SubsystemHome), so the main dashboard's "Your work today"
   leaves these out and each overview shows only its own. */
export const SUBSYSTEM_QUEUES = {
    ojt: ['ojtReview', 'fileBackups'],
    clearance: ['clearanceRequests', 'clearanceQueue']
};
