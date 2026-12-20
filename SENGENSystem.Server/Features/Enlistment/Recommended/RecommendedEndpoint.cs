using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Enlistment.Recommended
{
    /// <summary>
    /// GET /api/enlistment/recommended?block= — the student's own recommended subjects for the active term, each with
    /// one class. Shown before they are cleared to enlist too, so they know early what they will take.
    /// </summary>
    public static class RecommendedEndpoint
    {
        public static IEndpointRouteBuilder MapRecommendedSubjects(this IEndpointRouteBuilder app)
        {
            // The School Admin opens the Enlistment page as well, and has no student record: the answer is then empty.
            app.MapGet("/api/enlistment/recommended", HandleAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student), nameof(UserRole.SchoolAdmin)));
            return app;
        }

        private static async Task<IResult> HandleAsync(string? block, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);
            if (semester is null) return Results.BadRequest(new { message = "No active semester has been set up yet." });

            var student = (await EnlistmentEligibility.ResolveAsync(principal, db, ct)).Registration;
            var plan = await EnlistmentPlanner.ResolveAsync(db, student, semester, ct);
            return Results.Ok(new
            {
                recommendation = student is null ? null : await SubjectRecommender.ForStudentAsync(db, student, plan, semester, block, ct)
            });
        }
    }
}
