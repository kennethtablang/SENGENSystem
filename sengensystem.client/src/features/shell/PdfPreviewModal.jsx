import { useEffect, useMemo } from 'react';
import { Modal } from '../ojt/shared';
import { saveBlob } from './download';
import './pdfPreview.css';

/* Shows a PDF in a dialog so it can be checked before it is downloaded. `blob` is the PDF the page
   fetched; nothing is saved until Download PDF is pressed. A browser that cannot show PDFs inside a
   page (most phone browsers say so through navigator.pdfViewerEnabled) gets a note and the same
   Download button instead of an empty frame. The frame is allowed by the server's frame-src blob:
   (SecurityHeaders.cs). */
export default function PdfPreviewModal({ title, blob, fileName, onClose }) {
    const url = useMemo(() => (blob ? URL.createObjectURL(blob) : null), [blob]);
    useEffect(() => () => { if (url) URL.revokeObjectURL(url); }, [url]);
    const canShow = typeof navigator === 'undefined' || navigator.pdfViewerEnabled !== false;

    return (
        <Modal wide title={title} onClose={onClose} footer={<>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Close</button>
            <button type="button" className="btn btn-primary" onClick={() => saveBlob(blob, fileName)}>Download PDF</button>
        </>}>
            {canShow && url ? (
                <iframe className="pdf-preview-frame" src={`${url}#view=FitH`} title={title} />
            ) : (
                <div className="pdf-preview-fallback">
                    <p><strong>This browser can’t show the PDF here.</strong></p>
                    <p>Download it to read it; nothing is saved until you do.</p>
                </div>
            )}
        </Modal>
    );
}
