using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Feedback
{
    /// <summary>
    /// The two emails a reporter receives: a thank-you the moment a report arrives, and the outcome
    /// when an admin resolves or closes it. Both carry the reference so the reporter can match them.
    /// </summary>
    internal static class FeedbackEmails
    {
        public static string KindLabel(FeedbackKind kind) => kind switch
        {
            FeedbackKind.Bug => "bug report",
            FeedbackKind.Suggestion => "suggestion",
            _ => "feedback"
        };

        public static (string Subject, string Body) ThankYou(FeedbackReport r, string link) =>
            ($"Thank you for your {KindLabel(r.Kind)} ({r.Reference})",
             EmailLayout.Wrap(
                $"<h2>Thank you for helping improve SEN-GEN</h2>" +
                $"<p>Hi {EmailLayout.Escape(FirstName(r.ReporterName))},</p>" +
                $"<p>We received your {KindLabel(r.Kind)} and we appreciate you taking the time to send it. " +
                "Reports like yours are how SEN-GEN gets better for every student and staff member.</p>" +
                $"<p><strong>Reference:</strong> {EmailLayout.Escape(r.Reference)}<br>" +
                $"<strong>Subject:</strong> {EmailLayout.Escape(r.Title)}</p>" +
                (r.Kind == FeedbackKind.Bug
                    ? "<p>An administrator will look into it. <strong>We will email you again as soon as it is fixed.</strong></p>"
                    : "<p>An administrator will review it. We will email you again once a decision is made.</p>") +
                $"<p>You can follow its status any time under <a href=\"{EmailLayout.Escape(link)}\">Report a problem</a> in SEN-GEN.</p>"));

        public static (string Subject, string Body) Outcome(FeedbackReport r, string link)
        {
            var resolved = r.Status == FeedbackStatus.Resolved;
            var subject = resolved
                ? (r.Kind == FeedbackKind.Bug
                    ? $"Fixed: your bug report {r.Reference}"
                    : $"Done: your {KindLabel(r.Kind)} {r.Reference}")
                : $"Update on your {KindLabel(r.Kind)} {r.Reference}";

            var heading = resolved
                ? (r.Kind == FeedbackKind.Bug ? "Good news: the problem you reported has been fixed" : "Good news: your feedback has been acted on")
                : "Your report has been reviewed";

            var lead = resolved
                ? (r.Kind == FeedbackKind.Bug
                    ? "The bug you reported has been taken care of. Thank you again for letting us know. You helped fix it for everyone."
                    : "Your feedback has been acted on. Thank you for helping shape SEN-GEN.")
                : "An administrator reviewed your report and closed it without a change to the system. "
                  + "The note below explains why. Thank you for taking the time to report it.";

            var body = EmailLayout.Wrap(
                $"<h2>{heading}</h2>" +
                $"<p>Hi {EmailLayout.Escape(FirstName(r.ReporterName))},</p>" +
                $"<p>{lead}</p>" +
                $"<p><strong>Reference:</strong> {EmailLayout.Escape(r.Reference)}<br>" +
                $"<strong>Subject:</strong> {EmailLayout.Escape(r.Title)}</p>" +
                (string.IsNullOrWhiteSpace(r.ResponseToReporter)
                    ? ""
                    : $"<p><strong>Note from the SEN-GEN team:</strong><br>{EmailLayout.Escape(r.ResponseToReporter).Replace("\n", "<br>")}</p>") +
                (resolved && r.Kind == FeedbackKind.Bug
                    ? "<p>If you still run into the problem, send a new report and mention this reference.</p>"
                    : "") +
                $"<p><a href=\"{EmailLayout.Escape(link)}\">View your reports in SEN-GEN</a></p>");

            return (subject, body);
        }

        private static string FirstName(string fullName)
        {
            var first = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return string.IsNullOrEmpty(first) ? "there" : first;
        }
    }
}
