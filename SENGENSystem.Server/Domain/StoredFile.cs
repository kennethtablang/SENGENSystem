namespace SENGENSystem.Server.Domain
{
    /// <summary>
    /// An uploaded file shared by the OJT and Clearance subsystems (spec "FileAttachment", SH-06):
    /// signed MOA scans, journal photos, medical certificates, proof of settlement. Only PDF, JPEG
    /// and PNG are accepted, checked from the bytes rather than the upload's claim. Kept in its own
    /// table so listing the records that point at a file never drags its bytes along.
    /// </summary>
    public class StoredFile
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string FileName { get; set; } = string.Empty;

        /// <summary>application/pdf, image/jpeg or image/png — sniffed from the content.</summary>
        public string ContentType { get; set; } = string.Empty;

        public long SizeBytes { get; set; }

        public byte[] Content { get; set; } = [];

        public Guid UploadedByUserId { get; set; }

        public DateTime UploadedAtUtc { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Health papers (medical certificate) are sensitive personal information under RA 10173:
        /// every view of one is written to the audit trail (NFR-11).
        /// </summary>
        public bool IsSensitive { get; set; }

        /// <summary>When the content was removed after it was downloaded in a backup. The row stays, so its record does.</summary>
        public DateTime? ArchivedAtUtc { get; set; }
    }
}
