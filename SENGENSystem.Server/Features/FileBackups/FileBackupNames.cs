using System.Text;

namespace SENGENSystem.Server.Features.FileBackups
{
    /// <summary>
    /// Folder and file names inside a backup: Term / Program / Section / SURNAME, First (number) / OJT or
    /// Clearance. Every file name starts with the student's name, so a file still says whose it is after it
    /// is copied out of its folder. Kept short, because Windows cannot open paths over 260 characters.
    /// </summary>
    internal static class FileBackupNames
    {
        private const int MaxFolder = 52;
        private const int MaxFile = 90;

        private static readonly char[] Forbidden = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

        /// <summary>Text made safe as one part of a path on Windows, on a Mac and inside a ZIP.</summary>
        public static string Safe(string? text, int max)
        {
            var kept = new StringBuilder();
            foreach (var c in (text ?? string.Empty).Normalize(NormalizationForm.FormC))
            {
                var next = c is '–' or '—' ? '-' : Forbidden.Contains(c) || char.IsControl(c) || char.IsWhiteSpace(c) ? ' ' : c;
                if (next == ' ' && (kept.Length == 0 || kept[^1] == ' ')) continue;
                kept.Append(next);
            }
            var name = kept.ToString();
            if (name.Length > max) name = name[..(char.IsHighSurrogate(name[max - 1]) ? max - 1 : max)];
            // Windows drops dots and spaces at the end of a name, which would make it another name.
            name = name.Trim().TrimEnd('.', ' ');
            return name.Length == 0 ? "Unnamed" : name;
        }

        public static string Extension(string contentType) => contentType switch
        {
            "application/pdf" => ".pdf",
            "image/png" => ".png",
            _ => ".jpg"
        };

        public static string Student(string lastName, string firstName) => Safe($"{lastName}, {firstName}", 34);

        /// <summary>The full path of one file. <paramref name="what"/> says what it is, and its date.</summary>
        public static string Path(string term, string program, string section, string lastName, string firstName, string number,
            string area, string what, string contentType)
        {
            var student = Student(lastName, firstName);
            return string.Join('/', Safe(term, 36), Safe(program, 15), Safe(section, 15),
                Safe($"{student} ({number})", MaxFolder), area, Safe($"{student} - {what}", MaxFile) + Extension(contentType));
        }

        /// <summary>Two files of one name in a folder become "name" and "name (2)".</summary>
        public static string Unique(string path, ISet<string> taken)
        {
            if (taken.Add(path)) return path;
            var dot = path.LastIndexOf('.');
            for (var n = 2; ; n++)
            {
                var next = $"{path[..dot]} ({n}){path[dot..]}";
                if (taken.Add(next)) return next;
            }
        }
    }
}
