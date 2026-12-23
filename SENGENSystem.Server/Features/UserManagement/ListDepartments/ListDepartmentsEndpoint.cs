using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.UserManagement.ListDepartments
{
    // Vertical slice: the departments a Faculty member can be given in User management's New user
    // and Edit dialogs — every program with a curriculum, plus any a teacher already has
    // (FacultyDepartments.ListAsync).
    public static class ListDepartmentsEndpoint
    {
        public static IEndpointRouteBuilder MapListDepartments(this IEndpointRouteBuilder app)
        {
            app.MapGet("/api/users/departments", HandleAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.SuperAdmin)));
            return app;
        }

        private static async Task<IResult> HandleAsync(AppDbContext db, CancellationToken ct) =>
            Results.Ok(new { departments = await FacultyDepartments.ListAsync(db, ct) });
    }
}
