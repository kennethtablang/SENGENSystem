import { useState } from 'react';
import { Modal } from './shared';
import { todayPHT } from './format';
import { notifyError, notifySuccess } from '../shell/notify';

const size = bytes => bytes >= 1048576 ? `${(bytes / 1048576).toFixed(1)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`;

/* Uploads an agency's terms or a signed MOA, the agency's own or the school's: a scanner's PDF, or a photo of each page. Pages can be put in
   order before sending, because a phone's picker does not always keep the order they were taken in. */
export default function AgencyMoaModal({ title = 'Upload the agency’s MOA', hint, askDate = true, confirmText, filesLabel = 'Scanned MOA', upload, onClose, onDone }) {
    const [files, setFiles] = useState([]);
    const [signedOn, setSignedOn] = useState('');
    const [busy, setBusy] = useState(false);
    const [confirmed, setConfirmed] = useState(false);
    const isPdf = f => f.type === 'application/pdf';
    const mixed = files.length > 1 && files.some(isPdf);

    function add(e) {
        const chosen = [...(e.target.files ?? [])];
        e.target.value = '';
        setFiles(list => [...list, ...chosen].slice(0, 20));
    }
    const remove = i => setFiles(list => list.filter((_, n) => n !== i));
    const up = i => setFiles(list => list.map((f, n) => n === i - 1 ? list[i] : n === i ? list[i - 1] : f));

    async function send() {
        setBusy(true);
        try {
            const result = await upload(files, signedOn);
            notifySuccess(result.message);
            onDone();
        } catch (err) {
            notifyError(err.message);
        } finally {
            setBusy(false);
        }
    }

    return (
        <Modal title={title} onClose={onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="button" className="btn btn-primary" disabled={busy || files.length === 0 || mixed || (askDate && !signedOn) || (confirmText && !confirmed)} onClick={send}>
                {busy ? 'Uploading…' : 'Upload'}
            </button>
        </>}>
            <p className="modal-hint">{hint}</p>
            {askDate && (
                <div className="field">
                    <label htmlFor="amoa-date">Date signed</label>
                    <input id="amoa-date" type="date" max={todayPHT()} value={signedOn} onChange={e => setSignedOn(e.target.value)} />
                </div>
            )}
            <div className="field">
                <label htmlFor="amoa-files">{filesLabel}: one PDF, or a photo of each page</label>
                <input id="amoa-files" type="file" multiple accept="application/pdf,image/jpeg,image/png" onChange={add} />
                <p className="sx-muted">Add the photos together or one at a time, up to 20 pages. They are joined into one PDF in this order.</p>
            </div>
            {files.length > 0 && (
                <ul className="sx-punches">
                    {files.map((f, i) => (
                        <li key={`${f.name}-${f.lastModified}-${i}`}>
                            <span className="sx-wrap">{isPdf(f) ? 'PDF' : `Page ${i + 1}`} <span className="sx-muted">{f.name} · {size(f.size)}</span></span>
                            <span className="sx-row-actions">
                                {i > 0 && <button type="button" className="link-btn" aria-label={`Move page ${i + 1} up`} onClick={() => up(i)}>Move up</button>}
                                <button type="button" className="link-btn" aria-label={`Remove page ${i + 1}`} onClick={() => remove(i)}>Remove</button>
                            </span>
                        </li>
                    ))}
                </ul>
            )}
            {confirmText && (
                <label className="sx-check">
                    <input type="checkbox" checked={confirmed} onChange={e => setConfirmed(e.target.checked)} />
                    {confirmText}
                </label>
            )}
            {mixed && <p className="field-error">Choose one PDF, or photos of the pages, not both.</p>}
        </Modal>
    );
}
