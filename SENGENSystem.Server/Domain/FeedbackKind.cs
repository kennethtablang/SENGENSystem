namespace SENGENSystem.Server.Domain
{
    /// <summary>What a user is telling us. Stored as strings; append new kinds rather than renumbering.</summary>
    public enum FeedbackKind
    {
        /// <summary>Something in SEN-GEN does not work as it should.</summary>
        Bug = 0,

        /// <summary>An idea that would make SEN-GEN easier or more useful.</summary>
        Suggestion = 1,

        /// <summary>Anything else — a question, a compliment, a general remark.</summary>
        General = 2
    }
}
