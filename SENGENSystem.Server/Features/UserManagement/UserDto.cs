using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.UserManagement
{
    /// <summary>A user account as seen in the School Admin's management console (FR-AUTH-07).</summary>
    public record UserDto(
        Guid Id,
        string FirstName,
        string LastName,
        string FullName,
        string Email,
        string Role,
        bool IsActive,
        string CreatedAtUtc,
        string? TermsAcceptedAtUtc,
        // A Faculty member's teaching profile: department (the profile's program), Employee ID and
        // unit-load ceiling. Null for other roles and for a faculty account with no profile yet.
        string? Department = null,
        string? EmployeeId = null,
        int? MaxLoadUnits = null)
    {
        public static UserDto From(User u) => From(u, null);

        public static UserDto From(User u, TeachingProfileView? profile) =>
            new(
                u.Id,
                u.FirstName,
                u.LastName,
                u.FullName,
                u.Email,
                u.Role.ToString(),
                u.IsActive,
                DateTime.SpecifyKind(u.CreatedAtUtc, DateTimeKind.Utc).ToString("o"),
                u.TermsAcceptedAtUtc is { } t ? DateTime.SpecifyKind(t, DateTimeKind.Utc).ToString("o") : null,
                profile?.Department,
                profile?.EmployeeId,
                profile?.MaxLoadUnits);
    }
}
