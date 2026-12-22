using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Documents;
using SENGENSystem.Server.Features.Registration.Manage;
using SENGENSystem.Server.Features.Registration.TransfereeEvaluation;

namespace SENGENSystem.Server.Features.Registration.Shift
{
    public record ShiftProgramRequest(string? Program, Guid? SemesterId, string? Reason);

    /// <summary>A subject of the new curriculum credited at once, and what it was credited from.</summary>
    public record ShiftCarryOverDto(Guid SubjectId, string Code, string Title, int Units, string Source);

    /// <summary>
    /// FR-SIS-22: a student shifts to another course of the school (a shiftee). Unlike correcting a program
    /// entered by mistake (<see cref="AdmissionChange"/>), the student has history: subjects passed in the old
    /// course that the new curriculum also has must carry over, and the rest must be ruled on.
    ///
    /// The shift reuses the transferee credit evaluation (FR-EVAL): the evaluation is pinned to the new course's
    /// curriculum, every subject of it the student passed (same subject or same code, as general education and
    /// NSTP subjects are shared between programs) or was credited for from a previous school is credited at
    /// once, and the Registrar decides the rest on the Evaluate transferee page. Until it is completed the
    /// student cannot enlist, exactly as a transferee; completing it sets their year level. Their results in
    /// the old course stay on file, and each shift is kept in <see cref="ProgramShift"/>.
    /// </summary>
    public static class ShiftProgramEndpoints
    {
        private const int ReasonMax = 500;
        private const int SourceMax = 150;

        public static IEndpointRouteBuilder MapShiftProgram(this IEndpointRouteBuilder app)
        {
            // Behind the Registration (SIS) page, which both offices have (and a role given it acts as the
            // Admission Officer); shifting itself is the Registrar's, like confirming, so it is checked
            // inside. Admins arrive through the claims transformation.
            app.MapGet("/api/registration/{id:guid}/shift", PreviewAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Registrar), nameof(UserRole.AdmissionOfficer)));
            app.MapPost("/api/registration/{id:guid}/shift", ShiftAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Registrar), nameof(UserRole.AdmissionOfficer)));
            return app;
        }

        private static IResult? RegistrarOnly(ClaimsPrincipal principal) =>
            principal.IsInRole(nameof(UserRole.Registrar))
                ? null
                : Results.Json(new { message = "Only the Registrar can shift a student to another course." },
                    statusCode: StatusCodes.Status403Forbidden);

        private sealed record Plan(
            List<string> Blockers,
            Semester? Semester,
            Domain.Curriculum? Curriculum,
            List<Subject> Subjects,
            List<ShiftCarryOverDto> CarryOver,
            Domain.TransfereeEvaluation? Evaluation);

        // GET /api/registration/{id}/shift?program=&semesterId= — the choices, and what a shift would do.
        private static async Task<IResult> PreviewAsync(
            Guid id, string? program, Guid? semesterId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            if (RegistrarOnly(principal) is { } refused) return refused;
            var registration = await db.StudentRegistrations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
            if (registration is null) return Results.NotFound(new { message = "Registration not found." });

            var terms = await OpenTermsAsync(db, ct);
            var target = ParseProgram(program);
            var term = semesterId ?? terms.FirstOrDefault(t => t.IsActive)?.Id ?? terms.FirstOrDefault()?.Id;
            var plan = target is { } p ? await PlanAsync(db, registration, p, term, ct) : null;

            return Results.Ok(new
            {
                currentProgram = registration.Program.ToString(),
                shiftedFrom = registration.ShiftedFromProgram?.ToString(),
                programs = Enum.GetNames<ProgramTrack>().Where(n => n != registration.Program.ToString()),
                terms = terms.Select(t => new { id = t.Id, name = t.Name, isActive = t.IsActive }),
                program = target?.ToString(),
                semesterId = term,
                blockers = plan?.Blockers ?? (target is null && program is not null ? ["Choose a course."] : []),
                curriculumName = plan?.Curriculum is { } c ? $"{c.ProgramCode} — {c.ProgramName}" : null,
                subjectsInCurriculum = plan?.Subjects.Count ?? 0,
                carryOver = plan?.CarryOver ?? [],
                replacesEvaluation = plan?.Evaluation?.Status.ToString()
            });
        }

        // POST /api/registration/{id}/shift {program, semesterId, reason}
        private static async Task<IResult> ShiftAsync(
            Guid id, ShiftProgramRequest request, ClaimsPrincipal principal,
            AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            if (RegistrarOnly(principal) is { } refused) return refused;
            var registration = await db.StudentRegistrations
                .Include(r => r.Documents)
                .FirstOrDefaultAsync(r => r.Id == id, ct);
            if (registration is null) return Results.NotFound(new { message = "Registration not found." });

            var errors = new Dictionary<string, string[]>();
            var target = ParseProgram(request.Program);
            if (target is null) errors["program"] = ["Choose the course the student is shifting to."];
            if (request.SemesterId is null) errors["semesterId"] = ["Choose the term the student starts the new course in."];
            var reason = request.Reason?.Trim() ?? string.Empty;
            if (reason.Length == 0) errors["reason"] = ["Give the reason, for example the approved shifting form."];
            else if (reason.Length > ReasonMax) errors["reason"] = [$"Keep the reason within {ReasonMax} characters."];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var plan = await PlanAsync(db, registration, target!.Value, request.SemesterId, ct, tracking: true);
            if (plan.Blockers.Count > 0)
            {
                return Results.Conflict(new { message = plan.Blockers[0], reasons = plan.Blockers });
            }

            var from = registration.Program;
            var to = target.Value;
            Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
            var actorId = userId == Guid.Empty ? (Guid?)null : userId;
            var now = DateTime.UtcNow;

            // The evaluation is re-pinned to the new curriculum. Its old rows were read against the old one, so
            // they are replaced; what they credited is kept as text on the shift, and carried over where the new
            // curriculum has the same subject.
            var evaluation = plan.Evaluation;
            string? previousCredits = null;
            if (evaluation is not null)
            {
                previousCredits = Shorten(string.Join("; ", evaluation.Items
                    .Where(i => i.Decision == SubjectCreditDecision.Credited)
                    .Select(i => $"{i.Subject?.Code} from {i.SourceSubject ?? "previous school"}"
                        + (string.IsNullOrWhiteSpace(i.SourceGrade) ? "" : $" ({i.SourceGrade})"))), 4000);
                db.TransfereeEvaluationItems.RemoveRange(evaluation.Items);
            }
            else
            {
                evaluation = new Domain.TransfereeEvaluation { StudentRegistrationId = registration.Id };
                db.TransfereeEvaluations.Add(evaluation);
            }
            evaluation.CurriculumId = plan.Curriculum!.Id;
            evaluation.Status = plan.CarryOver.Count > 0 ? TransfereeEvaluationStatus.InProgress : TransfereeEvaluationStatus.Pending;
            evaluation.EvaluatedAtUtc = null;
            evaluation.EvaluatedByUserId = null;
            evaluation.UpdatedAtUtc = now;
            foreach (var carried in plan.CarryOver)
            {
                db.TransfereeEvaluationItems.Add(new TransfereeEvaluationItem
                {
                    TransfereeEvaluationId = evaluation.Id,
                    SubjectId = carried.SubjectId,
                    Decision = SubjectCreditDecision.Credited,
                    SourceSubject = carried.Source
                });
            }

            registration.ShiftedFromProgram = from;
            registration.Program = to;
            registration.ProgramEntrySemesterId = plan.Semester!.Id;
            await AdmissionChange.AddMissingPapersAsync(db, registration, ct);

            db.ProgramShifts.Add(new ProgramShift
            {
                StudentRegistrationId = registration.Id,
                FromProgram = from,
                ToProgram = to,
                SemesterId = plan.Semester.Id,
                Reason = reason,
                CarriedOver = plan.CarryOver.Count,
                PreviousCredits = previousCredits,
                ShiftedByUserId = actorId,
                ShiftedAtUtc = now
            });

            audit.Record(AuditAction.ProgramShifted,
                Shorten($"Shifted {registration.FullName} ({registration.StudentNumber}) from {from} to {to}, starting " +
                    $"{plan.Semester.Name}. {plan.CarryOver.Count} subject(s) carried over; the credit evaluation decides the rest. " +
                    $"Reason: {reason}", 500),
                "StudentRegistration", registration.Id.ToString());

            if (registration.UserId is { } studentUserId)
            {
                notifier.Notify(studentUserId, NotificationKind.Registration,
                    $"You are now in {to}",
                    $"The Registrar moved you from {from} to {to}, starting {plan.Semester.Name}. " +
                    $"{plan.CarryOver.Count} subject(s) you passed carry over so far. The Registrar finishes your credit " +
                    "evaluation before you enlist; you will be told when it is done.",
                    "/my-subjects");
            }
            var staff = await NotificationRecipients.StaffUserIdsAsync(db, ct);
            notifier.NotifyMany(staff.Where(s => s != actorId), NotificationKind.Registration,
                "A student shifted course",
                $"{registration.FullName} ({registration.StudentNumber}) shifted from {from} to {to}, starting {plan.Semester.Name}. " +
                "Their credit evaluation is waiting.",
                $"/evaluate-transferee");

            await db.SaveChangesAsync(ct);

            var catalog = await DocumentChecklist.LoadCatalogAsync(db, ct);
            return Results.Ok(new
            {
                registration = StudentRegistrationDto.From(registration, catalog),
                carriedOver = plan.CarryOver.Count
            });
        }

        /// <summary>The terms a shift can start in: the active one and those still to come.</summary>
        private static async Task<List<Semester>> OpenTermsAsync(AppDbContext db, CancellationToken ct)
        {
            var today = InstitutionClock.Today;
            return await db.Semesters.AsNoTracking()
                .Where(s => !s.IsArchived && (s.IsActive || s.EndDate >= today))
                .OrderBy(s => s.StartDate)
                .ToListAsync(ct);
        }

        private static async Task<Plan> PlanAsync(
            AppDbContext db, StudentRegistration registration, ProgramTrack to, Guid? semesterId,
            CancellationToken ct, bool tracking = false)
        {
            var blockers = new List<string>();
            if (registration.Status != RegistrationStatus.Confirmed)
            {
                blockers.Add("Only a confirmed registration can shift. Correct the program under Edit details while the SIS is still being reviewed.");
            }
            if (to == registration.Program)
            {
                blockers.Add($"{registration.FullName} is already in {to}.");
            }

            var terms = await OpenTermsAsync(db, ct);
            var semester = terms.FirstOrDefault(t => t.Id == semesterId);
            if (semester is null)
            {
                blockers.Add("Choose the active term or one still to come for the shift to start in.");
            }

            if (await AdmissionChange.LiveSeatsAsync(db, registration.Id, ct) is var seats and > 0)
            {
                blockers.Add($"{registration.FullName} has {seats} class{(seats == 1 ? "" : "es")} requested or enlisted in {registration.Program} blocks this term. " +
                    "Cancel or drop them first; the new course has its own classes.");
            }

            var curriculum = await StudentCurriculum.ResolveForAsync(db, to.ToString(), semester?.Id, ct);
            if (curriculum is null)
            {
                blockers.Add($"There is no curriculum for {to} yet. Add it under Subjects & curriculum first.");
            }
            var subjects = await TransfereeEvaluationEndpoints.CurriculumSubjectsAsync(db, curriculum, ct);

            var evaluation = await TransfereeEvaluationEndpoints.LoadEvaluationAsync(db, registration.Id, tracking, ct);

            // What the student already has: subjects passed here (any course), and credits from a previous school.
            var passed = await db.StudentSubjectRecords.AsNoTracking()
                .Where(r => r.StudentRegistrationId == registration.Id && r.Verdict == SubjectVerdict.Passed)
                .OrderBy(r => r.Semester!.StartDate)
                .Select(r => new { r.SubjectId, r.Subject!.Code, r.Subject.Title, r.Subject.ProgramCode, Term = r.Semester!.Name })
                .ToListAsync(ct);
            var credited = evaluation?.Items.Where(i => i.Decision == SubjectCreditDecision.Credited && i.Subject is not null).ToList() ?? [];

            static string Key(string code) => code.Trim().ToUpperInvariant();
            var carryOver = new List<ShiftCarryOverDto>();
            foreach (var subject in subjects)
            {
                var took = passed.FirstOrDefault(p => p.SubjectId == subject.Id) ?? passed.FirstOrDefault(p => Key(p.Code) == Key(subject.Code));
                if (took is not null)
                {
                    carryOver.Add(new(subject.Id, subject.Code, subject.Title, subject.Units,
                        Shorten($"{took.Code} {took.Title} · {took.ProgramCode} · passed {took.Term}", SourceMax)));
                    continue;
                }
                var credit = credited.FirstOrDefault(i => i.SubjectId == subject.Id) ?? credited.FirstOrDefault(i => Key(i.Subject!.Code) == Key(subject.Code));
                if (credit is not null)
                {
                    carryOver.Add(new(subject.Id, subject.Code, subject.Title, subject.Units,
                        Shorten($"{credit.SourceSubject ?? "previous school"}" +
                            (string.IsNullOrWhiteSpace(credit.SourceGrade) ? "" : $" ({credit.SourceGrade})") + " · credited before", SourceMax)));
                }
            }

            return new Plan(blockers, semester, curriculum, subjects, carryOver, evaluation);
        }

        private static ProgramTrack? ParseProgram(string? value) =>
            !string.IsNullOrWhiteSpace(value) && !int.TryParse(value, out _)
            && Enum.TryParse<ProgramTrack>(value.Trim(), ignoreCase: true, out var p) && Enum.IsDefined(p) ? p : null;

        private static string Shorten(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";
    }
}
