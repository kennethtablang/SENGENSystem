using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Files;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Ojt
{
    /// <summary>
    /// Vertical slice: an agency that uses its own terms and MOA instead of the school's template.
    /// First the school reads and accepts the agency's terms, then both partners sign the agency's MOA
    /// on paper, then the signed copy is uploaded and checked. Either the student or the Academic Head
    /// uploads; only the Academic Head accepts. It also works after the school's MOA was generated,
    /// because that is when an agency usually says it has its own.
    /// </summary>
    public static class OjtAgencyMoa
    {
        public record AcceptRequest(string? SignedOn);

        public record ReturnRequest(string? Remarks);

        public static IEndpointRouteBuilder MapOjtAgencyMoa(this IEndpointRouteBuilder app)
        {
            app.MapPost("/api/ojt/me/moa/terms", StudentTermsAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student))).DisableAntiforgery();
            app.MapPost("/api/ojt/me/moa", StudentUploadAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student))).DisableAntiforgery();

            var head = app.MapGroup("/api/ojt/admin/placements/{id:guid}/moa/agency")
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.AcademicHead)));
            head.MapPost("terms", HeadTermsAsync).DisableAntiforgery();
            head.MapPost("terms/accept", AcceptTermsAsync);
            head.MapPost("", HeadUploadAsync).DisableAntiforgery();
            head.MapPost("accept", AcceptAsync);
            head.MapPost("return", ReturnAsync);
            return app;
        }

        private static IResult Bad(string message) => Results.BadRequest(new { message });

        private static IResult Conflict(string message) => Results.Conflict(new { message });

        /// <summary>How an MOA is named in messages: the school's by its number, the agency's by what it is.</summary>
        public static string NameOf(OjtPlacement p) => p.MoaFromAgency ? "the agency's own MOA" : p.MoaNo ?? "the MOA";

        /// <summary>Why this placement cannot take the agency's MOA now, or null.</summary>
        private static string? Blocker(OjtPlacement p) =>
            !p.IsLive ? "This placement has ended."
            : p.Status != PlacementStatus.Preparing || p.MoaStatus == MoaStatus.Signed ? "A signed MOA is already on record for this agency."
            : p.EstablishmentStatus != EstablishmentReview.Confirmed ? "The Academic Head must confirm the agency's details first."
            : null;

        /// <summary>The date on the paper; not in the future.</summary>
        private static (DateOnly? Date, string? Error) ReadDate(string? text) =>
            !DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? (null, "Enter the date the MOA was signed.")
                : date > OjtCommon.Today ? (null, "The signing date cannot be in the future.") : (date, null);

        private static void Attach(AppDbContext db, OjtPlacement p, StoredFile file, DateOnly signedOn)
        {
            db.StoredFiles.Add(file);
            db.OjtDocuments.Add(new OjtDocument { PlacementId = p.Id, Type = OjtDocumentType.AgencyMoa, FileId = file.Id, UploadedByUserId = file.UploadedByUserId });
            p.MoaFromAgency = true;
            p.MoaSignedFileId = file.Id;
            p.MoaSignedOn = signedOn;
            p.MoaRemarks = null;
        }

        public static void ClearTerms(OjtPlacement p)
        {
            p.MoaTermsFileId = null; // the paper itself stays among the placement's documents
            p.MoaTermsAcceptedAtUtc = null;
            p.MoaTermsAcceptedByUserId = null;
            p.MoaTermsAcceptedByName = null;
        }

        private static void AttachTerms(AppDbContext db, OjtPlacement p, StoredFile file)
        {
            db.StoredFiles.Add(file);
            db.OjtDocuments.Add(new OjtDocument { PlacementId = p.Id, Type = OjtDocumentType.AgencyTerms, FileId = file.Id, UploadedByUserId = file.UploadedByUserId });
            ClearTerms(p);
            p.MoaTermsFileId = file.Id;
            p.MoaFromAgency = true;
            p.MoaStatus = MoaStatus.AgencyTermsSubmitted;
            p.MoaRemarks = null;
        }

        private static async Task RecordTermsAsync(AppDbContext db, OjtPlacement p, ClaimsPrincipal principal, CancellationToken ct)
        {
            var actor = OjtCommon.UserId(principal)!.Value;
            p.MoaTermsAcceptedAtUtc = DateTime.UtcNow;
            p.MoaTermsAcceptedByUserId = actor;
            p.MoaTermsAcceptedByName = await db.Users.AsNoTracking().Where(u => u.Id == actor).Select(u => u.FirstName + " " + u.LastName).FirstOrDefaultAsync(ct);
        }

        /// <summary>The agency's MOA is now the one in force. A school MOA made earlier is dropped with its number.</summary>
        private static string Sign(OjtPlacement p)
        {
            var replaced = p.MoaNo is null ? string.Empty : $" It replaces {p.MoaNo}, which was not used.";
            p.MoaStatus = MoaStatus.Signed;
            p.MoaNo = null;
            return replaced;
        }

        // POST /api/ojt/me/moa/terms — multipart: files. The agency's terms or MOA, for the school to accept.
        private static async Task<IResult> StudentTermsAsync(
            IFormFileCollection files, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var (mine, error) = await OjtStudentEndpoints.ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var p = OjtCommon.Live(mine!.Ojt);
            if (p is null) return Conflict("Enter your establishment details first.");
            if (Blocker(p) is { } blocker) return Conflict(blocker);
            if (p.MoaStatus is MoaStatus.AgencyTermsAccepted or MoaStatus.AgencySubmitted)
            {
                return Conflict("The school already accepted your agency's terms. Upload the MOA signed by both sides.");
            }
            var (file, refusal) = await PagedUpload.ReadAsync(files, OjtCommon.UserId(principal)!.Value, "agency-terms", ct);
            if (refusal is not null) return Bad(refusal);

            AttachTerms(db, p, file!);
            var name = mine.Registration.FullName;
            var agency = p.HostEstablishment?.Name;
            audit.Record(AuditAction.OjtMoaStatusChanged, $"{name} sent the terms of {agency} for the school to accept.", nameof(OjtPlacement), p.Id.ToString());
            var heads = await db.Users.AsNoTracking().Where(u => u.IsActive && u.Role == UserRole.AcademicHead).Select(u => u.Id).ToListAsync(ct);
            notifier.NotifyMany(heads, NotificationKind.Ojt, "Agency terms to accept", $"{agency} uses its own MOA. {name} sent its terms for the school to read.", "/ojt/monitoring");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Sent. The school reads the terms before anyone signs." });
        }

        // POST /api/ojt/me/moa — multipart: signedOn, files (a PDF, or a photo of each page).
        private static async Task<IResult> StudentUploadAsync(
            [FromForm] string? signedOn, IFormFileCollection files, ClaimsPrincipal principal, AppDbContext db, AuditLog audit,
            Notifier notifier, CancellationToken ct)
        {
            var (mine, error) = await OjtStudentEndpoints.ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var p = OjtCommon.Live(mine!.Ojt);
            if (p is null) return Conflict("Enter your establishment details first.");
            if (Blocker(p) is { } blocker) return Conflict(blocker);
            if (p.MoaStatus is not (MoaStatus.AgencyTermsAccepted or MoaStatus.AgencySubmitted))
            {
                return Conflict("The school must accept the agency's terms before its MOA is signed. Upload the terms first.");
            }
            var (date, dateError) = ReadDate(signedOn);
            if (dateError is not null) return Bad(dateError);
            var (file, refusal) = await PagedUpload.ReadAsync(files, OjtCommon.UserId(principal)!.Value, "agency-moa", ct);
            if (refusal is not null) return Bad(refusal);

            Attach(db, p, file!, date!.Value);
            p.MoaStatus = MoaStatus.AgencySubmitted;
            var name = mine.Registration.FullName;
            var agency = p.HostEstablishment?.Name;
            audit.Record(AuditAction.OjtMoaStatusChanged, $"{name} uploaded the MOA of {agency}, signed on {date:yyyy-MM-dd}, for the Academic Head to check.",
                nameof(OjtPlacement), p.Id.ToString());
            var heads = await db.Users.AsNoTracking().Where(u => u.IsActive && u.Role == UserRole.AcademicHead).Select(u => u.Id).ToListAsync(ct);
            notifier.NotifyMany(heads, NotificationKind.Ojt, "Agency MOA to check", $"{name} uploaded the signed MOA of {agency}.", "/ojt/monitoring");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Agency MOA sent. The Academic Head will check it." });
        }

        private static Task<OjtPlacement?> PlacementAsync(AppDbContext db, Guid id, CancellationToken ct) =>
            db.OjtPlacements.Include(p => p.HostEstablishment).Include(p => p.StudentOjt).ThenInclude(o => o!.StudentRegistration)
                .FirstOrDefaultAsync(p => p.Id == id, ct);

        private static void Tell(Notifier notifier, OjtPlacement p, string title, string body)
        {
            if (p.StudentOjt!.StudentRegistration!.UserId is { } user) notifier.Notify(user, NotificationKind.Ojt, title, body, "/ojt");
        }

        // POST .../moa/agency/terms — multipart: files. The agency gave its terms to the school directly.
        private static async Task<IResult> HeadTermsAsync(Guid id, IFormFileCollection files, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (Blocker(p) is { } blocker) return Conflict(blocker);
            if (p.MoaStatus == MoaStatus.AgencySubmitted) return Conflict("The signed MOA is already waiting for you. Accept or return it first.");
            var (file, refusal) = await PagedUpload.ReadAsync(files, OjtCommon.UserId(principal)!.Value, "agency-terms", ct);
            if (refusal is not null) return Bad(refusal);
            AttachTerms(db, p, file!);
            audit.Record(AuditAction.OjtMoaStatusChanged,
                $"Uploaded the terms of {p.HostEstablishment?.Name} for {p.StudentOjt!.StudentRegistration!.FullName}.", nameof(OjtPlacement), p.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Terms uploaded. Accept them when the school agrees." });
        }

        // POST .../moa/agency/terms/accept — the school agrees; both partners may now sign.
        private static async Task<IResult> AcceptTermsAsync(Guid id, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (!p.IsLive || p.MoaStatus != MoaStatus.AgencyTermsSubmitted) return Conflict("There are no agency terms waiting to be accepted.");
            p.MoaStatus = MoaStatus.AgencyTermsAccepted;
            p.MoaRemarks = null;
            await RecordTermsAsync(db, p, principal, ct);
            audit.Record(AuditAction.OjtMoaStatusChanged,
                $"Accepted the terms of {p.HostEstablishment?.Name} for {p.StudentOjt!.StudentRegistration!.FullName}. The MOA may now be signed by both partners.",
                nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, "The school accepted your agency's terms",
                $"Have the MOA of {p.HostEstablishment?.Name} signed by both the agency and the school, then upload the signed copy under My OJT.");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Terms accepted. The agency and the school can now sign the MOA." });
        }

        // POST /api/ojt/admin/placements/{id}/moa/agency — multipart: signedOn, termsAccepted, files. Recorded as
        // signed at once; when the terms were not accepted here before, the Academic Head confirms it with the upload.
        private static async Task<IResult> HeadUploadAsync(
            Guid id, [FromForm] string? signedOn, [FromForm] bool? termsAccepted, IFormFileCollection files, ClaimsPrincipal principal, AppDbContext db, AuditLog audit,
            Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (Blocker(p) is { } blocker) return Conflict(blocker);
            var (date, dateError) = ReadDate(signedOn);
            if (dateError is not null) return Bad(dateError);
            if (p.MoaTermsAcceptedAtUtc is null && termsAccepted != true) return Bad("Confirm that the school accepts the agency's terms.");
            var (file, refusal) = await PagedUpload.ReadAsync(files, OjtCommon.UserId(principal)!.Value, "agency-moa", ct);
            if (refusal is not null) return Bad(refusal);

            if (p.MoaTermsAcceptedAtUtc is null) await RecordTermsAsync(db, p, principal, ct);
            Attach(db, p, file!, date!.Value);
            var replaced = Sign(p);
            audit.Record(AuditAction.OjtMoaStatusChanged,
                $"Recorded the MOA of {p.HostEstablishment?.Name} for {p.StudentOjt!.StudentRegistration!.FullName}, signed on {date:yyyy-MM-dd}.{replaced}",
                nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, "MOA signed", "Your agency's own MOA is recorded as signed. The Academic Head will mark you ready for OJT.");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "The agency's MOA is recorded as signed." + replaced });
        }

        // POST .../moa/agency/accept {signedOn?} — the student's scan is complete and signed by both sides.
        private static async Task<IResult> AcceptAsync(Guid id, AcceptRequest request, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (!p.IsLive || p.MoaStatus != MoaStatus.AgencySubmitted) return Conflict("There is no agency MOA waiting to be checked.");
            if (!string.IsNullOrWhiteSpace(request.SignedOn))
            {
                var (date, dateError) = ReadDate(request.SignedOn);
                if (dateError is not null) return Bad(dateError);
                p.MoaSignedOn = date;
            }
            var replaced = Sign(p);
            audit.Record(AuditAction.OjtMoaStatusChanged,
                $"Accepted the MOA of {p.HostEstablishment?.Name} for {p.StudentOjt!.StudentRegistration!.FullName}, signed on {p.MoaSignedOn:yyyy-MM-dd}.{replaced}",
                nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, "Agency MOA accepted", "The Academic Head accepted your agency's MOA and will mark you ready for OJT.");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "The agency's MOA is recorded as signed." + replaced });
        }

        // POST .../moa/agency/return {remarks} — the terms are not acceptable, or a page is missing, unreadable
        // or unsigned. On accepted terms it withdraws the school's acceptance.
        private static async Task<IResult> ReturnAsync(Guid id, ReturnRequest request, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (!p.IsLive || p.MoaStatus is not (MoaStatus.AgencySubmitted or MoaStatus.AgencyTermsSubmitted or MoaStatus.AgencyTermsAccepted))
            {
                return Conflict("There is no agency MOA waiting to be checked.");
            }
            var remarks = (request.Remarks ?? string.Empty).Trim();
            if (remarks.Length < 3) return Bad("Say what must be corrected.");
            if (remarks.Length > 500) remarks = remarks[..500];

            var onlyTheScan = p.MoaStatus == MoaStatus.AgencySubmitted && p.MoaTermsAcceptedAtUtc is not null;
            var what = p.MoaStatus == MoaStatus.AgencySubmitted ? "MOA" : "terms";
            if (onlyTheScan)
            {
                p.MoaStatus = MoaStatus.AgencyTermsAccepted; // the terms stand; only the signed copy is sent again
            }
            else
            {
                // Back to where it was: a school MOA made earlier can still be signed instead.
                p.MoaStatus = p.MoaNo is null ? MoaStatus.None : p.MoaReleasedAtUtc is null ? MoaStatus.Generated : MoaStatus.ReleasedAtAdminOffice;
                p.MoaFromAgency = false;
                ClearTerms(p);
            }
            p.MoaSignedFileId = null;
            p.MoaSignedOn = null;
            p.MoaRemarks = remarks;
            audit.Record(AuditAction.OjtMoaStatusChanged,
                $"Returned the {what} of {p.HostEstablishment?.Name} to {p.StudentOjt!.StudentRegistration!.FullName}: {remarks}", nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, $"Agency {what} returned", onlyTheScan ? $"Upload the signed MOA again: {remarks}" : $"The school did not accept them yet: {remarks}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Returned to the student." });
        }
    }
}
