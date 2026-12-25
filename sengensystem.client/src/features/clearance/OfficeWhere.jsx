/* Where a clearance office is and when it signs, as the school entered them on Clearance setup (NFR-05). */
export function OfficeWhere({ office, empty = null }) {
    if (!office.location && !office.officeHours) return empty ? <p className="sx-muted sx-where">{empty}</p> : null;
    return (
        <p className="sx-where">
            {office.location && <span><strong>Where</strong> {office.location}</span>}
            {office.officeHours && <span><strong>Hours</strong> {office.officeHours}</span>}
        </p>
    );
}
