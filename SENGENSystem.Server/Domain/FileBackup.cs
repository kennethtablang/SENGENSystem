namespace SENGENSystem.Server.Domain
{
    /// <summary>How often the system prepares a backup of the uploaded files. Stored as text: append, never rename.</summary>
    public enum FileBackupFrequency
    {
        Off = 0,
        Daily = 1,
        Weekly = 2,
        Monthly = 3
    }

    public enum FileBackupStatus
    {
        /// <summary>Listed and waiting to be downloaded. Nothing is removed from the system.</summary>
        Ready = 0,

        /// <summary>The whole ZIP reached the Academic Head. The files are removed on the date set, if one is.</summary>
        Downloaded = 1,

        /// <summary>The files were removed from the system; the ZIP holds the only copy.</summary>
        Cleared = 2
    }

    /// <summary>
    /// A set of uploaded files to keep outside the system, because its storage is small. Only the list is
    /// stored; the ZIP is made while it is downloaded, so a backup never takes the space it should free.
    /// </summary>
    public class FileBackup
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>Also the ZIP's file name, e.g. "SENGEN-files-2026-12-20".</summary>
        public string Name { get; set; } = string.Empty;

        public FileBackupStatus Status { get; set; } = FileBackupStatus.Ready;

        /// <summary>Made by the schedule rather than by a person.</summary>
        public bool IsAutomatic { get; set; }

        public string? CreatedByName { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public int FileCount { get; set; }

        public int StudentCount { get; set; }

        public long TotalBytes { get; set; }

        public bool HasMedical { get; set; }

        /// <summary>Set when a download begins. From then on no file may join, so the ZIP holds all that is removed later.</summary>
        public DateTime? DownloadStartedAtUtc { get; set; }

        /// <summary>The size of the last ZIP sent whole; the browser must report the same size.</summary>
        public long? ZipBytes { get; set; }

        public DateTime? DownloadedAtUtc { get; set; }

        public string? DownloadedByName { get; set; }

        /// <summary>When the files are removed from the system. Null keeps them.</summary>
        public DateTime? RemoveAfterUtc { get; set; }

        public DateTime? ClearedAtUtc { get; set; }

        public ICollection<FileBackupItem> Items { get; set; } = new List<FileBackupItem>();
    }

    /// <summary>One file in a backup, with enough about it to find it in the ZIP years later.</summary>
    public class FileBackupItem
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid BackupId { get; set; }

        public FileBackup? Backup { get; set; }

        /// <summary>The <see cref="StoredFile"/>. Not a foreign key: a student may still delete their own photo.</summary>
        public Guid FileId { get; set; }

        /// <summary>Folder and file name inside the ZIP.</summary>
        public string Path { get; set; } = string.Empty;

        public string StudentNumber { get; set; } = string.Empty;

        public string StudentName { get; set; } = string.Empty;

        public string Program { get; set; } = string.Empty;

        public string Section { get; set; } = string.Empty;

        public string Term { get; set; } = string.Empty;

        /// <summary>What the file is, e.g. "Journal photo".</summary>
        public string Kind { get; set; } = string.Empty;

        public long SizeBytes { get; set; }
    }
}
