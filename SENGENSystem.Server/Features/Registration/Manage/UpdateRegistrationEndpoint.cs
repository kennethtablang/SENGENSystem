using System.Net.Mail;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Common.Validation;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.PreEnrollment.PreAuthorize;
using SENGENSystem.Server.Features.Documents;

namespace SENGENSystem.Server.Features.Registration.Manage
{
    // Vertical slice: the Registrar or Admission Officer corrects a student's SIS details and
    // updates the admission-requirements checklist; the Registrar also confirms or rejects the SIS
    // (FR-SIS-04, FR-SIS-17, FR-DOC-02). Only supplied fields change.
    public record DocumentUpdate(string RequirementCode, string Status);

    // The SIS details (SisDetailsInput), plus what only staff may change: the email on the record,
    // the program and student type (REG-01, the Registrar's), the registration status, and the
    // document checklist.
    public record UpdateRegistrationRequest : SisDetailsInput
    {
        public string? Email { get; init; }
        public string? Program { get; init; }
        public string? StudentType { get; init; }
        public string? Status { get; init; }
        public IReadOnlyList<DocumentUpdate>? Documents { get; init; }
    }

    public static class UpdateRegistrationEndpoint
    {
        public static IEndpointRouteBuilder MapUpdateRegistration(this IEndpointRouteBuilder app)
        {
            // Both offices that keep the student record may correct it (FR-SIS-17). Admins reach it
            // through SchoolAdminClaimsTransformation.
            app.MapPut("/api/registration/{id:guid}", HandleAsync)
                .RequireAuthorization(policy => policy.RequireRole(
                    nameof(UserRole.Registrar), nameof(UserRole.AdmissionOfficer)));
            return app;
        }

        /// <summary>
        /// Confirms one SIS and tells the student, on the bell and by email (REG-01 step 5, FR-SIS-05).
        /// Shared with the bulk confirmation, so a student confirmed either way gets the same record.
        /// The caller announces it to the staff and saves.
        /// </summary>
        internal static void Confirm(StudentRegistration registration, AuditLog audit, Notifier notifier, EmailOutbox outbox)
        {
            var (subject, body) = RegistrationEmails.RegistrationConfirmed(registration);
            outbox.Queue(registration.Email, registration.FullName, subject, body,
                kind: "RegistrationConfirmed", dedupeKey: $"sis-confirmed:{registration.Id}");
            registration.Status = RegistrationStatus.Confirmed;
            audit.Record(AuditAction.RegistrationConfirmed,
                $"Confirmed the SIS registration of {registration.FullName} ({registration.StudentNumber}).",
                "StudentRegistration", registration.Id.ToString());
            if (registration.UserId is { } studentUserId)
            {
                notifier.Notify(studentUserId, NotificationKind.Registration,
                    "Your registration is confirmed",
                    "The Registrar confirmed your SIS registration. You can proceed with the remaining enrollment steps.",
                    "/documents");
            }
        }

        private static async Task<IResult> HandleAsync(
            Guid id,
            UpdateRegistrationRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            AuditLog audit,
            Notifier notifier,
            EmailOutbox outbox,
            CancellationToken cancellationToken)
        {
            var registration = await db.StudentRegistrations
                .Include(r => r.Semester)
                .Include(r => r.Documents)
                .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

            if (registration is null)
            {
                return Results.NotFound(new { message = "Registration not found." });
            }

            // Confirming or rejecting a SIS is the Registrar's decision. The Admission Officer can
            // correct the details and the checklist, but not decide the registration.
            if (request.Status is not null && !principal.IsInRole(nameof(UserRole.Registrar)))
            {
                return Results.Json(new
                {
                    message = "Only the Registrar can confirm or reject a registration."
                }, statusCode: StatusCodes.Status403Forbidden);
            }

            // The SIS email, with the date of birth and the student number, is what lets an account
            // claim an unlinked record (LinkAccount). Changing it stays with the Registrar, as it
            // was before the Admission Officer could edit records, so one office cannot both point
            // a record at a new mailbox and be the only one who knows.
            if (request.Email is not null && !principal.IsInRole(nameof(UserRole.Registrar)))
            {
                return Results.Json(new
                {
                    message = "Only the Registrar can change the email on a registration."
                }, statusCode: StatusCodes.Status403Forbidden);
            }

            // REG-01: the Registrar corrects the program and the student type, which decide the
            // checklist, the curriculum and whether a credit evaluation is needed.
            if ((request.Program is not null || request.StudentType is not null) && !principal.IsInRole(nameof(UserRole.Registrar)))
            {
                return Results.Json(new
                {
                    message = "Only the Registrar can change the program or the student type."
                }, statusCode: StatusCodes.Status403Forbidden);
            }

            var errors = new Dictionary<string, string[]>();
            SisDetails.Validate(db, request, errors);

            ProgramTrack? newProgram = null;
            if (request.Program is not null)
            {
                if (Enum.TryParse<ProgramTrack>(request.Program, ignoreCase: true, out var program) && Enum.IsDefined(program)
                    && !int.TryParse(request.Program, out _))
                {
                    newProgram = program == registration.Program ? null : program;
                }
                else
                {
                    errors["program"] = ["Please choose a program."];
                }
            }

            StudentType? newType = null;
            if (request.StudentType is not null)
            {
                if (Enum.TryParse<StudentType>(request.StudentType, ignoreCase: true, out var type) && Enum.IsDefined(type)
                    && !int.TryParse(request.StudentType, out _))
                {
                    newType = type == registration.StudentType ? null : type;
                }
                else
                {
                    errors["studentType"] = ["Please choose a student type."];
                }
            }

            if (request.Email is not null && (string.IsNullOrWhiteSpace(request.Email) || !MailAddress.TryCreate(request.Email.Trim(), out _)))
            {
                errors["email"] = ["A valid email address is required."];
            }

            FieldLength.Check<StudentRegistration>(db, errors,
                ("email", nameof(StudentRegistration.Email), request.Email));

            // One SIS per email address — the rule the public form enforces. A correction could
            // otherwise move a record onto an address another student's registration already uses,
            // and account linking, which goes by email, could then reach the wrong record.
            if (!string.IsNullOrWhiteSpace(request.Email) && !errors.ContainsKey("email"))
            {
                var normalizedEmail = request.Email.Trim().ToUpperInvariant();
                if (await db.StudentRegistrations.AnyAsync(r => r.Email == normalizedEmail && r.Id != id, cancellationToken))
                {
                    errors["email"] = ["Another student's registration already uses this email address."];
                }
            }

            RegistrationStatus? newStatus = null;
            if (request.Status is not null)
            {
                if (Enum.TryParse<RegistrationStatus>(request.Status, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
                {
                    newStatus = parsed;
                }
                else
                {
                    errors["status"] = ["Please choose a valid status."];
                }
            }

            var catalog = await DocumentChecklist.LoadCatalogAsync(db, cancellationToken);

            var docChanges = new List<(string Code, DocumentStatus Status)>();
            if (request.Documents is not null)
            {
                foreach (var d in request.Documents)
                {
                    // The catalog decides which statuses a paper offers — a photocopy, or a
                    // certificate of grades standing in for it, never both.
                    if (!string.IsNullOrWhiteSpace(d.RequirementCode)
                        && Enum.TryParse<DocumentStatus>(d.Status, ignoreCase: true, out var ds) && Enum.IsDefined(ds)
                        && catalog.StatusesFor(d.RequirementCode).Contains(ds))
                    {
                        docChanges.Add((d.RequirementCode, ds));
                    }
                    else
                    {
                        errors["documents"] = ["One or more document entries are invalid."];
                        break;
                    }
                }
            }

            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            // A program or type change is refused, with the reason, where it would leave the record
            // pointing two ways; an unfinished credit evaluation against the old curriculum is cleared.
            var admission = await AdmissionChange.CheckAsync(db, registration, newProgram, newType, cancellationToken);
            if (admission.Refusal is { } refusal)
            {
                return Results.Conflict(new { message = refusal });
            }

            // ---- Apply corrections ----
            // The SIS is stored ALL-CAPS (see RegisterStudent). A correction used to write names in
            // Proper Case and the email in lower case, so a corrected record silently fell out of
            // the "one SIS per email" check (which compares capitals) and out of the likely-duplicate
            // match. Corrections now keep the convention the record was created under.
            var changes = SisDetails.Apply(registration, request);
            changes.AddRange(await AdmissionChange.ApplyAsync(db, registration, newProgram, newType, admission, cancellationToken));
            if (!string.IsNullOrWhiteSpace(request.Email))
            {
                var nextEmail = request.Email.Trim().ToUpperInvariant();
                if (nextEmail != registration.Email)
                {
                    changes.Add(new SisChange("email", registration.Email, nextEmail));
                    registration.Email = nextEmail;
                }
            }

            if (changes.Count > 0)
            {
                await SisDetails.SyncAccountNameAsync(db, registration, changes, cancellationToken);

                var office = principal.IsInRole(nameof(UserRole.Registrar)) ? "Registrar's office" : "Admission Office";
                foreach (var summary in SisDetails.AuditSummaries(
                             $"Updated the SIS of {registration.FullName} ({registration.StudentNumber})", changes))
                {
                    audit.Record(AuditAction.RegistrationUpdatedByStaff, summary,
                        "StudentRegistration", registration.Id.ToString());
                }

                // An email change is also shown to the offices that keep the record and the system
                // owner (the same watchers a student's own edit reaches): it decides who can claim
                // an unlinked record, so it should never be seen only by the person who made it.
                if (changes.Any(c => c.Label == "email"))
                {
                    var watchers = await NotificationRecipients.SisWatcherUserIdsAsync(db, cancellationToken);
                    notifier.NotifyMany(watchers, NotificationKind.Registration,
                        "Email changed on a SIS",
                        $"The email on the SIS of {registration.FullName} ({registration.StudentNumber}) was changed by the {office}.",
                        $"/registrations?open={registration.Id}");
                }

                // The student is told their record was changed for them, and which fields: it is
                // their personal data, and a change they did not expect is one they should question.
                if (registration.UserId is { } owner)
                {
                    notifier.Notify(owner, NotificationKind.Registration,
                        "Your SIS was updated",
                        $"The {office} updated your Student Information Sheet: {SisDetails.FieldList(changes)}. " +
                        "If something looks wrong, please contact them.",
                        "/my-registration");
                }
            }

            // Through the shared helper, so a correction made here carries who made it, when, and
            // the date the paper was received — the same as a change on the Document Requirements
            // board (this path used to change the status and leave all three unset).
            var documentsChanged = false;
            var officerId = Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedOfficer)
                && parsedOfficer != Guid.Empty ? parsedOfficer : (Guid?)null;
            var now = DateTime.UtcNow;
            foreach (var (code, status) in docChanges)
            {
                var doc = registration.Documents.FirstOrDefault(d =>
                    string.Equals(d.RequirementCode, code, StringComparison.OrdinalIgnoreCase));
                if (doc is not null && doc.Status != status
                    && DocumentChecklist.Record(doc, status, null, officerId, now))
                {
                    documentsChanged = true;
                }
            }

            if (documentsChanged)
            {
                var submitted = registration.Documents.Count(d => d.Status != DocumentStatus.NotSubmitted);
                audit.Record(AuditAction.DocumentChecklistUpdated,
                    $"Updated the admission-requirements checklist for {registration.StudentNumber} " +
                    $"({submitted}/{registration.Documents.Count} on file).",
                    "StudentRegistration", registration.Id.ToString());
            }

            if (newStatus is { } status2 && status2 != registration.Status)
            {
                var previousStatus = registration.Status;
                registration.Status = status2;
                if (status2 == RegistrationStatus.Rejected)
                {
                    audit.Record(AuditAction.RegistrationRejected,
                        $"Rejected the SIS registration of {registration.FullName} ({registration.StudentNumber}).",
                        "StudentRegistration", registration.Id.ToString());
                }

                // FR-SIS-18: a rejected registration is hidden from the queue, so restoring it is how
                // a mistaken rejection is undone. It goes back to Submitted, to be reviewed again,
                // and the student can edit their SIS again.
                if (previousStatus == RegistrationStatus.Rejected && status2 == RegistrationStatus.Submitted)
                {
                    audit.Record(AuditAction.RegistrationRestored,
                        $"Restored the rejected SIS registration of {registration.FullName} ({registration.StudentNumber}) to the queue.",
                        "StudentRegistration", registration.Id.ToString());
                    var staffIds = await NotificationRecipients.StaffUserIdsAsync(db, cancellationToken);
                    notifier.NotifyMany(staffIds, NotificationKind.Registration,
                        "Registration restored",
                        $"{registration.FullName} ({registration.StudentNumber})'s SIS registration was restored to the queue for review.",
                        $"/registrations?open={registration.Id}");
                    if (registration.UserId is { } restoredUserId)
                    {
                        notifier.Notify(restoredUserId, NotificationKind.Registration,
                            "Your registration is under review again",
                            "The Registrar reopened your SIS registration. You can update your details again while it is reviewed.",
                            "/my-registration");
                    }
                }

                if (status2 == RegistrationStatus.Confirmed)
                {
                    Confirm(registration, audit, notifier, outbox);
                }

                // Announce the decision on the back-office bells, and a rejection to the student's own
                // account (Confirm already told them). Staged in this transaction.
                if (status2 is RegistrationStatus.Confirmed or RegistrationStatus.Rejected)
                {
                    var verb = status2 == RegistrationStatus.Confirmed ? "confirmed" : "rejected";
                    var staffIds = await NotificationRecipients.StaffUserIdsAsync(db, cancellationToken);
                    notifier.NotifyMany(staffIds, NotificationKind.Registration,
                        $"Registration {verb}",
                        $"{registration.FullName} ({registration.StudentNumber})'s SIS registration was {verb}.",
                        "/registrations");

                    if (status2 == RegistrationStatus.Rejected && registration.UserId is { } studentUserId)
                    {
                        notifier.Notify(studentUserId, NotificationKind.Registration,
                            "Your registration was not approved",
                            "The Registrar could not approve your SIS registration. Please contact the Registrar's office.",
                            "/documents");
                    }
                }
            }

            await PreAuthorizeEndpoints.GrantReadyAsync(db, audit, [registration], cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(StudentRegistrationDto.From(registration, catalog));
        }
    }
}
