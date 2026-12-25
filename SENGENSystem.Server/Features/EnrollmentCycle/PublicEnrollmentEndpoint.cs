using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.EnrollmentCycle
{
    /// <summary>
    /// What the signed-out landing page shows live: the current term and where it is in enrollment,
    /// whether new-student registration and returning-student term activation are taking requests,
    /// and the Registrar's admission requirement catalog. All of it is what a student would be told
    /// at the Admission Office counter: no names, counts or anything about a person. The answer may
    /// be cached for a minute, so a stage change shows on the landing page within a minute.
    /// </summary>
    public static class PublicEnrollmentEndpoint
    {
        public record PublicStage(string Value, string Label);

        public record PublicTerm(string Name, string Stage, string StageLabel, IReadOnlyList<PublicStage> Stages, DateOnly StartDate, DateOnly EndDate);

        public record PublicGate(bool Open, string? Reason);

        public record PublicProgram(string Code, string Name);

        public record PublicRequirement(
            string Name, string? Description, bool NewStudents, bool Transferees, bool NeededToEnlist, IReadOnlyList<string> Programs);

        public record PublicEnrollment(
            PublicTerm? Term, PublicGate Registration, PublicGate TermActivation,
            IReadOnlyList<PublicProgram> Programs, IReadOnlyList<PublicRequirement> Requirements);

        /// <summary>The programs' names as students know them; the codes are the enum names.</summary>
        public static readonly IReadOnlyDictionary<ProgramTrack, string> ProgramNames = new Dictionary<ProgramTrack, string>
        {
            [ProgramTrack.ITP] = "Information Technology Program",
            [ProgramTrack.HRS] = "Hospitality and Restaurant Services",
            [ProgramTrack.HRA] = "Hotel and Restaurant Administration"
        };

        public const string TermActivationClosedReason =
            "Term activation for returning students is closed right now. The Registrar opens it before each term.";

        public static IEndpointRouteBuilder MapPublicEnrollment(this IEndpointRouteBuilder app)
        {
            app.MapGet("/api/public/enrollment", GetAsync).AllowAnonymous();
            return app;
        }

        private static async Task<IResult> GetAsync(AppDbContext db, HttpContext http, CancellationToken cancellationToken)
        {
            var semester = await db.Semesters.AsNoTracking()
                .Where(s => s.IsActive)
                .Select(s => new { s.Name, s.EnrollmentStage, s.StartDate, s.EndDate })
                .FirstOrDefaultAsync(cancellationToken);

            var registration = await EnrollmentCyclePolicy.CheckRegistrationAsync(db, cancellationToken);
            var settings = await db.GetSettingsAsync(cancellationToken);

            var requirements = await db.AdmissionRequirements.AsNoTracking()
                .Where(r => r.IsActive && r.Programs.Any())
                .OrderBy(r => r.SortOrder).ThenBy(r => r.Name)
                .Select(r => new
                {
                    r.Name,
                    r.Description,
                    r.AppliesToNewStudents,
                    r.AppliesToTransferees,
                    r.IsRequiredForAuthorization,
                    Programs = r.Programs.Select(p => p.Program).ToList()
                })
                .ToListAsync(cancellationToken);

            var order = EnrollmentCyclePolicy.Order;
            var term = semester is null ? null : new PublicTerm(
                semester.Name,
                semester.EnrollmentStage.ToString(),
                EnrollmentCyclePolicy.Label(semester.EnrollmentStage),
                order.Select(s => new PublicStage(s.ToString(), EnrollmentCyclePolicy.Label(s))).ToList(),
                semester.StartDate,
                semester.EndDate);

            var body = new PublicEnrollment(
                term,
                semester is null
                    ? new PublicGate(false, "Registration hasn't opened yet: no term is set up. Please check back, or contact the Admission Office.")
                    : new PublicGate(registration.Open, registration.Reason),
                settings.TermActivationOpen && semester is not null
                    ? new PublicGate(true, null)
                    : new PublicGate(false, TermActivationClosedReason),
                ProgramNames.Select(p => new PublicProgram(p.Key.ToString(), p.Value)).ToList(),
                requirements.Select(r => new PublicRequirement(
                    r.Name, r.Description, r.AppliesToNewStudents, r.AppliesToTransferees, r.IsRequiredForAuthorization,
                    r.Programs.OrderBy(p => p).Select(p => p.ToString()).ToList())).ToList());

            http.Response.Headers.CacheControl = "public, max-age=60";
            return Results.Ok(body);
        }
    }
}
