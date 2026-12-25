import logo from '../../assets/SENGENlogo.webp';

/* A drawn phone showing what a student sees in the app during enrollment: where they are, the
   button to choose subjects, how many documents the Admission Office has, today's classes and the next step
   (taken from the hero's sample week). It is a picture, not a working screen, so it is one image
   to screen readers and nothing inside it can be focused. */
export default function PhoneShowcase({ className = '' }) {
    return (
        <div
            className={`phone ${className}`}
            role="img"
            aria-label="The SEN-GEN app on an Android phone: subject enlistment is open with a Choose subjects button, 4 of 6 documents received, today's classes, and the next step: hand in the PSA Birth Certificate."
        >
            <div className="phone-screen" aria-hidden="true">
                <div className="phone-status">
                    <span>7:12</span>
                    <span className="phone-status-icons"><i /><i /><i /></span>
                </div>
                <div className="phone-bar">
                    <span className="phone-bar-logo"><img src={logo} alt="" /></span>
                    <strong>SEN-GEN</strong>
                    <span className="phone-bar-avatar">JD</span>
                </div>
                <div className="phone-body">
                    <p className="phone-hello">Good morning, Juan</p>

                    <div className="phone-card phone-duty">
                        <span className="phone-label">Your enrollment</span>
                        <strong>Subject enlistment is open</strong>
                        <span className="phone-timed"><b className="phone-live" />Registration confirmed</span>
                        <span className="phone-btn">Choose subjects</span>
                        <span className="phone-hours"><span>Documents received</span><span>4 of 6</span></span>
                        <span className="phone-steps">
                            {[1, 1, 1, 1, 0, 0].map((done, i) => <i key={i} className={done ? 'is-done' : ''} />)}
                        </span>
                    </div>

                    <div className="phone-card">
                        <span className="phone-label">Today’s classes</span>
                        <span className="phone-row phone-row-a"><strong>CC 101</strong><span>7:30 AM, Rm 204</span></span>
                        <span className="phone-row phone-row-b"><strong>CC 102 Lab</strong><span>1:00 PM, ComLab 2</span></span>
                    </div>

                    <div className="phone-card">
                        <span className="phone-label">Next step</span>
                        <strong>Hand in your PSA Birth Certificate</strong>
                        <span>At the Admission Office</span>
                    </div>
                </div>
            </div>
        </div>
    );
}
