using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Auth;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Ojt;
using Access = SENGENSystem.Server.Common.Auth.RoleAccess;

namespace SENGENSystem.Server.Features.Owlie
{
    /// <summary>
    /// Vertical slice: Owlie AI, the help assistant behind the round button at the bottom right (FR-HELP-01).
    /// Everyone signed in may ask while the Super Admin has it on. Owlie sees the help guide, the person's
    /// role and first name, the page they are on and the pages they can open; never their records.
    /// Conversations are not stored.
    /// </summary>
    public static partial class OwlieEndpoints
    {
        public const int MaxTurns = 20;
        public const int MaxQuestionLength = 1500;
        public const int MaxAnswerLength = 6000;

        public record Turn(string? Role, string? Text);

        public record ChatRequest(List<Turn>? Messages, string? Page);

        public record SettingsRequest(bool? Enabled);

        private static readonly Lazy<string> Guide = new(() =>
        {
            using var stream = typeof(OwlieEndpoints).Assembly.GetManifestResourceStream("SENGENSystem.Server.Features.Owlie.OwlieGuide.md")
                ?? throw new InvalidOperationException("OwlieGuide.md is not embedded in the server.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        });

        public static IEndpointRouteBuilder MapOwlie(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/owlie").RequireAuthorization();
            group.MapGet("status", StatusAsync);
            group.MapPost("chat", ChatAsync);

            // On the Super Admin's Settings page; behind System parameters' address so Role access knows it.
            var settings = app.MapGroup("/api/parameters/owlie")
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.SuperAdmin)));
            settings.MapGet("", SettingsAsync);
            settings.MapPut("", SaveSettingsAsync);
            return app;
        }

        private static async Task<IResult> StatusAsync(AppDbContext db, CancellationToken ct) =>
            Results.Ok(new { enabled = (await db.GetSettingsAsync(ct)).OwlieEnabled });

        private static async Task<IResult> SettingsAsync(AppDbContext db, IOwlieModel model, Microsoft.Extensions.Options.IOptions<OwlieOptions> options, CancellationToken ct) =>
            Results.Ok(new
            {
                enabled = (await db.GetSettingsAsync(ct)).OwlieEnabled,
                hasKey = model.HasKey,
                model = options.Value.Model,
                questionsPerWindow = Math.Max(1, options.Value.QuestionsPerWindow),
                windowMinutes = Math.Max(1, options.Value.QuestionWindowMinutes)
            });

        private static async Task<IResult> SaveSettingsAsync(SettingsRequest request, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            if (request.Enabled is not { } enabled) return Results.BadRequest(new { message = "Say whether Owlie is on or off." });
            var s = await db.GetSettingsForUpdateAsync(ct);
            if (s.OwlieEnabled == enabled) return Results.Ok(new { enabled, message = "Nothing changed." });
            s.OwlieEnabled = enabled;
            audit.Record(AuditAction.OwlieSettingsChanged, enabled ? "Turned Owlie AI on for everyone signed in." : "Turned Owlie AI off.");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { enabled, message = enabled ? "Owlie is on. Everyone signed in now sees the Owlie button." : "Owlie is off." });
        }

        private static async Task<IResult> ChatAsync(ChatRequest request, ClaimsPrincipal principal, AppDbContext db, IOwlieModel model,
            OwlieQuota quota, Access access, CancellationToken ct)
        {
            if (!(await db.GetSettingsAsync(ct)).OwlieEnabled)
            {
                return Results.Conflict(new { message = "Owlie is turned off." });
            }
            if (Conversation(request.Messages) is not { } turns)
            {
                return Results.BadRequest(new { message = $"Type a question of up to {MaxQuestionLength} characters." });
            }
            if (OjtCommon.UserId(principal) is not { } userId || Access.RoleOf(principal) is not { } role)
            {
                return Results.Unauthorized();
            }
            if (!quota.TryTake(userId))
            {
                return Results.Json(new { message = "That's a lot of questions in a short time. Wait a few minutes, then ask again." },
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            var firstName = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FirstName).FirstOrDefaultAsync(ct);
            var context = await ContextAsync(firstName, role, userId, Page(request.Page), db, access, ct);
            try
            {
                var answer = await model.AskAsync(new OwlieQuestion(Guide.Value, context, turns), ct);
                return Results.Ok(new { reply = answer.Text, declined = answer.Declined });
            }
            catch (OwlieUnavailableException ex)
            {
                return Results.Json(new { message = ex.Message }, statusCode: ex.Status);
            }
        }

        /// <summary>
        /// The conversation as the model must see it: the latest <see cref="MaxTurns"/> messages, starting and
        /// ending with the person and taking turns. Null when the last message is not a usable question.
        /// </summary>
        internal static List<OwlieTurn>? Conversation(List<Turn>? messages)
        {
            static bool FromPerson(Turn m) => !string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase);
            if (messages is not { Count: > 0 } || messages[^1] is not { } question || !FromPerson(question)) return null;
            if ((question.Text ?? string.Empty).Trim() is not { Length: > 0 and <= MaxQuestionLength }) return null;
            var turns = new List<OwlieTurn>();
            foreach (var m in messages.TakeLast(MaxTurns))
            {
                var fromPerson = FromPerson(m);
                var text = (m.Text ?? string.Empty).Trim();
                // An earlier message that is empty or too long is left out rather than refusing the new question.
                if (text.Length == 0 || text.Length > (fromPerson ? MaxQuestionLength : MaxAnswerLength)) continue;
                // Two in a row from the same side (a question that failed and was asked again): keep the later one.
                if (turns.Count > 0 && turns[^1].FromPerson == fromPerson) turns[^1] = new OwlieTurn(fromPerson, text);
                else turns.Add(new OwlieTurn(fromPerson, text));
            }
            while (turns.Count > 0 && !turns[0].FromPerson) turns.RemoveAt(0);
            return turns.Count > 0 && turns[^1].FromPerson ? turns : null;
        }

        [GeneratedRegex("^/[a-z0-9/-]{0,80}$")]
        private static partial Regex PagePath();

        private static string? Page(string? page) => page is not null && PagePath().IsMatch(page) ? page : null;

        private static readonly Dictionary<UserRole, string> RoleNames = new()
        {
            [UserRole.Student] = "Student",
            [UserRole.FacultyMember] = "Faculty Member",
            [UserRole.AdmissionOfficer] = "Admission Officer",
            [UserRole.Registrar] = "Registrar",
            [UserRole.AcademicHead] = "Academic Head",
            [UserRole.Cashier] = "Cashier",
            [UserRole.SchoolAdmin] = "School Admin",
            [UserRole.SuperAdmin] = "Super Admin"
        };

        /// <summary>Who is asking, from where, and which pages they can open (Role access applied).</summary>
        private static async Task<string> ContextAsync(string? firstName, UserRole role, Guid userId, string? page, AppDbContext db, Access access, CancellationToken ct)
        {
            var changed = await access.ChangedAsync(ct);
            var pages = role switch
            {
                UserRole.SuperAdmin => RoleFunctions.All.ToList(),
                UserRole.SchoolAdmin => RoleFunctions.All.Where(f => f.SchoolAdminHasIt && f.Scope != FunctionScope.SuperAdminOnly).ToList(),
                _ => RoleFunctions.All.Where(f => Access.Has(changed, f, role)).ToList()
            };
            if (role == UserRole.FacultyMember && (await OjtCoordinators.ProgramsAsync(db, userId, ct)).Count > 0)
            {
                pages.AddRange(RoleFunctions.All.Where(f => f.Key is OjtCoordinators.Home or OjtCoordinators.Page && !pages.Contains(f)));
            }

            var text = new StringBuilder();
            text.AppendLine("# The person asking");
            text.AppendLine($"Role: {RoleNames.GetValueOrDefault(role, role.ToString())}.");
            if (!string.IsNullOrWhiteSpace(firstName)) text.AppendLine($"First name: {firstName.Trim()}.");
            if (page is not null) text.AppendLine($"They are on the page {page}.");
            text.AppendLine($"Today is {InstitutionClock.Now:dddd, MMMM d, yyyy} in the Philippines.");
            text.AppendLine();
            text.AppendLine("# Pages this person can open");
            text.AppendLine("Dashboard (/), Notifications (/notifications), Profile settings (/profile), Settings (/settings), Help (/help), Report a problem (/feedback).");
            if (role is UserRole.SchoolAdmin or UserRole.SuperAdmin) text.AppendLine("Role access (/role-access).");
            foreach (var group in pages.GroupBy(f => f.Group))
            {
                text.AppendLine($"{group.Key}: {string.Join(", ", group.Select(f => $"{f.Label} ({f.Key})"))}.");
            }
            return text.ToString();
        }
    }

    /// <summary>
    /// A per-person allowance of questions. The app's rate limiter runs before sign-in is read, so it can only
    /// count by address, and a whole campus shares one; this counts by account.
    /// </summary>
    public sealed class OwlieQuota : IDisposable
    {
        private readonly PartitionedRateLimiter<Guid> limiter;

        public OwlieQuota(Microsoft.Extensions.Options.IOptions<OwlieOptions> options)
        {
            var o = options.Value;
            limiter = PartitionedRateLimiter.Create<Guid, Guid>(id => RateLimitPartition.GetFixedWindowLimiter(id, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, o.QuestionsPerWindow),
                Window = TimeSpan.FromMinutes(Math.Max(1, o.QuestionWindowMinutes)),
                QueueLimit = 0
            }));
        }

        public bool TryTake(Guid userId)
        {
            using var lease = limiter.AttemptAcquire(userId);
            return lease.IsAcquired;
        }

        public void Dispose() => limiter.Dispose();
    }
}
