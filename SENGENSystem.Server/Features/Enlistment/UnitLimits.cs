using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Enlistment
{
    /// <summary>
    /// How many units one student may hold this term (FR-ENL-09/26): the Registrar's overload for them
    /// if there is one, otherwise the limit on the Parameters page (25 by default), or no limit when
    /// that is set to 0. Seat requests and recommended subjects both ask here, so they agree.
    /// </summary>
    internal static class UnitLimits
    {
        public record Limit(int? MaxUnits, bool IsOverload);

        public static async Task<Limit> ForStudentAsync(
            AppDbContext db, SystemSettings settings, Guid registrationId, Guid semesterId, CancellationToken ct)
        {
            var overload = await db.UnitOverloads.AsNoTracking()
                .Where(o => o.StudentRegistrationId == registrationId && o.SemesterId == semesterId)
                .Select(o => (int?)o.MaxUnits)
                .FirstOrDefaultAsync(ct);
            if (overload is { } units) return new Limit(units, true);
            return new Limit(settings.MaxEnlistmentUnitsPerStudent > 0 ? settings.MaxEnlistmentUnitsPerStudent : null, false);
        }

        /// <summary>The units a student holds this term: every seat requested or approved.</summary>
        public static Task<int> HeldUnitsAsync(AppDbContext db, Guid registrationId, Guid semesterId, CancellationToken ct) =>
            db.SlotRequests.AsNoTracking()
                .Where(r => r.StudentRegistrationId == registrationId
                    && r.Section!.SemesterId == semesterId
                    && (r.Status == SlotRequestStatus.Requested || r.Status == SlotRequestStatus.Approved))
                .SumAsync(r => r.Section!.Subject!.Units, ct);
    }
}
