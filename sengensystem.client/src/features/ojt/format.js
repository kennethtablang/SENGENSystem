import { notifyError } from '../shell/notify';
import { openBlob } from '../shell/download';

/* Formatting and file helpers shared by the OJT and Clearance pages. */

const TZ = 'Asia/Manila';

/** "8:05 AM" in Philippine time from a UTC ISO string. */
export function fmtTime(iso) {
    if (!iso) return '—';
    return new Date(iso).toLocaleTimeString('en-PH', { timeZone: TZ, hour: 'numeric', minute: '2-digit', hour12: true });
}

const dayOf = (iso) => new Intl.DateTimeFormat('en-CA', { timeZone: TZ }).format(new Date(iso));

/** "10:00 PM – 6:00 AM (next day)": one session, saying so when a night shift passes midnight. */
export function fmtSpan(inIso, outIso, open = '…') {
    if (!outIso) return `${fmtTime(inIso)} – ${open}`;
    return `${fmtTime(inIso)} – ${fmtTime(outIso)}${dayOf(outIso) > dayOf(inIso) ? ' (next day)' : ''}`;
}

/** True when typed times ("22:00", "06:00") describe a night shift ending the next morning. */
export function endsNextDay(timeIn, timeOut) {
    if (!timeIn || !timeOut) return false;
    const minutes = (t) => Number(t.slice(0, 2)) * 60 + Number(t.slice(3, 5));
    const length = minutes(timeOut) - minutes(timeIn);
    return length < 0 && length + 1440 <= 12 * 60;
}

/** "08:05" in Philippine time from a UTC ISO string, for a time input. */
export function timeValue(iso) {
    if (!iso) return '';
    return new Date(iso).toLocaleTimeString('en-GB', { timeZone: TZ, hour: '2-digit', minute: '2-digit' });
}

/** "3 h 5 min" from minutes. */
export function fmtDuration(minutes) {
    const total = Math.max(0, Math.floor(minutes));
    const h = Math.floor(total / 60);
    const m = total % 60;
    return h === 0 ? `${m} min` : m === 0 ? `${h} h` : `${h} h ${m} min`;
}

/** "Dec 17, 2026" from "2026-12-17". */
export function fmtDate(ymd) {
    if (!ymd) return '—';
    const [y, m, d] = ymd.split('-').map(Number);
    return new Date(y, m - 1, d).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' });
}

/** "Wed, Dec 17" from "2026-12-17". */
export function fmtDay(ymd) {
    if (!ymd) return '—';
    const [y, m, d] = ymd.split('-').map(Number);
    return new Date(y, m - 1, d).toLocaleDateString('en-US', { weekday: 'short', month: 'short', day: 'numeric' });
}

/** "Dec 17, 2026, 3:04 PM" in Philippine time. */
export function fmtWhen(iso) {
    if (!iso) return '—';
    return new Date(iso).toLocaleString('en-PH', {
        timeZone: TZ, month: 'short', day: 'numeric', year: 'numeric', hour: 'numeric', minute: '2-digit', hour12: true
    });
}

export const fmtHours = (h) => `${Number(h ?? 0).toLocaleString('en-US', { maximumFractionDigits: 2 })} h`;

/** "PascalCase" → "Pascal case". */
export function humanize(value) {
    if (!value) return '';
    const spaced = value.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/([A-Z])([A-Z][a-z])/g, '$1 $2');
    return spaced.charAt(0) + spaced.slice(1).toLowerCase();
}

export function todayPHT() {
    return new Intl.DateTimeFormat('en-CA', { timeZone: TZ }).format(new Date());
}

const LABEL = {
    ReleasedAtAdminOffice: 'Released at admin office', BeingChecked: 'Being checked', OnHold: 'On hold',
    FullyCleared: 'Fully Cleared', ProofSubmitted: 'Proof to check', PromissoryNote: 'Promissory note',
    AgencyTermsSubmitted: 'Agency terms sent', AgencyTermsAccepted: 'Agency terms accepted', AgencySubmitted: 'Signed agency MOA sent',
    NotStarted: 'Not started', InProgress: 'In progress', Open: 'Open'
};

export const statusLabel = (status) => LABEL[status] ?? humanize(status);

/** Opens a protected file (PDF or image) in a new tab. */
export async function openFile(loadBlob, fileId) {
    try {
        await openBlob(await loadBlob(fileId));
    } catch (err) {
        notifyError(err.message || 'The file could not be opened.');
    }
}
