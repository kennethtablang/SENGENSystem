using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Documents
{
    /// <summary>
    /// Sorting for the checklist columns the work queues display but SQL cannot compute: each is
    /// worked out from only the papers that <i>apply</i> to the student's program and type
    /// (<see cref="DocumentChecklist.Applicable"/>), exactly as the row shows it. Sorting these in
    /// SQL counted every paper on file instead, so "2/4" could land after "3/4" when ascending.
    /// <para>
    /// Used by the Document requirements board, Pre-authorization and Registration (SIS) queues for
    /// the keys in <see cref="Handles"/>; the caller loads the filtered rows and pages the result
    /// with <c>ToPaged</c>. Ties fall back to the name as displayed (first name, then surname).
    /// </para>
    /// </summary>
    internal static class ChecklistOrdering
    {
        public static bool Handles(string? key) =>
            key is "clearance" or "submittedcount" or "documentssubmitted" or "iscomplete"
                or "lastsubmittedon" or "authorization";

        public static IEnumerable<StudentRegistration> Order(
            IEnumerable<StudentRegistration> rows, string key, bool desc, RequirementCatalog catalog)
        {
            var shown = rows.Select(r => (Row: r, Docs: DocumentChecklist.Applicable(r, catalog))).ToList();

            IOrderedEnumerable<(StudentRegistration Row, List<RegistrationDocument> Docs)> ordered = key switch
            {
                // "Clearable" (nothing gating outstanding), then "Waiting on 1", "Waiting on 2", ...
                "clearance" => By(shown, x => DocumentChecklist.MissingAuthorizationRequirements(x.Docs, catalog).Count, desc),
                // "x/y": by papers received, then by how many apply.
                "submittedcount" or "documentssubmitted" => desc
                    ? shown.OrderByDescending(x => DocumentChecklist.SubmittedCount(x.Docs)).ThenByDescending(x => x.Docs.Count)
                    : shown.OrderBy(x => DocumentChecklist.SubmittedCount(x.Docs)).ThenBy(x => x.Docs.Count),
                // "Complete" before "Incomplete" ascending, as the labels read.
                "iscomplete" => By(shown, x => DocumentChecklist.IsComplete(x.Docs) ? 0 : 1, desc),
                // A checklist with nothing received yet ("—") sorts last either way.
                "lastsubmittedon" => desc
                    ? shown.OrderBy(x => LastReceived(x.Docs) is null).ThenByDescending(x => LastReceived(x.Docs))
                    : shown.OrderBy(x => LastReceived(x.Docs) is null).ThenBy(x => LastReceived(x.Docs)),
                // As the labels read: "Authorized", "Blocked", "Ready to authorize".
                "authorization" => By(shown, x => x.Row.IsPreAuthorized ? 0
                    : x.Row.Status == RegistrationStatus.Confirmed
                      && DocumentChecklist.MissingAuthorizationRequirements(x.Docs, catalog).Count == 0 ? 2 : 1, desc),
                _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Not a checklist sort key.")
            };

            return ordered
                .ThenBy(x => x.Row.FirstName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Row.LastName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Row.Id)
                .Select(x => x.Row);
        }

        private static IOrderedEnumerable<T> By<T>(IEnumerable<T> rows, Func<T, int> rank, bool desc) =>
            desc ? rows.OrderByDescending(rank) : rows.OrderBy(rank);

        private static DateOnly? LastReceived(IEnumerable<RegistrationDocument> docs) =>
            docs.Where(d => d.Status != DocumentStatus.NotSubmitted).Max(d => d.SubmittedOn);
    }
}
