using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Common.Persistence
{
    /// <summary>
    /// Out-of-the-box setup for the OJT and Clearance subsystems, run on every start and idempotent.
    /// <list type="bullet">
    /// <item>The five signatory offices in the school's fixed order (BR-C8/C9), each given the first
    /// active account of its role as signatory — only when the offices are first created, so an
    /// administrator's later choices are never overwritten.</item>
    /// <item>ITP's starting figure of 320 required hours for the active term (BR-O2), only while no
    /// OJT hours have been set at all. HRA and HRS stay unset until the Academic Head enters them.</item>
    /// </list>
    /// </summary>
    internal static class OjtClearanceSeed
    {
        private static readonly (string Name, ClearanceOfficeKind Kind, UserRole Role)[] DefaultOffices =
        [
            ("Cashier", ClearanceOfficeKind.Cashier, UserRole.Cashier),
            ("Admission Office", ClearanceOfficeKind.Admission, UserRole.AdmissionOfficer),
            ("Registrar", ClearanceOfficeKind.Registrar, UserRole.Registrar),
            ("Academic Head", ClearanceOfficeKind.AcademicHead, UserRole.AcademicHead),
            ("School Admin", ClearanceOfficeKind.SchoolAdmin, UserRole.SchoolAdmin)
        ];

        public static async Task SeedAsync(AppDbContext db)
        {
            if (!await db.ClearanceOffices.AnyAsync())
            {
                var order = 0;
                foreach (var (name, kind, role) in DefaultOffices)
                {
                    var office = new ClearanceOffice { Name = name, Kind = kind, SignOrder = ++order };
                    db.ClearanceOffices.Add(office);
                    db.ClearanceTypeOffices.Add(new ClearanceTypeOffice { ClearanceTypeId = ClearanceType.DefaultId, OfficeId = office.Id });
                    var signatory = await db.Users.AsNoTracking()
                        .Where(u => u.IsActive && u.Role == role)
                        .OrderBy(u => u.CreatedAtUtc)
                        .Select(u => (Guid?)u.Id)
                        .FirstOrDefaultAsync();
                    if (signatory is { } userId)
                    {
                        db.ClearanceSignatories.Add(new ClearanceSignatory { OfficeId = office.Id, UserId = userId });
                    }
                }
                await db.SaveChangesAsync();
            }

            if (!await db.OjtRequirements.AnyAsync())
            {
                var active = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive);
                var admin = await db.Users.AsNoTracking()
                    .Where(u => u.Role == UserRole.SuperAdmin || u.Role == UserRole.SchoolAdmin)
                    .Select(u => (Guid?)u.Id).FirstOrDefaultAsync();
                if (active is not null && admin is { } adminId)
                {
                    db.OjtRequirements.Add(new OjtRequirement
                    {
                        Program = ProgramTrack.ITP,
                        SemesterId = active.Id,
                        RequiredHours = 320,
                        MaxHoursPerDay = 8,
                        SetByUserId = adminId
                    });
                    await db.SaveChangesAsync();
                }
            }
        }
    }
}
