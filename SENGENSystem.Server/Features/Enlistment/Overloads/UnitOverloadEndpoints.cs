using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Enlistment.Overloads
{
    public record UnitOverloadRequest(int? MaxUnits, string? Reason);

    public record OverloadStudentDto(
        Guid RegistrationId, string Name, string StudentNumber, string Program, int YearLevel,
        int HeldUnits, int? OverloadUnits);

    public record UnitOverloadDto(
        Guid RegistrationId, string Name, string StudentNumber, string Program, int YearLevel,
        int MaxUnits, int HeldUnits, string Reason, string GrantedBy, string GrantedAtUtc);

    /// <summary>
    /// Vertical slice (FR-ENL-26): the Registrar's manual override of the per-student unit limit.
    /// A student who needs more than the limit this term (25 units unless the Parameters page says
    /// otherwise) can only get it here: the Registrar finds them, sets their limit for the active
    /// term with a reason, and can change or remove it later. Each change is audited and the
    /// student is told. Under Enlistment approvals' address, so its role access covers it.
    /// </summary>
    public static class UnitOverloadEndpoints
    {
        /// <summary>The highest limit an overload can set; the Parameters page uses the same 60.</summary>
        public const int MaxOverloadUnits = 60;

        public static IEndpointRouteBuilder MapUnitOverloads(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/enlistment/approvals/overloads")
                .RequireAuthorization(policy => policy.RequireRole(
                    nameof(UserRole.Registrar), nameof(UserRole.SchoolAdmin)));
            group.MapGet("", ListAsync);
            group.MapPut("{registrationId:guid}", GrantAsync);
            group.MapDelete("{registrationId:guid}", RemoveAsync);
            return app;
        }

        private static Task<Semester?> ActiveSemesterAsync(AppDbContext db, CancellationToken ct) =>
            db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);

        private static string Name(StudentRegistration r) => $"{r.LastName}, {r.FirstName}";
        private static string Number(StudentRegistration r) => r.OfficialStudentNumber ?? r.StudentNumber;

        private static async Task<Dictionary<Guid, int>> HeldUnitsAsync(
            AppDbContext db, IReadOnlyCollection<Guid> registrationIds, Guid semesterId, CancellationToken ct) =>
            (await db.SlotRequests.AsNoTracking()
                .Where(r => registrationIds.Contains(r.StudentRegistrationId)
                    && r.Section!.SemesterId == semesterId
                    && (r.Status == SlotRequestStatus.Requested || r.Status == SlotRequestStatus.Approved))
                .Select(r => new { r.StudentRegistrationId, r.Section!.Subject!.Units })
                .ToListAsync(ct))
            .GroupBy(x => x.StudentRegistrationId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Units));

        /// <summary>
        /// This term's overloads, the limit everyone else has, and — when <paramref name="q"/> is
        /// given — up to 15 students matching a name or student number, with the units they hold.
        /// </summary>
        private static async Task<IResult> ListAsync(string? q, AppDbContext db, CancellationToken ct)
        {
            var semester = await ActiveSemesterAsync(db, ct);
            var settings = await db.GetSettingsAsync(ct);
            if (semester is null)
            {
                return Results.Ok(new
                {
                    semester = (string?)null, limit = settings.MaxEnlistmentUnitsPerStudent, maxOverloadUnits = MaxOverloadUnits,
                    overloads = Array.Empty<UnitOverloadDto>(), matches = Array.Empty<OverloadStudentDto>()
                });
            }

            var overloads = await db.UnitOverloads.AsNoTracking().Include(o => o.StudentRegistration)
                .Where(o => o.SemesterId == semester.Id)
                .ToListAsync(ct);

            var matches = new List<StudentRegistration>();
            var term = q?.Trim();
            if (!string.IsNullOrEmpty(term))
            {
                var like = term.ToUpperInvariant();
                matches = await db.StudentRegistrations.AsNoTracking()
                    .Where(r => r.UserId != null
                        && (r.LastName.ToUpper().Contains(like) || r.FirstName.ToUpper().Contains(like)
                            || (r.LastName.ToUpper() + ", " + r.FirstName.ToUpper()).Contains(like)
                            || (r.FirstName.ToUpper() + " " + r.LastName.ToUpper()).Contains(like)
                            || r.StudentNumber.Contains(term)
                            || (r.OfficialStudentNumber != null && r.OfficialStudentNumber.Contains(term))))
                    .OrderBy(r => r.LastName).ThenBy(r => r.FirstName)
                    .Take(15)
                    .ToListAsync(ct);
            }

            var ids = overloads.Select(o => o.StudentRegistrationId).Concat(matches.Select(m => m.Id)).Distinct().ToList();
            var held = await HeldUnitsAsync(db, ids, semester.Id, ct);
            var byStudent = overloads.ToDictionary(o => o.StudentRegistrationId, o => o.MaxUnits);

            return Results.Ok(new
            {
                semester = semester.Name,
                limit = settings.MaxEnlistmentUnitsPerStudent,
                maxOverloadUnits = MaxOverloadUnits,
                overloads = overloads
                    .OrderBy(o => o.StudentRegistration!.LastName).ThenBy(o => o.StudentRegistration!.FirstName)
                    .Select(o => new UnitOverloadDto(
                        o.StudentRegistrationId, Name(o.StudentRegistration!), Number(o.StudentRegistration!),
                        o.StudentRegistration!.Program.ToString(), o.StudentRegistration.YearLevel,
                        o.MaxUnits, held.GetValueOrDefault(o.StudentRegistrationId), o.Reason, o.GrantedByName,
                        DateTime.SpecifyKind(o.GrantedAtUtc, DateTimeKind.Utc).ToString("o")))
                    .ToList(),
                matches = matches.Select(m => new OverloadStudentDto(
                        m.Id, Name(m), Number(m), m.Program.ToString(), m.YearLevel,
                        held.GetValueOrDefault(m.Id), byStudent.TryGetValue(m.Id, out var u) ? u : null))
                    .ToList()
            });
        }

        private static async Task<IResult> GrantAsync(
            Guid registrationId, UnitOverloadRequest request, AppDbContext db, AuditLog audit, Notifier notifier,
            ClaimsPrincipal principal, CancellationToken ct)
        {
            var semester = await ActiveSemesterAsync(db, ct);
            if (semester is null) return Results.Conflict(new { message = "There is no active semester to allow an overload in." });

            var student = await db.StudentRegistrations.FirstOrDefaultAsync(r => r.Id == registrationId, ct);
            if (student is null) return Results.NotFound(new { message = "Student not found." });

            var settings = await db.GetSettingsAsync(ct);
            var limit = settings.MaxEnlistmentUnitsPerStudent;
            var held = await UnitLimits.HeldUnitsAsync(db, student.Id, semester.Id, ct);

            var errors = new Dictionary<string, string[]>();
            var reason = request.Reason?.Trim() ?? string.Empty;
            if (request.MaxUnits is not { } units)
            {
                errors["maxUnits"] = ["Enter the units this student may take this term."];
            }
            else if (units > MaxOverloadUnits)
            {
                errors["maxUnits"] = [$"An overload can be at most {MaxOverloadUnits} units."];
            }
            else if (limit > 0 && units <= limit)
            {
                errors["maxUnits"] = [$"An overload has to be above the {limit}-unit limit everyone has."];
            }
            else if (units < held)
            {
                errors["maxUnits"] = [$"They already hold {held} units this term. Set at least {held}."];
            }
            if (reason.Length < 5)
            {
                errors["reason"] = ["Say why this student may take more units."];
            }
            else if (reason.Length > 500)
            {
                errors["reason"] = ["Keep the reason under 500 characters."];
            }
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var userId = Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub"), out var uid) ? uid : Guid.Empty;
            var byName = await db.Users.AsNoTracking().Where(u => u.Id == userId)
                .Select(u => u.FirstName + " " + u.LastName).FirstOrDefaultAsync(ct) ?? "the Registrar";

            var overload = await db.UnitOverloads.FirstOrDefaultAsync(
                o => o.StudentRegistrationId == student.Id && o.SemesterId == semester.Id, ct);
            var previous = overload?.MaxUnits;
            if (overload is null)
            {
                overload = new UnitOverload { StudentRegistrationId = student.Id, SemesterId = semester.Id };
                db.UnitOverloads.Add(overload);
            }
            overload.MaxUnits = request.MaxUnits!.Value;
            overload.Reason = reason;
            overload.GrantedByUserId = userId;
            overload.GrantedByName = byName;
            overload.GrantedAtUtc = DateTime.UtcNow;

            audit.Record(AuditAction.UnitOverloadGranted,
                (previous is null
                    ? $"Allowed {Number(student)} {Name(student)} up to {overload.MaxUnits} units in {semester.Name}"
                    : $"Changed {Number(student)} {Name(student)}'s overload in {semester.Name} from {previous} to {overload.MaxUnits} units")
                + (limit > 0 ? $" (the limit is {limit})" : "") + $". Reason: {reason}",
                "StudentRegistration", student.Id.ToString());
            if (student.UserId is { } studentUser)
            {
                notifier.Notify(studentUser, NotificationKind.UnitOverload,
                    "Unit overload allowed",
                    $"The Registrar allowed you to take up to {overload.MaxUnits} units this term. You can request more subjects in Subject enlistment.",
                    "/enlistment");
            }
            await db.SaveChangesAsync(ct);

            return Results.Ok(new
            {
                message = previous is null
                    ? $"{Name(student)} may now take up to {overload.MaxUnits} units this term."
                    : $"{Name(student)}'s overload is now {overload.MaxUnits} units.",
                maxUnits = overload.MaxUnits
            });
        }

        private static async Task<IResult> RemoveAsync(
            Guid registrationId, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var semester = await ActiveSemesterAsync(db, ct);
            var overload = semester is null ? null : await db.UnitOverloads.Include(o => o.StudentRegistration)
                .FirstOrDefaultAsync(o => o.StudentRegistrationId == registrationId && o.SemesterId == semester.Id, ct);
            if (overload is null) return Results.NotFound(new { message = "This student has no overload this term." });

            var student = overload.StudentRegistration!;
            var settings = await db.GetSettingsAsync(ct);
            db.UnitOverloads.Remove(overload);
            audit.Record(AuditAction.UnitOverloadRemoved,
                $"Removed {Number(student)} {Name(student)}'s {overload.MaxUnits}-unit overload in {semester!.Name}.",
                "StudentRegistration", student.Id.ToString());
            if (student.UserId is { } studentUser)
            {
                notifier.Notify(studentUser, NotificationKind.UnitOverload,
                    "Unit overload removed",
                    settings.MaxEnlistmentUnitsPerStudent > 0
                        ? $"Your unit limit this term is back to {settings.MaxEnlistmentUnitsPerStudent} units. Subjects you already have stay."
                        : "Your unit overload was removed. Subjects you already have stay.",
                    "/enlistment");
            }
            await db.SaveChangesAsync(ct);

            return Results.Ok(new { message = $"{Name(student)}'s overload was removed. Subjects they already hold stay." });
        }
    }
}
