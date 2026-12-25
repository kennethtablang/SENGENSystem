using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Clearance
{
    public record OfficeRequest(string? Name, string? Kind, int SignOrder, bool IsActive, string? Location = null, string? OfficeHours = null);

    public record SignatoryRequest(Guid OfficeId, Guid UserId, string? ValidFrom, string? ValidTo, bool IsSubstitute);

    public record PeriodRequest(Guid SemesterId, string? OpenDate, string? CloseDate, Guid? TypeId = null);

    public record ClearanceTypeRequest(string? Name, bool IsActive, List<Guid>? OfficeIds);

    /// <summary>
    /// Vertical slice: the administrator's clearance setup — the signatory offices and their order
    /// (CLR-02, NFR-12), who signs for each and substitutes for a date range (CLR-09), and the one
    /// clearance period per semester (CLR-01). Plus the certificate download (CLR-13) and the public
    /// check page behind its QR code (CLR-14).
    /// </summary>
    public static class ClearanceSetupEndpoints
    {
        public static IEndpointRouteBuilder MapClearanceSetup(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/clearance/setup")
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.SchoolAdmin)));
            group.MapGet("", GetAsync);
            group.MapPost("offices", CreateOfficeAsync);
            group.MapPut("offices/{id:guid}", UpdateOfficeAsync);
            group.MapPost("signatories", AddSignatoryAsync);
            group.MapDelete("signatories/{id:guid}", RemoveSignatoryAsync);
            group.MapPut("period", SavePeriodAsync);
            group.MapPost("types", CreateTypeAsync);
            group.MapPut("types/{id:guid}", UpdateTypeAsync);

            app.MapGet("/api/clearance/certificates/{id:guid}/pdf", CertificatePdfAsync).RequireAuthorization();
            app.MapGet("/api/clearance/verify/{referenceNo}", VerifyAsync).AllowAnonymous()
                .RequireRateLimiting(Program.ClearanceVerifyRateLimitPolicy);
            return app;
        }

        private static IResult Bad(string message) => Results.BadRequest(new { message });

        private static DateOnly? Date(string? value) =>
            DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

        // GET /api/clearance/setup
        private static async Task<IResult> GetAsync(AppDbContext db, CancellationToken ct)
        {
            var offices = await db.ClearanceOffices.AsNoTracking().OrderBy(o => o.SignOrder).ToListAsync(ct);
            var signatories = await db.ClearanceSignatories.AsNoTracking().Include(s => s.User).ToListAsync(ct);
            var semesters = await db.Semesters.AsNoTracking().Where(s => !s.IsArchived).OrderByDescending(s => s.StartDate).ToListAsync(ct);
            var periods = await db.ClearancePeriods.AsNoTracking().ToListAsync(ct);
            var staff = await db.Users.AsNoTracking()
                .Where(u => u.IsActive && u.Role != UserRole.Student && u.Role != UserRole.FacultyMember)
                .OrderBy(u => u.LastName)
                .Select(u => new { id = u.Id, name = u.FirstName + " " + u.LastName, role = u.Role.ToString(), email = u.Email })
                .ToListAsync(ct);
            var types = await db.ClearanceTypes.AsNoTracking().Include(t => t.Offices).ToListAsync(ct);
            var today = ClearanceCommon.Today;

            return Results.Ok(new
            {
                todo = await ToDoAsync(db, types, semesters.FirstOrDefault(s => s.IsActive), periods, offices, ct),
                types = types.OrderBy(t => t.Id == ClearanceType.DefaultId ? 0 : 1).ThenBy(t => t.Name).Select(t => new
                {
                    id = t.Id,
                    name = t.Name,
                    isActive = t.IsActive,
                    officeIds = t.Offices.Select(o => o.OfficeId).ToList()
                }).ToList(),
                kinds = Enum.GetNames<ClearanceOfficeKind>(),
                offices = offices.Select(o => new
                {
                    id = o.Id,
                    name = o.Name,
                    kind = o.Kind.ToString(),
                    signOrder = o.SignOrder,
                    isActive = o.IsActive,
                    location = o.Location,
                    officeHours = o.OfficeHours,
                    signatories = signatories.Where(s => s.OfficeId == o.Id).OrderBy(s => s.IsSubstitute).Select(s => new
                    {
                        id = s.Id,
                        userId = s.UserId,
                        name = s.User!.FullName,
                        role = s.User.Role.ToString(),
                        validFrom = s.ValidFrom?.ToString("yyyy-MM-dd"),
                        validTo = s.ValidTo?.ToString("yyyy-MM-dd"),
                        isSubstitute = s.IsSubstitute,
                        activeToday = s.IsValidOn(today) && s.User.IsActive
                    }).ToList()
                }).ToList(),
                semesters = semesters.Select(s =>
                {
                    var p = periods.FirstOrDefault(x => x.SemesterId == s.Id && x.ClearanceTypeId == ClearanceType.DefaultId);
                    return new
                    {
                        id = s.Id,
                        name = s.Name,
                        isActive = s.IsActive,
                        startDate = s.StartDate.ToString("yyyy-MM-dd"),
                        endDate = s.EndDate.ToString("yyyy-MM-dd"),
                        periods = periods.Where(x => x.SemesterId == s.Id).Select(x => new
                        {
                            typeId = x.ClearanceTypeId,
                            openDate = x.OpenDate.ToString("yyyy-MM-dd"),
                            closeDate = x.CloseDate.ToString("yyyy-MM-dd")
                        }).ToList(),
                        period = p is null ? null : new { openDate = p.OpenDate.ToString("yyyy-MM-dd"), closeDate = p.CloseDate.ToString("yyyy-MM-dd") }
                    };
                }).ToList(),
                staff
            });
        }

        /// <summary>What still stops students from finishing a clearance this term, in plain words.</summary>
        private static async Task<List<string>> ToDoAsync(AppDbContext db, List<ClearanceType> types, Semester? active,
            List<ClearancePeriod> periods, List<ClearanceOffice> offices, CancellationToken ct)
        {
            if (active is null) return ["No term is active, so students cannot request a clearance."];
            var list = new List<string>();
            foreach (var type in types.Where(t => t.IsActive).OrderBy(t => t.Name))
            {
                if (!periods.Any(p => p.SemesterId == active.Id && p.ClearanceTypeId == type.Id))
                {
                    list.Add($"{type.Name}: set the opening and closing dates for {active.Name}.");
                }
                if (!offices.Any(o => o.IsActive && o.Kind != ClearanceOfficeKind.SchoolAdmin && type.Offices.Any(l => l.OfficeId == o.Id)))
                {
                    list.Add($"{type.Name}: choose at least one office besides the School Admin.");
                }
            }
            if (!offices.Any(o => o.IsActive && o.Kind == ClearanceOfficeKind.SchoolAdmin))
            {
                list.Add("There is no active School Admin office, so no clearance can get its final approval.");
            }
            list.AddRange((await ClearanceCommon.OfficesWithoutSignatoryAsync(db, ct)).Select(o => $"{o}: no one can sign today. Assign a signatory."));
            return list;
        }

        public const int WhereMaxLength = 120;

        /// <summary>Trimmed, or null when blank.</summary>
        private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        private static string Where(ClearanceOffice o) =>
            string.Join(", ", new[] { o.Location is null ? null : $"at {o.Location}", o.OfficeHours is null ? null : $"hours {o.OfficeHours}" }.Where(s => s is not null));

        private static async Task<IResult?> ValidateOfficeAsync(AppDbContext db, OfficeRequest r, Guid? id, CancellationToken ct)
        {
            var name = (r.Name ?? string.Empty).Trim();
            if (name.Length is < 2 or > 100) return Bad("Give the office a name (2–100 characters).");
            if (!Enum.TryParse<ClearanceOfficeKind>(r.Kind, true, out var kind)) return Bad("Choose the office kind.");
            if (r.SignOrder is < 1 or > 50) return Bad("The signing order must be between 1 and 50.");
            if (Clean(r.Location)?.Length > WhereMaxLength || Clean(r.OfficeHours)?.Length > WhereMaxLength)
            {
                return Bad($"Keep the location and the office hours to {WhereMaxLength} characters each.");
            }
            if (await db.ClearanceOffices.AnyAsync(o => o.Name == name && o.Id != id, ct)) return Bad("Another office already has that name.");
            if (kind != ClearanceOfficeKind.Other && r.IsActive
                && await db.ClearanceOffices.AnyAsync(o => o.Kind == kind && o.IsActive && o.Id != id, ct))
            {
                return Bad($"There is already an active {kind} office.");
            }
            if (r.IsActive && kind == ClearanceOfficeKind.SchoolAdmin
                && await db.ClearanceOffices.AnyAsync(o => o.IsActive && o.Id != id && o.SignOrder >= r.SignOrder, ct))
            {
                return Bad("The School Admin office signs last; give it the highest signing order.");
            }
            if (r.IsActive && kind != ClearanceOfficeKind.SchoolAdmin
                && await db.ClearanceOffices.AnyAsync(o => o.IsActive && o.Id != id && o.Kind == ClearanceOfficeKind.SchoolAdmin && o.SignOrder < r.SignOrder, ct))
            {
                return Bad("Only the School Admin office can sign last. Choose an order before it.");
            }
            return null;
        }

        /// <summary>
        /// Opens a place at this order: the office already there, and those after it, move back by one.
        /// So a new office can be put right before the School Admin, who still signs last.
        /// </summary>
        private static async Task<bool> MakeRoomAsync(AppDbContext db, int order, Guid? id, CancellationToken ct)
        {
            var later = await db.ClearanceOffices.Where(o => o.Id != id && o.SignOrder >= order).ToListAsync(ct);
            if (later.All(o => o.SignOrder != order)) return false;
            foreach (var office in later) office.SignOrder++;
            return true;
        }

        // POST /api/clearance/setup/offices — add a signatory office (NFR-12: no code change).
        private static async Task<IResult> CreateOfficeAsync(OfficeRequest request, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            if (await ValidateOfficeAsync(db, request, null, ct) is { } refusal) return refusal;
            var moved = await MakeRoomAsync(db, request.SignOrder, null, ct);
            var office = new ClearanceOffice
            {
                Name = request.Name!.Trim(),
                Kind = Enum.Parse<ClearanceOfficeKind>(request.Kind!, true),
                SignOrder = request.SignOrder,
                IsActive = request.IsActive,
                Location = Clean(request.Location),
                OfficeHours = Clean(request.OfficeHours)
            };
            db.ClearanceOffices.Add(office);
            foreach (var typeId in await db.ClearanceTypes.Select(t => t.Id).ToListAsync(ct))
            {
                db.ClearanceTypeOffices.Add(new ClearanceTypeOffice { ClearanceTypeId = typeId, OfficeId = office.Id });
            }
            audit.Record(AuditAction.ClearanceSetupChanged, $"Added clearance office \"{office.Name}\" ({office.Kind}, order {office.SignOrder}).{(moved ? " Later offices moved back by one." : string.Empty)}",
                nameof(ClearanceOffice), office.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Office added. It applies to clearances approved from now on." });
        }

        // PUT /api/clearance/setup/offices/{id}
        private static async Task<IResult> UpdateOfficeAsync(Guid id, OfficeRequest request, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var office = await db.ClearanceOffices.FirstOrDefaultAsync(o => o.Id == id, ct);
            if (office is null) return Results.NotFound(new { message = "Office not found." });
            if (await ValidateOfficeAsync(db, request, id, ct) is { } refusal) return refusal;
            var before = $"{office.Name}, {office.Kind}, order {office.SignOrder}, {(office.IsActive ? "active" : "inactive")}{(Where(office) is { Length: > 0 } w ? ", " + w : string.Empty)}";
            office.Name = request.Name!.Trim();
            office.Kind = Enum.Parse<ClearanceOfficeKind>(request.Kind!, true);
            if (office.SignOrder != request.SignOrder) await MakeRoomAsync(db, request.SignOrder, id, ct);
            office.SignOrder = request.SignOrder;
            office.IsActive = request.IsActive;
            office.Location = Clean(request.Location);
            office.OfficeHours = Clean(request.OfficeHours);
            audit.Record(AuditAction.ClearanceSetupChanged,
                $"Changed clearance office from ({before}) to ({office.Name}, {office.Kind}, order {office.SignOrder}, {(office.IsActive ? "active" : "inactive")}{(Where(office) is { Length: > 0 } after ? ", " + after : string.Empty)}).",
                nameof(ClearanceOffice), office.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Office saved. Clearances already open keep their order." });
        }

        // POST /api/clearance/setup/signatories — CLR-02 (assign), CLR-09 (substitute for dates).
        private static async Task<IResult> AddSignatoryAsync(SignatoryRequest request, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var office = await db.ClearanceOffices.FirstOrDefaultAsync(o => o.Id == request.OfficeId, ct);
            if (office is null) return Bad("Choose the office.");
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId && u.IsActive, ct);
            if (user is null || user.Role is UserRole.Student or UserRole.FacultyMember) return Bad("Choose an active staff account.");
            var from = Date(request.ValidFrom);
            var to = Date(request.ValidTo);
            if (request.IsSubstitute && (from is null || to is null)) return Bad("A substitute needs a start and an end date.");
            if (from is not null && to is not null && to < from) return Bad("The end date is before the start date.");
            if (!request.IsSubstitute && await db.ClearanceSignatories.AnyAsync(s => s.OfficeId == office.Id && s.UserId == user.Id && !s.IsSubstitute, ct))
            {
                return Bad($"{user.FullName} already signs for the {office.Name}.");
            }
            var row = new ClearanceSignatory { OfficeId = office.Id, UserId = user.Id, ValidFrom = from, ValidTo = to, IsSubstitute = request.IsSubstitute };
            db.ClearanceSignatories.Add(row);
            audit.Record(AuditAction.ClearanceSetupChanged,
                $"Assigned {user.FullName} as {(request.IsSubstitute ? "substitute " : string.Empty)}signatory of the {office.Name}"
                    + (from is null && to is null ? "." : $" from {from:yyyy-MM-dd} to {to:yyyy-MM-dd}."),
                nameof(ClearanceSignatory), row.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = $"{user.FullName} can now sign for the {office.Name}." });
        }

        // DELETE /api/clearance/setup/signatories/{id}
        private static async Task<IResult> RemoveSignatoryAsync(Guid id, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var row = await db.ClearanceSignatories.Include(s => s.User).Include(s => s.Office).FirstOrDefaultAsync(s => s.Id == id, ct);
            if (row is null) return Results.NotFound();
            db.ClearanceSignatories.Remove(row);
            audit.Record(AuditAction.ClearanceSetupChanged, $"Removed {row.User!.FullName} as signatory of the {row.Office!.Name}.",
                nameof(ClearanceSignatory), row.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }

        // ------------------------------------------------------------------ clearance types (CLR-02, NFR-12)

        private static async Task<(string Name, List<Guid> Offices, IResult? Refusal)> ValidateTypeAsync(
            AppDbContext db, ClearanceTypeRequest r, Guid? id, CancellationToken ct)
        {
            var name = (r.Name ?? string.Empty).Trim();
            if (name.Length is < 2 or > 100) return (name, [], Bad("Give the clearance a name (2–100 characters)."));
            if (await db.ClearanceTypes.AnyAsync(t => t.Name == name && t.Id != id, ct)) return (name, [], Bad("Another clearance already has that name."));
            if (!r.IsActive && !await db.ClearanceTypes.AnyAsync(t => t.IsActive && t.Id != id, ct))
            {
                return (name, [], Bad("Keep at least one clearance active."));
            }
            var wanted = r.OfficeIds ?? [];
            var offices = await db.ClearanceOffices.AsNoTracking().ToListAsync(ct);
            var chosen = offices.Where(o => wanted.Contains(o.Id)).ToList();
            if (!chosen.Any(o => o.IsActive && o.Kind != ClearanceOfficeKind.SchoolAdmin))
            {
                return (name, [], Bad("Choose at least one active office besides the School Admin."));
            }
            // The School Admin gives every clearance its final approval.
            var ids = chosen.Concat(offices.Where(o => o.Kind == ClearanceOfficeKind.SchoolAdmin)).Select(o => o.Id).Distinct().ToList();
            return (name, ids, null);
        }

        private static async Task<string> OfficeNamesAsync(AppDbContext db, List<Guid> ids, CancellationToken ct) =>
            string.Join(", ", await db.ClearanceOffices.AsNoTracking().Where(o => ids.Contains(o.Id)).OrderBy(o => o.SignOrder).Select(o => o.Name).ToListAsync(ct));

        // POST /api/clearance/setup/types
        private static async Task<IResult> CreateTypeAsync(ClearanceTypeRequest request, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var (name, offices, refusal) = await ValidateTypeAsync(db, request, null, ct);
            if (refusal is not null) return refusal;
            var type = new ClearanceType { Name = name, IsActive = request.IsActive };
            db.ClearanceTypes.Add(type);
            foreach (var officeId in offices) db.ClearanceTypeOffices.Add(new ClearanceTypeOffice { ClearanceTypeId = type.Id, OfficeId = officeId });
            audit.Record(AuditAction.ClearanceSetupChanged, $"Added the clearance \"{name}\", signed by: {await OfficeNamesAsync(db, offices, ct)}.",
                nameof(ClearanceType), type.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = type.Id, message = $"{name} added. Set its opening and closing dates next." });
        }

        // PUT /api/clearance/setup/types/{id}
        private static async Task<IResult> UpdateTypeAsync(Guid id, ClearanceTypeRequest request, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var type = await db.ClearanceTypes.Include(t => t.Offices).FirstOrDefaultAsync(t => t.Id == id, ct);
            if (type is null) return Results.NotFound(new { message = "Clearance not found." });
            var (name, offices, refusal) = await ValidateTypeAsync(db, request, id, ct);
            if (refusal is not null) return refusal;
            var before = $"{type.Name}, {(type.IsActive ? "active" : "inactive")}, signed by: {await OfficeNamesAsync(db, type.Offices.Select(o => o.OfficeId).ToList(), ct)}";
            type.Name = name;
            type.IsActive = request.IsActive;
            db.ClearanceTypeOffices.RemoveRange(type.Offices.Where(o => !offices.Contains(o.OfficeId)).ToList());
            foreach (var officeId in offices.Where(o => type.Offices.All(l => l.OfficeId != o)).ToList())
            {
                db.ClearanceTypeOffices.Add(new ClearanceTypeOffice { ClearanceTypeId = id, OfficeId = officeId });
            }
            audit.Record(AuditAction.ClearanceSetupChanged,
                $"Changed a clearance from ({before}) to ({name}, {(type.IsActive ? "active" : "inactive")}, signed by: {await OfficeNamesAsync(db, offices, ct)}).",
                nameof(ClearanceType), id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Saved. Clearances already open keep their offices." });
        }

        // PUT /api/clearance/setup/period — CLR-01: one period per type and semester, closing on or before its end.
        private static async Task<IResult> SavePeriodAsync(PeriodRequest request, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var semester = await db.Semesters.FirstOrDefaultAsync(s => s.Id == request.SemesterId, ct);
            if (semester is null) return Bad("Choose the semester.");
            if (Date(request.OpenDate) is not { } open || Date(request.CloseDate) is not { } close) return Bad("Enter the opening and closing dates.");
            if (close < open) return Bad("The closing date must be on or after the opening date.");
            if (semester.EndDate != default && close > semester.EndDate) return Bad($"The period must close on or before the end of the semester ({semester.EndDate:MMMM d, yyyy}).");

            var typeId = request.TypeId ?? ClearanceType.DefaultId;
            var typeName = await db.ClearanceTypes.Where(t => t.Id == typeId).Select(t => t.Name).FirstOrDefaultAsync(ct);
            if (typeName is null) return Bad("Choose the clearance.");

            var period = await db.ClearancePeriods.FirstOrDefaultAsync(p => p.SemesterId == semester.Id && p.ClearanceTypeId == typeId, ct);
            var before = period is null ? "unset" : $"{period.OpenDate:yyyy-MM-dd} to {period.CloseDate:yyyy-MM-dd}";
            if (period is null)
            {
                period = new ClearancePeriod { SemesterId = semester.Id, ClearanceTypeId = typeId };
                db.ClearancePeriods.Add(period);
            }
            period.OpenDate = open;
            period.CloseDate = close;
            period.UpdatedAtUtc = DateTime.UtcNow;
            audit.Record(AuditAction.ClearanceSetupChanged, $"{typeName} period for {semester.Name} changed from {before} to {open:yyyy-MM-dd} to {close:yyyy-MM-dd}.",
                nameof(ClearancePeriod), period.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Clearance period saved." });
        }

        // ------------------------------------------------------------------ certificate

        // GET /api/clearance/certificates/{id}/pdf — for the student it belongs to, or any clearance staff.
        private static async Task<IResult> CertificatePdfAsync(Guid id, System.Security.Claims.ClaimsPrincipal principal, AppDbContext db,
            IOptions<EmailOptions> emailOptions, CancellationToken ct)
        {
            var cert = await db.ClearanceCertificates.AsNoTracking()
                .Include(c => c.Clearance).ThenInclude(c => c!.StudentRegistration)
                .Include(c => c.Clearance).ThenInclude(c => c!.Period).ThenInclude(p => p!.Semester)
                .Include(c => c.Clearance).ThenInclude(c => c!.Period).ThenInclude(p => p!.ClearanceType)
                .Include(c => c.Clearance).ThenInclude(c => c!.Items).ThenInclude(i => i.Office)
                .FirstOrDefaultAsync(c => c.Id == id, ct);
            if (cert is null) return Results.NotFound();
            var userId = ClearanceCommon.UserId(principal);
            var reg = cert.Clearance!.StudentRegistration!;
            var isStaff = ClearanceCommon.StaffRoles.Any(principal.IsInRole);
            if (reg.UserId != userId && !isStaff) return Results.NotFound();

            var url = $"{emailOptions.Value.ClientBaseUrl.TrimEnd('/')}/verify-clearance/{cert.ReferenceNo}";
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
            var qr = new PngByteQRCode(data).GetGraphic(8);
            var settings = await db.GetSettingsAsync(ct);
            var bytes = new CertificatePdf(cert, reg, qr, url, settings.InstitutionName).GeneratePdf();
            return Results.File(bytes, "application/pdf", $"{cert.ReferenceNo}.pdf");
        }

        // GET /api/clearance/verify/{ref} — public; shows only the reference, issue date and validity (CLR-14).
        private static async Task<IResult> VerifyAsync(string referenceNo, AppDbContext db, CancellationToken ct)
        {
            var reference = (referenceNo ?? string.Empty).Trim().ToUpperInvariant();
            var cert = await db.ClearanceCertificates.AsNoTracking().FirstOrDefaultAsync(c => c.ReferenceNo == reference, ct);
            if (cert is null) return Results.Ok(new { found = false, referenceNo = reference });
            return Results.Ok(new
            {
                found = true,
                referenceNo = cert.ReferenceNo,
                issuedOn = InstitutionClock.ToLocal(cert.IssuedAtUtc).ToString("yyyy-MM-dd"),
                valid = cert.RevokedAtUtc is null
            });
        }

        private sealed class CertificatePdf(ClearanceCertificate cert, StudentRegistration reg, byte[] qr, string url, string institution) : IDocument
        {
            private static readonly Color Brand = Color.FromHex("#003399");
            private static readonly Color Muted = Color.FromHex("#5b6c99");

            public DocumentMetadata GetMetadata() => new() { Title = $"Clearance certificate {cert.ReferenceNo}", Author = "SEN-GEN" };

            public void Compose(IDocumentContainer container) => container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(50);
                page.DefaultTextStyle(t => t.FontSize(11).FontFamily(Fonts.Calibri));
                page.Content().Column(col =>
                {
                    col.Spacing(10);
                    col.Item().AlignCenter().Text(institution.ToUpperInvariant()).FontSize(16).Bold().FontColor(Brand);
                    col.Item().AlignCenter().Text("STUDENT CLEARANCE CERTIFICATE").FontSize(20).Bold();
                    col.Item().AlignCenter().Text(cert.Clearance!.Period!.ClearanceTypeId == ClearanceType.DefaultId
                        ? cert.Clearance.Period.Semester!.Name
                        : $"{cert.Clearance.Period.ClearanceType!.Name} · {cert.Clearance.Period.Semester!.Name}").FontColor(Muted);
                    if (cert.RevokedAtUtc is not null)
                    {
                        col.Item().AlignCenter().Text($"REVOKED — {cert.RevokeReason}").FontSize(14).Bold().FontColor(Color.FromHex("#b02a4a"));
                    }
                    col.Item().PaddingTop(20).Text(t =>
                    {
                        t.Span("This certifies that ");
                        t.Span($"{reg.FirstName} {reg.MiddleName} {reg.LastName}".Replace("  ", " ")).Bold();
                        t.Span($", student no. {reg.OfficialStudentNumber ?? reg.StudentNumber}, {reg.Program}, is ");
                        t.Span("FULLY CLEARED").Bold();
                        t.Span(" of all accountabilities with the offices below for the term stated above.");
                    });
                    col.Item().PaddingTop(10).Table(table =>
                    {
                        table.ColumnsDefinition(c => { c.ConstantColumn(30); c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(1.4f); });
                        foreach (var label in new[] { "#", "Office", "Signed by", "Date" })
                        {
                            table.Cell().BorderBottom(1).Padding(3).Text(label).Bold();
                        }
                        foreach (var item in cert.Clearance.Items.OrderBy(i => i.SignOrder))
                        {
                            table.Cell().Padding(3).Text(item.SignOrder.ToString());
                            table.Cell().Padding(3).Text(item.Office!.Name);
                            table.Cell().Padding(3).Text(item.Status == ClearanceItemStatus.Waived ? $"Waived: {item.WaiveReason}" : item.SignedByName ?? "—");
                            table.Cell().Padding(3).Text(item.SignedAtUtc is { } s ? InstitutionClock.ToLocal(s).ToString("MMM d, yyyy") : "—");
                        }
                    });
                    col.Item().PaddingTop(30).Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"Reference no. {cert.ReferenceNo}").Bold();
                            c.Item().Text($"Issued {InstitutionClock.ToLocal(cert.IssuedAtUtc):MMMM d, yyyy}").FontColor(Muted);
                            c.Item().PaddingTop(6).Text("Scan the QR code, or open the address below, to check that this certificate is valid.").FontSize(9).FontColor(Muted);
                            c.Item().Text(url).FontSize(8).FontColor(Brand);
                        });
                        row.ConstantItem(120).Image(qr);
                    });
                });
            });
        }
    }
}
