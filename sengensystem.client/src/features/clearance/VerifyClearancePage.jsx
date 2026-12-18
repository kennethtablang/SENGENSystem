import { useEffect, useState } from 'react';
import { useParams, Link } from 'react-router-dom';
import { verifyCertificate } from './api';
import { fmtDate } from '../ojt/format';
import '../ojt/ojt.css';

/* The public page behind a clearance certificate's QR code (CLR-14/15). It confirms only that the
   reference number was issued and is still valid — no student details are shown. */

export default function VerifyClearancePage() {
    const { referenceNo } = useParams();
    const [result, setResult] = useState(null);
    const [error, setError] = useState(null);

    useEffect(() => {
        let active = true;
        (async () => {
            try {
                const r = await verifyCertificate(referenceNo);
                if (active) setResult(r);
            } catch (err) {
                if (active) setError(err.message);
            }
        })();
        return () => { active = false; };
    }, [referenceNo]);

    const valid = result?.found && result.valid;

    return (
        <main style={{ minHeight: '100vh', display: 'grid', placeItems: 'center', padding: '1.5rem', background: 'var(--bg-wash)' }}>
            <section className="card sx-card" style={{ width: 'min(28rem, 100%)', textAlign: 'center' }}>
                <p className="sx-muted" style={{ letterSpacing: '0.08em', textTransform: 'uppercase' }}>SEN-GEN clearance check</p>
                <h2 style={{ margin: '0.4rem 0 0.8rem' }} className="sx-mono">{referenceNo}</h2>
                {!result && !error && <p className="sx-muted">Checking…</p>}
                {error && <div className="sx-note is-danger">{error}</div>}
                {result && (
                    <div className={`sx-note ${valid ? 'is-ok' : 'is-danger'}`} style={{ textAlign: 'left' }}>
                        {!result.found && 'No clearance certificate has this reference number.'}
                        {result.found && result.valid && `Valid. This certificate was issued on ${fmtDate(result.issuedOn)} and the student is Fully Cleared.`}
                        {result.found && !result.valid && `Not valid. This certificate was issued on ${fmtDate(result.issuedOn)} but has since been revoked.`}
                    </div>
                )}
                <p style={{ marginTop: '1rem' }}><Link to="/">Go to SEN-GEN</Link></p>
            </section>
        </main>
    );
}
