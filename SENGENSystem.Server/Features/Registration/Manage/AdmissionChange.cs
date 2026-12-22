using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Documents;

namespace SENGENSystem.Server.Features.Registration.Manage
{
    /// <summary>
    /// REG-01: the Registrar corrects a student's program or student type. Both are read everywhere
    /// else from the record (the checklist through <see cref="DocumentChecklist.Applicable"/>, the
    /// curriculum through <c>StudentCurriculum</c>, the evaluation gate from the type), so most of what
    /// follows a change follows on its own. What does not is handled here:
    /// <list type="bullet">
    /// <item>Papers the new program or type asks for get a checklist row. Rows that no longer apply are
    /// kept, hidden, so a paper already received is not lost if the change is undone.</item>
    /// <item>Seats held in this term's classes belong to the old program's blocks: a program change is
    /// refused until they are cancelled or dropped.</item>
    /// <item>A credit evaluation is read against one curriculum. A completed one is refused until it is
    /// reopened (an audited step the student is told about); an unfinished one is cleared, so the
    /// evaluation starts again against the right curriculum, or is no longer asked of a new student.</item>
    /// </list>
    /// </summary>
    internal static class AdmissionChange
    {
        internal sealed record Check(string? Refusal, Domain.TransfereeEvaluation? EvaluationToClear);

        private static readonly Check Nothing = new(null, null);

        public static async Task<Check> CheckAsync(
            AppDbContext db, StudentRegistration registration, ProgramTrack? newProgram, StudentType? newType, CancellationToken ct)
        {
            if (newProgram is null && newType is null) return Nothing;

            if (newProgram is not null)
            {
                // A student with results on file has taken subjects in this course: moving them is a
                // shift (FR-SIS-22), which carries those subjects over, not a correction, which would
                // silently leave them behind.
                if (await db.StudentSubjectRecords.AnyAsync(r => r.StudentRegistrationId == registration.Id, ct))
                {
                    return new Check(
                        $"{registration.FullName} has results on file in {registration.Program}. Use Shift course instead: " +
                        "it carries the subjects they passed over to the new course.", null);
                }
                if (await LiveSeatsAsync(db, registration.Id, ct) is var seats and > 0)
                {
                    return new Check(
                        $"{registration.FullName} has {seats} class{(seats == 1 ? "" : "es")} requested or enlisted in {registration.Program} blocks. " +
                        "Cancel or drop them first, then change the program.", null);
                }
            }

            // Only a program change (another curriculum) or a transferee becoming a new student makes an
            // evaluation wrong; a new student becoming a transferee has none yet.
            var evaluationAffected = newProgram is not null
                || (newType == StudentType.NewStudent && registration.StudentType == StudentType.Transferee);
            if (!evaluationAffected) return Nothing;

            var evaluation = await db.TransfereeEvaluations
                .FirstOrDefaultAsync(e => e.StudentRegistrationId == registration.Id, ct);
            if (evaluation is null) return Nothing;

            if (evaluation.Status == TransfereeEvaluationStatus.Completed)
            {
                return new Check(
                    $"{registration.FullName}'s credit evaluation is completed. Reopen it first (Evaluate transferee); " +
                    "this change then clears it, so the credits are not read against the wrong curriculum.", null);
            }
            return new Check(null, evaluation);
        }

        /// <summary>Applies the change (already checked) and returns what changed, for the audit and the student's notice.</summary>
        public static async Task<List<SisChange>> ApplyAsync(
            AppDbContext db, StudentRegistration registration, ProgramTrack? newProgram, StudentType? newType, Check check, CancellationToken ct)
        {
            var changes = new List<SisChange>();
            if (newProgram is { } program)
            {
                changes.Add(new SisChange("program", registration.Program.ToString(), program.ToString()));
                registration.Program = program;
            }
            if (newType is { } type)
            {
                changes.Add(new SisChange("student type", TypeLabel(registration.StudentType), TypeLabel(type)));
                registration.StudentType = type;
            }
            if (changes.Count == 0) return changes;

            if (check.EvaluationToClear is { } evaluation)
            {
                db.TransfereeEvaluations.Remove(evaluation);
                changes.Add(new SisChange("unfinished credit evaluation", "kept", "cleared"));
            }

            await AddMissingPapersAsync(db, registration, ct);
            return changes;
        }

        /// <summary>
        /// Seats requested or held in this term or a coming one. A finished term's classes are history (the
        /// student took them), so they do not hold up a change of course.
        /// </summary>
        internal static Task<int> LiveSeatsAsync(AppDbContext db, Guid registrationId, CancellationToken ct)
        {
            var today = InstitutionClock.Today;
            return db.SlotRequests.AsNoTracking()
                .CountAsync(r => r.StudentRegistrationId == registrationId
                    && (r.Status == SlotRequestStatus.Requested || r.Status == SlotRequestStatus.Approved)
                    && !r.Section!.Semester!.IsArchived
                    && (r.Section.Semester.IsActive || r.Section.Semester.EndDate >= today), ct);
        }

        /// <summary>
        /// Gives the checklist a row for each paper the record's program and type now ask for (the rule that
        /// seeds a new SIS). Rows that no longer apply stay, hidden by <see cref="DocumentChecklist.Applicable"/>.
        /// </summary>
        internal static async Task AddMissingPapersAsync(AppDbContext db, StudentRegistration registration, CancellationToken ct)
        {
            // Added through the set, so EF inserts them: a row with its key already set, found only
            // through an existing record's collection, would be taken for an update.
            var have = registration.Documents.Select(d => d.RequirementCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var requirement in await DocumentChecklist.LoadActiveRequirementsAsync(db, ct))
            {
                if (have.Contains(requirement.Code)
                    || !requirement.Programs.Any(p => p.Program == registration.Program)
                    || !DocumentChecklist.AppliesTo(requirement, registration.StudentType)) continue;
                var row = new RegistrationDocument { StudentRegistrationId = registration.Id, RequirementCode = requirement.Code };
                db.RegistrationDocuments.Add(row);
                registration.Documents.Add(row);
            }
        }

        private static string TypeLabel(StudentType type) => type == StudentType.Transferee ? "TRANSFEREE" : "NEW STUDENT";
    }
}
