/* Owlie's face: a gold owl with ear tufts, a pale facial disc, big round eyes and a small beak.
   Colours come from owlie.css, so the mark follows the theme; the eyes blink when the button is
   pointed at. */
function OwlieMark() {
    return (
        <svg className="owlie-mark" viewBox="0 0 48 48" aria-hidden="true" focusable="false">
            <path
                className="owlie-mark-head"
                d="M8.5 8.5 16 14.2Q24 10.6 32 14.2L39.5 8.5 38.4 19.6Q41.6 24.4 41 30.6 39.8 42.6 24 43.4 8.2 42.6 7 30.6 6.4 24.4 9.6 19.6Z"
            />
            <circle className="owlie-mark-disc" cx="17.2" cy="27.6" r="8.4" />
            <circle className="owlie-mark-disc" cx="30.8" cy="27.6" r="8.4" />
            <path className="owlie-mark-brow" d="M10.5 19.6 24 25.2 37.5 19.6" />
            <g className="owlie-mark-eyes">
                <circle className="owlie-mark-eye" cx="17.2" cy="27.8" r="5.4" />
                <circle className="owlie-mark-eye" cx="30.8" cy="27.8" r="5.4" />
                <circle className="owlie-mark-pupil" cx="17.8" cy="28.2" r="2.9" />
                <circle className="owlie-mark-pupil" cx="30.2" cy="28.2" r="2.9" />
                <circle className="owlie-mark-glint" cx="18.8" cy="27.1" r="0.9" />
                <circle className="owlie-mark-glint" cx="31.2" cy="27.1" r="0.9" />
            </g>
            <path className="owlie-mark-beak" d="M24 31.2 26.3 34.4 24 38 21.7 34.4Z" />
        </svg>
    );
}

export default OwlieMark;
