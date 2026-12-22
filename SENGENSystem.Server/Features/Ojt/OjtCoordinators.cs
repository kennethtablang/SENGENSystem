using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Ojt
{
    public record OjtCoordinatorRequest(List<string>? Programs);

    /// <summary>Marks an OJT monitoring address an OJT Coordinator may use. Everything unmarked stays with the Academic Head.</summary>
    public sealed class CoordinatorsTooAttribute : Attribute;

    /// <summary>
    /// Which students this request may touch: all of them for the Academic Head (<see cref="Programs"/> null), or
    /// only those of the programs an OJT Coordinator was given. The gate fills it; the lists filter by it.
    /// </summary>
    public sealed class OjtScope
    {
        public IReadOnlyCollection<ProgramTrack>? Programs { get; set; }

        public bool IsCoordinator => Programs is not null;

        public bool Covers(StudentRegistration student) => Programs is null || Programs.Contains(student.Program);
    }

    /// <summary>
    /// OJT Coordinators: faculty members the Academic Head puts in charge of a program's OJT students. They do the
    /// daily work (attendance, duty days, journals, agency details, duty hours). What binds the school or ends an
    /// OJT stays with the Academic Head, and so do medical certificates.
    /// </summary>
    public static class OjtCoordinators
    {
        public const string Page = "/ojt/monitoring";

        /// <summary>The OJT overview, which a coordinator also sees.</summary>
        public const string Home = "/ojt/home";

        public static TBuilder CoordinatorsToo<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
            builder.WithMetadata(new CoordinatorsTooAttribute());

        /// <summary>The programs an account coordinates; none unless it is an active faculty member.</summary>
        public static async Task<List<ProgramTrack>> ProgramsAsync(AppDbContext db, Guid userId, CancellationToken ct) =>
            await Active(db).Where(c => c.UserId == userId).Select(c => c.Program).ToListAsync(ct);

        /// <summary>Assignments in force: one left behind by an account that was closed or changed role gives nothing.</summary>
        public static IQueryable<OjtCoordinator> Active(AppDbContext db) =>
            db.OjtCoordinators.AsNoTracking().Where(c => c.User!.IsActive && c.User.Role == UserRole.FacultyMember);

        /// <summary>The Academic Heads, and the coordinators of the student's program.</summary>
        public static async Task<List<Guid>> ReviewerIdsAsync(AppDbContext db, ProgramTrack program, CancellationToken ct) =>
            (await OjtStudentEndpoints.AcademicHeadIdsAsync(db, ct))
                .Union(await Active(db).Where(c => c.Program == program).Select(c => c.UserId).ToListAsync(ct)).ToList();

        /// <summary>
        /// Lets a coordinator through to the addresses marked for them, for their own programs' students only. It
        /// lends the Academic Head's role for this one request, so the role check on the group stays as it is.
        /// </summary>
        public static IApplicationBuilder UseOjtCoordinators(this IApplicationBuilder app) =>
            app.Use(async (context, next) =>
            {
                if (context.GetEndpoint()?.Metadata.GetMetadata<CoordinatorsTooAttribute>() is null
                    || context.User.Identity is not ClaimsIdentity { IsAuthenticated: true } identity
                    || Common.Auth.RoleAccess.RoleOf(context.User) != UserRole.FacultyMember
                    || OjtCommon.UserId(context.User) is not { } userId)
                {
                    await next();
                    return;
                }

                var ct = context.RequestAborted;
                var db = context.RequestServices.GetRequiredService<AppDbContext>();
                var programs = await ProgramsAsync(db, userId, ct);
                if (programs.Count > 0)
                {
                    var (named, program) = await ProgramOfAsync(context.Request.RouteValues, db, ct);
                    if (named && (program is null || !programs.Contains(program.Value)))
                    {
                        context.Response.StatusCode = StatusCodes.Status404NotFound; // the same for "no such record" and "not yours"
                        await context.Response.WriteAsJsonAsync(new { message = "Not found among the students you coordinate." }, ct);
                        return;
                    }
                    context.RequestServices.GetRequiredService<OjtScope>().Programs = programs;
                    identity.AddClaim(new Claim(identity.RoleClaimType, nameof(UserRole.AcademicHead)));
                }
                await next();
            });

        /// <summary>The program of the student whose record the address names, if it names one.</summary>
        private static async Task<(bool Named, ProgramTrack? Program)> ProgramOfAsync(RouteValueDictionary route, AppDbContext db, CancellationToken ct)
        {
            Guid? Id(string key) => Guid.TryParse(route[key]?.ToString(), out var id) ? id : null;
            if (Id("ojtId") is { } ojt)
                return (true, await db.StudentOjts.Where(o => o.Id == ojt).Select(o => (ProgramTrack?)o.StudentRegistration!.Program).FirstOrDefaultAsync(ct));
            if (Id("dayId") is { } day)
                return (true, await db.DutyDays.Where(d => d.Id == day).Select(d => (ProgramTrack?)d.Placement!.StudentOjt!.StudentRegistration!.Program).FirstOrDefaultAsync(ct));
            if (Id("id") is { } placement)
                return (true, await db.OjtPlacements.Where(p => p.Id == placement).Select(p => (ProgramTrack?)p.StudentOjt!.StudentRegistration!.Program).FirstOrDefaultAsync(ct));
            return (route.Keys.Any(k => k.EndsWith("id", StringComparison.OrdinalIgnoreCase)), null);
        }

        public static IEndpointRouteBuilder MapOjtCoordinators(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/ojt/admin/coordinators").RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.AcademicHead)));
            group.MapGet("", ListAsync);
            group.MapPut("{userId:guid}", SaveAsync);
            return app;
        }

        // GET /api/ojt/admin/coordinators — every active faculty member, with the programs they coordinate.
        private static async Task<IResult> ListAsync(AppDbContext db, CancellationToken ct)
        {
            var assigned = (await Active(db).ToListAsync(ct)).ToLookup(c => c.UserId, c => c.Program.ToString());
            var faculty = await db.Users.AsNoTracking().Where(u => u.IsActive && u.Role == UserRole.FacultyMember)
                .OrderBy(u => u.LastName).ThenBy(u => u.FirstName).ToListAsync(ct);
            return Results.Ok(new
            {
                programs = Enum.GetValues<ProgramTrack>().Select(p => new { program = p.ToString(), label = OjtCommon.ProgramLabel(p) }),
                faculty = faculty.Select(u => new { id = u.Id, name = u.FullName, email = u.Email, programs = assigned[u.Id].Order() })
            });
        }

        // PUT /api/ojt/admin/coordinators/{userId} {programs} — the full list; empty ends the assignment.
        private static async Task<IResult> SaveAsync(Guid userId, OjtCoordinatorRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var wanted = new HashSet<ProgramTrack>();
            foreach (var name in request.Programs ?? [])
            {
                if (!Enum.TryParse<ProgramTrack>(name, out var program) || !Enum.IsDefined(program)) return Results.BadRequest(new { message = "Unknown program." });
                wanted.Add(program);
            }
            var faculty = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (faculty is null) return Results.NotFound(new { message = "Faculty member not found." });
            if (wanted.Count > 0 && (faculty.Role != UserRole.FacultyMember || !faculty.IsActive))
            {
                return Results.BadRequest(new { message = "Only an active faculty member can be an OJT Coordinator." });
            }

            var current = await db.OjtCoordinators.Where(c => c.UserId == userId).ToListAsync(ct);
            var removed = current.Where(c => !wanted.Contains(c.Program)).ToList();
            var added = wanted.Except(current.Select(c => c.Program)).Order().ToList();
            if (removed.Count == 0 && added.Count == 0) return Results.Ok(new { message = "No change." });

            db.OjtCoordinators.RemoveRange(removed);
            db.OjtCoordinators.AddRange(added.Select(p => new OjtCoordinator { UserId = userId, Program = p, AssignedByUserId = OjtCommon.UserId(principal)!.Value }));
            static string List(IEnumerable<ProgramTrack> programs) => string.Join(", ", programs.Order());
            var now = wanted.Count == 0 ? $"{faculty.FullName} is no longer an OJT Coordinator." : $"{faculty.FullName} is now OJT Coordinator for {List(wanted)}.";
            audit.Record(AuditAction.OjtCoordinatorChanged, $"{now} Before: {(current.Count == 0 ? "none" : List(current.Select(c => c.Program)))}.", nameof(OjtCoordinator), userId.ToString());
            if (faculty.IsActive)
            {
                notifier.Notify(userId, NotificationKind.Ojt, wanted.Count == 0 ? "You are no longer an OJT Coordinator" : "You are an OJT Coordinator",
                    wanted.Count == 0 ? "The Academic Head ended your assignment." : $"You monitor the OJT students of {List(wanted)}. Open OJT monitoring to review their duty days.",
                    wanted.Count == 0 ? null : Page);
            }
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                return Results.Conflict(new { message = "Someone else changed this at the same time. Reload the page and try again." });
            }
            return Results.Ok(new { message = now });
        }
    }
}
