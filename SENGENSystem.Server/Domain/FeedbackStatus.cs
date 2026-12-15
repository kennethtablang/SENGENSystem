namespace SENGENSystem.Server.Domain
{
    /// <summary>
    /// Where a bug report or feedback item is in its handling. The reporter sees every status; moving
    /// to <see cref="Resolved"/> or <see cref="Closed"/> also emails them, because that is the news
    /// they were waiting for. Stored as strings.
    /// </summary>
    public enum FeedbackStatus
    {
        /// <summary>Just submitted; nobody has looked at it yet.</summary>
        New = 0,

        /// <summary>An admin has read it and is confirming the problem or weighing the idea.</summary>
        InReview = 1,

        /// <summary>Accepted, and the fix or change is being worked on.</summary>
        InProgress = 2,

        /// <summary>Fixed or implemented. The reporter is emailed.</summary>
        Resolved = 3,

        /// <summary>Not acted on — a duplicate, not reproducible, or out of scope. The reporter is emailed why.</summary>
        Closed = 4
    }
}
