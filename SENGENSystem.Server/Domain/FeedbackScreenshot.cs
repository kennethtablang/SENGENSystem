namespace SENGENSystem.Server.Domain
{
    /// <summary>
    /// The optional picture attached to a <see cref="FeedbackReport"/>. Kept in its own table, like
    /// <see cref="UserAvatar"/>, so listing reports never drags image bytes along. The client
    /// re-encodes the picture before upload, which strips its metadata; the server still checks the
    /// bytes are an allowed image type.
    /// </summary>
    public class FeedbackScreenshot
    {
        public Guid FeedbackReportId { get; set; }

        public FeedbackReport? FeedbackReport { get; set; }

        public byte[] Content { get; set; } = [];

        /// <summary>image/jpeg, image/png, or image/webp — taken from the bytes, not the upload's claim.</summary>
        public string ContentType { get; set; } = "image/jpeg";
    }
}
