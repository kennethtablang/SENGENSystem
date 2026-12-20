using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Paging;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Documents;

namespace SENGENSystem.Server.Features.PreEnrollment.PreAuthorize
{
    // Vertical slice: the Admission Officer pre-authorizes incoming and returning students for
    // online subject slot selection (FR-PRE-02/04). The gate is a Registrar-confirmed SIS plus the
    // papers the catalog flags as required for authorization — for a new enrollee the report card
    // and good moral, for a transferee the transcript and honorable dismissal. The rest of the
    // checklist may still be arriving and is followed up on rather than blocked on.
    public record PreAuthorizationRowDto(
        Guid RegistrationId,
        string StudentNumber,
        string FullName,
        string Program,
        string StudentType,
        string RegistrationStatus,
        string? SemesterName,
        bool DocumentsComplete,
        int SubmittedCount,
        int TotalCount,
        IReadOnlyList<string> MissingAuthorizationRequirements,
        bool HasLinkedAccount,
        bool IsPreAuthorized,
        string? PreAuthorizedAtUtc,
        // Staff took the clearance back, so the system will not give it again by itself.
        bool WasRevoked)
    {
        public static PreAuthorizationRowDto From(StudentRegistration r, RequirementCatalog catalog)
        {
            var documents = DocumentChecklist.Applicable(r, catalog);
            return new(
                r.Id,
                r.StudentNumber,
                r.FullName,
                r.Program.ToString(),
                r.StudentType.ToString(),
                r.Status.ToString(),
                r.Semester?.Name,
                DocumentChecklist.IsComplete(documents),
                DocumentChecklist.SubmittedCount(documents),
                documents.Count,
                DocumentChecklist.MissingAuthorizationRequirements(documents, catalog),
                r.UserId is not null,
                r.IsPreAuthorized,
                r.PreAuthorizedAtUtc is { } at
                    ? DateTime.SpecifyKind(at, DateTimeKind.Utc).ToString("o")
                    : null,
                r.PreAuthorizationRevokedAtUtc is not null);
        }
    }

    public static class PreAuthorizeEndpoints
    {
        public static IEndpointRouteBuilder MapPreAuthorization(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/pre-authorization")
                .RequireAuthorization(policy => policy.RequireRole(
                    nameof(UserRole.AdmissionOfficer), nameof(UserRole.Registrar), nameof(UserRole.SchoolAdmin)));

            group.MapGet("", ListAsync);
            group.MapPost("bulk", BulkGrantAsync);
            group.MapPost("{registrationId:guid}", GrantAsync);
            group.MapDelete("{registrationId:guid}", RevokeAsync);
            return app;
        }

        private static async Task<IResult> ListAsync(
            string? search,
            string? filter,
            int? page,
            int? pageSize,
            string? sort,
            string? dir,
            AppDbContext db,
            CancellationToken cancellationToken)
        {
            var query = db.StudentRegistrations
                .AsNoTracking()
                .Include(r => r.Semester)
                .Include(r => r.Documents)
                .AsQueryable();

            // Clearance is granted for a term, so the queue follows the active one — otherwise every
            // past term's enrollees pile up here after a rollover. A search widens to every term.
            if (string.IsNullOrWhiteSpace(search)
                && await db.GetActiveSemesterIdAsync(cancellationToken) is { } activeSemesterId)
            {
                query = query.Where(r => r.SemesterId == activeSemesterId);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(r =>
                    r.StudentNumber.Contains(term)
                    || r.LastName.Contains(term)
                    || r.FirstName.Contains(term));
            }

            // Which papers gate clearance. Fetched once so both the filter and the count below can
            // be expressed in SQL rather than by loading the queue and testing it in memory.
            var gatingCodes = await GatingCodesAsync(db, cancellationToken);

            // The queue before the chip narrows it — the headline tallies are counted against this,
            // so switching the view cannot change what the term's outstanding work is reported as.
            var baseQuery = query;

            // Eligibility is derived from the checklist, so this used to be filtered in the browser
            // over the fetched rows. Paged, that would filter one page and page through a total
            // that counted the other two states as well.
            query = (filter?.ToLowerInvariant()) switch
            {
                "authorized" => query.Where(r => r.IsPreAuthorized),
                "eligible" => Eligible(query, gatingCodes),
                "blocked" => query.Where(r => !r.IsPreAuthorized
                    && (r.Status != Domain.RegistrationStatus.Confirmed
                        || r.Documents.Any(d =>
                            gatingCodes.Contains(d.RequirementCode) && d.Status == DocumentStatus.NotSubmitted))),
                _ => query
            };

            var desc = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase);
            var ordered = (sort?.ToLowerInvariant()) switch
            {
                "studentnumber" => desc
                    ? query.OrderByDescending(r => r.StudentNumber) : query.OrderBy(r => r.StudentNumber),
                "fullname" => desc
                    ? query.OrderByDescending(r => r.FirstName).ThenByDescending(r => r.LastName)
                    : query.OrderBy(r => r.FirstName).ThenBy(r => r.LastName),
                "program" => desc ? query.OrderByDescending(r => r.Program) : query.OrderBy(r => r.Program),
                "studenttype" => desc
                    ? query.OrderByDescending(r => r.StudentType) : query.OrderBy(r => r.StudentType),
                "registrationstatus" => desc
                    ? query.OrderByDescending(r => r.Status) : query.OrderBy(r => r.Status),
                "haslinkedaccount" => desc
                    ? query.OrderByDescending(r => r.UserId != null) : query.OrderBy(r => r.UserId != null),
                _ => query.OrderByDescending(r => r.CreatedAtUtc)
            };

            var catalog = await DocumentChecklist.LoadCatalogAsync(db, cancellationToken);
            // Columns worked out from only the papers that apply to each student are sorted in
            // memory by exactly what the row shows; everything else is sorted and paged in SQL.
            var sortKey = sort?.ToLowerInvariant();
            var paged = ChecklistOrdering.Handles(sortKey)
                ? ChecklistOrdering.Order(await query.ToListAsync(cancellationToken), sortKey!, desc, catalog)
                    .ToPaged(PageSpec.From(page, pageSize))
                : await ordered.ThenBy(r => r.Id).ToPagedAsync(PageSpec.From(page, pageSize), cancellationToken);
            var rows = paged.Items.Select(r => PreAuthorizationRowDto.From(r, catalog)).ToList();

            // Both tallies are counted in SQL over the whole queue — `baseQuery`, before the chip
            // narrows it — not over this page and not over the current view. Taken from the rows,
            // as they were before paging, "23 cleared" would have silently become "23 cleared on
            // this page", which is the number the Admission Officer works the queue by.
            //
            // Eligible = confirmed SIS, not yet cleared, and holding the papers that actually gate
            // authorization. The rest of the checklist is tracked for follow-up (SubmittedCount /
            // TotalCount) but does not gate clearance.
            var authorizedCount = await baseQuery.CountAsync(r => r.IsPreAuthorized, cancellationToken);

            var eligibleCount = await Eligible(baseQuery, gatingCodes).CountAsync(cancellationToken);

            var body = new Paged<PreAuthorizationRowDto>(rows, paged.Total, paged.Page, paged.PageSize)
                .ToResponse("students");
            body["authorizedCount"] = authorizedCount;
            body["eligibleCount"] = eligibleCount;
            body["automatic"] = (await db.GetSettingsAsync(cancellationToken)).AutoPreAuthorize;
            return Results.Ok(body);
        }

        private static Task<List<string>> GatingCodesAsync(AppDbContext db, CancellationToken ct) =>
            db.AdmissionRequirements.AsNoTracking().Where(a => a.IsActive && a.IsRequiredForAuthorization).Select(a => a.Code).ToListAsync(ct);

        /// <summary>Confirmed, not yet cleared, and holding the papers that gate authorization.</summary>
        private static IQueryable<StudentRegistration> Eligible(IQueryable<StudentRegistration> query, List<string> gatingCodes) =>
            query.Where(r => !r.IsPreAuthorized
                && r.Status == Domain.RegistrationStatus.Confirmed
                && !r.Documents.Any(d =>
                    gatingCodes.Contains(d.RequirementCode) && d.Status == DocumentStatus.NotSubmitted));

        /// <summary>How many students of the active term are ready to authorize, as the page itself counts them.</summary>
        internal static async Task<int> ReadyCountAsync(AppDbContext db, Guid? activeSemesterId, CancellationToken ct) =>
            await Eligible(db.StudentRegistrations.AsNoTracking()
                .Where(r => activeSemesterId == null || r.SemesterId == activeSemesterId), await GatingCodesAsync(db, ct)).CountAsync(ct);

        private static async Task<IResult> GrantAsync(
            Guid registrationId,
            AppDbContext db,
            AuditLog audit,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken)
        {
            var registration = await db.StudentRegistrations
                .Include(r => r.Semester)
                .Include(r => r.Documents)
                .FirstOrDefaultAsync(r => r.Id == registrationId, cancellationToken);

            if (registration is null)
            {
                return Results.NotFound(new { message = "Registration not found." });
            }

            var catalog = await DocumentChecklist.LoadCatalogAsync(db, cancellationToken);
            if (registration.IsPreAuthorized)
            {
                return Results.Ok(PreAuthorizationRowDto.From(registration, catalog));
            }

            var blockers = Blockers(registration, catalog, await ClearanceBlocksAsync(db, [registration.Id], cancellationToken));
            if (blockers.Count > 0)
            {
                return Results.BadRequest(new
                {
                    message = "This student cannot be pre-authorized yet.",
                    reasons = blockers
                });
            }

            Authorize(registration, CurrentUserId(principal), audit);
            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(PreAuthorizationRowDto.From(registration, catalog));
        }

        public record BulkPreAuthorizeRequest(Guid[]? RegistrationIds);

        /// <summary>One student's result in a bulk run: cleared, or skipped with the reasons why.</summary>
        public record BulkPreAuthorizeOutcome(
            Guid RegistrationId,
            string StudentNumber,
            string FullName,
            bool Authorized,
            IReadOnlyList<string> Reasons);

        /// <summary>Most students one bulk request may name — a term's intake, with headroom.</summary>
        public const int MaxBulkSize = 500;

        // Bulk clearance from the "Start selecting students" mode. Every student passes exactly the
        // same gate as a single Authorize click; a blocked one is skipped and reported with its
        // reasons instead of failing the whole run, and the cleared ones commit together.
        private static async Task<IResult> BulkGrantAsync(
            BulkPreAuthorizeRequest request,
            AppDbContext db,
            AuditLog audit,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken)
        {
            var ids = (request.RegistrationIds ?? []).Distinct().ToList();
            if (ids.Count == 0)
            {
                return Results.BadRequest(new { message = "Select at least one student to authorize." });
            }
            if (ids.Count > MaxBulkSize)
            {
                return Results.BadRequest(new
                {
                    message = $"A single run can authorize at most {MaxBulkSize} students — split the selection."
                });
            }

            var registrations = await db.StudentRegistrations
                .Include(r => r.Semester)
                .Include(r => r.Documents)
                .Where(r => ids.Contains(r.Id))
                .ToListAsync(cancellationToken);
            var byId = registrations.ToDictionary(r => r.Id);

            var catalog = await DocumentChecklist.LoadCatalogAsync(db, cancellationToken);
            var clearanceBlocks = await ClearanceBlocksAsync(db, ids, cancellationToken);
            var actorId = CurrentUserId(principal);
            var outcomes = new List<BulkPreAuthorizeOutcome>();
            var authorizedCount = 0;

            foreach (var id in ids)
            {
                if (!byId.TryGetValue(id, out var registration))
                {
                    outcomes.Add(new(id, string.Empty, "Unknown student", false, ["Registration not found."]));
                    continue;
                }
                if (registration.IsPreAuthorized)
                {
                    outcomes.Add(new(id, registration.StudentNumber, registration.FullName, false,
                        ["Already authorized."]));
                    continue;
                }

                var blockers = Blockers(registration, catalog, clearanceBlocks);
                if (blockers.Count > 0)
                {
                    outcomes.Add(new(id, registration.StudentNumber, registration.FullName, false, blockers));
                    continue;
                }

                Authorize(registration, actorId, audit);
                authorizedCount++;
                outcomes.Add(new(id, registration.StudentNumber, registration.FullName, true, []));
            }

            if (authorizedCount > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return Results.Ok(new { authorizedCount, outcomes });
        }

        /// <summary>
        /// Why this student cannot be cleared yet; empty means they can. Two preconditions: the SIS
        /// must be Registrar-confirmed, and the papers the catalog marks as required for
        /// authorization must be in hand — the report card and good moral for a new enrollee, the
        /// transcript and honorable dismissal for a transferee. The rest of the checklist may still
        /// be arriving (a student can submit those even after enlistment opens), so it is followed
        /// up on rather than blocked on.
        /// </summary>
        private static List<string> Blockers(StudentRegistration registration, RequirementCatalog catalog, Dictionary<Guid, string> clearanceBlocks)
        {
            var blockers = new List<string>();
            if (clearanceBlocks.TryGetValue(registration.Id, out var clearanceBlock)) blockers.Add(clearanceBlock);
            if (registration.Status != RegistrationStatus.Confirmed)
            {
                blockers.Add($"The SIS registration is {registration.Status} — the Registrar must confirm it first.");
            }

            var missing = DocumentChecklist.MissingAuthorizationRequirements(
                DocumentChecklist.Applicable(registration, catalog), catalog);
            blockers.AddRange(missing.Select(name =>
                $"{name} has not been submitted — it is required before this student can be authorized."));
            return blockers;
        }

        /// <summary>The students an unfinished clearance keeps out of the active term.</summary>
        private static async Task<Dictionary<Guid, string>> ClearanceBlocksAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct) is { } term
                ? await Clearance.ClearanceHolds.BlockedAsync(db, term, ids, ct) : [];

        /// <summary>
        /// Clears the given students who are ready, when the school lets the system do it
        /// (<see cref="SystemSettings.AutoPreAuthorize"/>). Called wherever one of the conditions can become
        /// true: the SIS is confirmed, or a paper is recorded. Opening the enlistment page also calls it, for
        /// what has no single moment, such as a clearance finishing or a requirement being relaxed.
        /// <para>
        /// The same gate as the Authorize button, plus two: a student whose clearance was revoked waits for a
        /// person, and a required paper with no row on the checklist counts as missing. The caller saves.
        /// Registrations must be tracked, with their documents.
        /// </para>
        /// </summary>
        internal static async Task<int> GrantReadyAsync(
            AppDbContext db, AuditLog audit, IEnumerable<StudentRegistration> registrations, CancellationToken ct)
        {
            var waiting = registrations.Where(r => !r.IsPreAuthorized && r.PreAuthorizationRevokedAtUtc is null
                && r.Status == RegistrationStatus.Confirmed).ToList();
            if (waiting.Count == 0 || !(await db.GetSettingsAsync(ct)).AutoPreAuthorize) return 0;

            var catalog = await DocumentChecklist.LoadCatalogAsync(db, ct);
            bool OnFile(StudentRegistration r, string code) => r.Documents.Any(d =>
                string.Equals(d.RequirementCode, code, StringComparison.OrdinalIgnoreCase) && d.Status != DocumentStatus.NotSubmitted);
            var ready = waiting.Where(r => catalog.GatingCodesFor(r.StudentType, r.Program).All(code => OnFile(r, code))).ToList();
            if (ready.Count == 0) return 0;

            var clearanceBlocks = await ClearanceBlocksAsync(db, ready.Select(r => r.Id).ToList(), ct);
            var granted = 0;
            foreach (var registration in ready.Where(r => Blockers(r, catalog, clearanceBlocks).Count == 0))
            {
                Authorize(registration, null, audit);
                granted++;
            }
            return granted;
        }

        /// <param name="actorId">Who cleared the student; null when the system did.</param>
        private static void Authorize(StudentRegistration registration, Guid? actorId, AuditLog audit)
        {
            registration.IsPreAuthorized = true;
            registration.PreAuthorizedAtUtc = DateTime.UtcNow;
            registration.PreAuthorizedByUserId = actorId;
            registration.PreAuthorizationRevokedAtUtc = null;

            audit.Record(AuditAction.StudentPreAuthorized,
                $"{(actorId is null ? "Automatically pre-authorized" : "Pre-authorized")} {registration.StudentNumber} ({registration.FullName}) for online subject enlistment.",
                "StudentRegistration", registration.Id.ToString());
        }

        private static async Task<IResult> RevokeAsync(
            Guid registrationId,
            AppDbContext db,
            AuditLog audit,
            CancellationToken cancellationToken)
        {
            var registration = await db.StudentRegistrations
                .Include(r => r.Semester)
                .Include(r => r.Documents)
                .FirstOrDefaultAsync(r => r.Id == registrationId, cancellationToken);

            if (registration is null)
            {
                return Results.NotFound(new { message = "Registration not found." });
            }

            if (registration.IsPreAuthorized)
            {
                registration.IsPreAuthorized = false;
                registration.PreAuthorizedAtUtc = null;
                registration.PreAuthorizedByUserId = null;
                registration.PreAuthorizationRevokedAtUtc = DateTime.UtcNow;

                audit.Record(AuditAction.StudentPreAuthorized,
                    $"Revoked the enlistment pre-authorization of {registration.StudentNumber} ({registration.FullName}).",
                    "StudentRegistration", registration.Id.ToString());
                await db.SaveChangesAsync(cancellationToken);
            }

            var catalog = await DocumentChecklist.LoadCatalogAsync(db, cancellationToken);
            return Results.Ok(PreAuthorizationRowDto.From(registration, catalog));
        }

        private static Guid? CurrentUserId(ClaimsPrincipal principal) =>
            Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    }
}
