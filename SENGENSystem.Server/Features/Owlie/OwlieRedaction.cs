using System.Text.RegularExpressions;

namespace SENGENSystem.Server.Features.Owlie
{
    /// <summary>
    /// Takes personal details out of what is sent to the AI service (Data Privacy Act of 2012, RA 10173:
    /// collect and share only what the purpose needs). Owlie answers how-to questions; it never needs an
    /// email, a phone number, an ID number or a password, so those are replaced before anything leaves the
    /// server, whatever the browser sent. The browser runs the same patterns first (owlie/privacy.js), so
    /// the person sees exactly what was sent. Keep the two in step.
    /// </summary>
    public static partial class OwlieRedaction
    {
        public const string Email = "[email removed]";
        public const string Phone = "[phone number removed]";
        public const string IdNumber = "[ID number removed]";
        public const string Secret = "[removed]";

        // A password, PIN or one-time code typed after its name: "my password is Hello123", "OTP: 482913".
        // Words that describe a password rather than being one ("my password is wrong") are left alone.
        [GeneratedRegex(@"\b(password|passwd|passcode|pin|otp|one-time code|sign-in code|verification code)(\s*(?:is|:|=)\s*)(?!(?:wrong|incorrect|invalid|expired|not|too|required|correct|right|the|a|an|still|already|case|being|empty|blank|forgotten|lost|changed|reset|weak|short|long|same|different|working|accepted)\b)(\S+)", RegexOptions.IgnoreCase)]
        private static partial Regex SecretPattern();

        [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+")]
        private static partial Regex EmailPattern();

        // Philippine mobile numbers: 09171234567, 0917 123 4567, +63 917-123-4567, 639171234567.
        [GeneratedRegex(@"(?<![\d])(?:\+?63|0)\s?9\d{2}[\s-]?\d{3}[\s-]?\d{4}(?![\d])")]
        private static partial Regex PhonePattern();

        // Student numbers (2026-000015), Student IDs (02000123456), LRNs and other long ID numbers. A school
        // year ("2026-2027") or a date has too few digits after the dash to match.
        [GeneratedRegex(@"(?<![\d-])(?:\d{4}-\d{5,8}|\d{9,14})(?![\d-])")]
        private static partial Regex IdPattern();

        /// <summary>The text with personal details replaced, and whether anything was.</summary>
        public static (string Text, bool Changed) Redact(string text)
        {
            var result = SecretPattern().Replace(text, m => m.Groups[1].Value + m.Groups[2].Value + Secret);
            result = EmailPattern().Replace(result, Email);
            result = PhonePattern().Replace(result, Phone);
            result = IdPattern().Replace(result, IdNumber);
            return (result, !string.Equals(result, text, StringComparison.Ordinal));
        }
    }
}
