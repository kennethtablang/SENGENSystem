import logo from '../../assets/SENGENlogo.webp';

/* The SEN-GEN wordmark: logo, name, campus. Used by the auth pages, the app sidebar, the survey
   page, and the public footer. `light` is for solid STI-blue surfaces (white text, gold dot);
   its styles live with the base .wordmark rules in index.css. */
function Wordmark({ light = false }) {
    return (
        <span className={`wordmark${light ? ' wordmark-light' : ''}`}>
            <img src={logo} alt="" />
            <span>SEN<span className="wordmark-dot">·</span>GEN</span>
            <span className="wordmark-campus">STI Alaminos</span>
        </span>
    );
}

export default Wordmark;
