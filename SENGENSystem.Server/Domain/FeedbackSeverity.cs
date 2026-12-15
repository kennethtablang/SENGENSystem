namespace SENGENSystem.Server.Domain
{
    /// <summary>
    /// How badly a bug gets in the reporter's way, in their own words. It is the reporter's view, not
    /// a triage priority — it tells the admin which reports to open first. Bugs only.
    /// </summary>
    public enum FeedbackSeverity
    {
        /// <summary>Annoying, but the work still gets done.</summary>
        Minor = 0,

        /// <summary>The work gets done only with a workaround.</summary>
        Major = 1,

        /// <summary>The work cannot be done at all.</summary>
        Blocking = 2
    }
}
