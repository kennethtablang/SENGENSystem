using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Auth;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.EnrollmentCycle;
using SENGENSystem.Server.Features.Ojt;
using Access = SENGENSystem.Server.Common.Auth.RoleAccess;

namespace SENGENSystem.Server.Features.Owlie
{
    /// <summary>
    /// Vertical slice: Owlie AI, the help assistant behind the round button at the bottom right (FR-HELP-01).
    /// Everyone signed in may ask while the Super Admin has it on. Owlie sees the help guide, the person's
    /// role, the page they are on, the pages they can open and how things stand at the school today; never
    /// their name or records. Emails, phone numbers, ID numbers and passwords are taken out of what they
    /// type (<see cref="OwlieRedaction"/>). Conversations are not stored (FR-HELP-06).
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
            // The same question, with the answer sent as it is written: one JSON object per line.
            group.MapPost("chat/stream", ChatStreamAsync);

            // On the Super Admin's Settings page; behind System parameters' address so Role access knows it.
            var settings = app.MapGroup("/api/parameters/owlie")
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.SuperAdmin)));
            settings.MapGet("", SettingsAsync);
            settings.MapPut("", SaveSettingsAsync);
            settings.MapPost("check", CheckAsync);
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

        private static async Task<IResult> CheckAsync(IOwlieModel model, CancellationToken ct)
        {
            var check = await model.CheckAsync(ct);
            return Results.Ok(new { ok = check.Ok, message = check.Message });
        }

        /// <summary>
        /// Everything checked before a question goes to the AI: Owlie is on, the question is usable, and this
        /// person has questions left. Either the question to send or the reply that says why not.
        /// </summary>
        private static async Task<(OwlieQuestion? Question, IResult? Refused)> QuestionAsync(ChatRequest request, ClaimsPrincipal principal,
            AppDbContext db, OwlieQuota quota, Access access, CancellationToken ct)
        {
            if (!(await db.GetSettingsAsync(ct)).OwlieEnabled)
            {
                return (null, Results.Conflict(new { message = "Owlie is turned off." }));
            }
            if (Conversation(request.Messages) is not { } turns)
            {
                return (null, Results.BadRequest(new { message = $"Type a question of up to {MaxQuestionLength} characters." }));
            }
            if (OjtCommon.UserId(principal) is not { } userId || Access.RoleOf(principal) is not { } role)
            {
                return (null, Results.Unauthorized());
            }
            if (!quota.TryTake(userId))
            {
                return (null, Results.Json(new { message = "That's a lot of questions in a short time. Wait a few minutes, then ask again." },
                    statusCode: StatusCodes.Status429TooManyRequests));
            }

            var context = await ContextAsync(role, userId, Page(request.Page), db, access, ct);
            return (new OwlieQuestion(Guide.Value, context, turns), null);
        }

        private static async Task<IResult> ChatAsync(ChatRequest request, ClaimsPrincipal principal, AppDbContext db, IOwlieModel model,
            OwlieQuota quota, Access access, CancellationToken ct)
        {
            var (question, refused) = await QuestionAsync(request, principal, db, quota, access, ct);
            if (refused is not null) return refused;
            try
            {
                await foreach (var chunk in model.StreamAsync(question!, ct))
                {
                    if (chunk.Final is { } answer) return Results.Ok(new { reply = answer.Text, declined = answer.Declined });
                }
                return Results.Json(new { message = "Owlie couldn't answer just now. Try again in a moment." }, statusCode: StatusCodes.Status502BadGateway);
            }
            catch (OwlieUnavailableException ex)
            {
                return Results.Json(new { message = ex.Message }, statusCode: ex.Status);
            }
        }

        private static readonly byte[] NewLine = "\n"u8.ToArray();

        /// <summary>
        /// The answer as it is written. A failure before the first word still gets its proper status and
        /// message; once words have gone out, the last line says what went wrong instead.
        /// Lines: <c>{"text":"..."}</c> while writing, then <c>{"done":true,"reply":"...","declined":false}</c>
        /// or <c>{"error":"..."}</c>.
        /// </summary>
        private static async Task ChatStreamAsync(HttpContext http, ChatRequest request, ClaimsPrincipal principal, AppDbContext db,
            IOwlieModel model, OwlieQuota quota, Access access)
        {
            var ct = http.RequestAborted;
            var (question, refused) = await QuestionAsync(request, principal, db, quota, access, ct);
            if (refused is not null)
            {
                await refused.ExecuteAsync(http);
                return;
            }

            await using var chunks = model.StreamAsync(question!, ct).GetAsyncEnumerator(ct);
            bool more;
            try
            {
                more = await chunks.MoveNextAsync();
            }
            catch (OwlieUnavailableException ex)
            {
                await Results.Json(new { message = ex.Message }, statusCode: ex.Status).ExecuteAsync(http);
                return;
            }

            http.Response.ContentType = "application/x-ndjson; charset=utf-8";
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers["X-Accel-Buffering"] = "no";
            http.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
            var body = http.Response.Body;

            async Task WriteAsync(object line)
            {
                await JsonSerializer.SerializeAsync(body, line, JsonSerializerOptions.Web, ct);
                await body.WriteAsync(NewLine, ct);
                await body.FlushAsync(ct);
            }

            try
            {
                while (more)
                {
                    var chunk = chunks.Current;
                    if (chunk.Final is { } answer)
                    {
                        await WriteAsync(new { done = true, reply = answer.Text, declined = answer.Declined });
                        return;
                    }
                    if (chunk.Text is { Length: > 0 } text) await WriteAsync(new { text });
                    more = await chunks.MoveNextAsync();
                }
                await WriteAsync(new { error = "Owlie couldn't answer just now. Try again in a moment." });
            }
            catch (OwlieUnavailableException ex)
            {
                await WriteAsync(new { error = ex.Message });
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
                // Personal details never leave the server, even if the browser did not take them out.
                text = OwlieRedaction.Redact(text).Text;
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

        // The pages every signed-in person has, which are not in RoleFunctions.
        private static readonly (string Path, string Label)[] CommonPages =
        [
            ("/", "Dashboard"), ("/notifications", "Notifications"), ("/profile", "Profile settings"),
            ("/settings", "Settings"), ("/help", "Help"), ("/feedback", "Report a problem")
        ];

        /// <summary>
        /// Who is asking, from where, which pages they can open (Role access applied), and how things stand at
        /// the school today. Nothing here is about any one student: the term, its stage and the switches are
        /// the same for everyone.
        /// </summary>
        private static async Task<string> ContextAsync(UserRole role, Guid userId, string? page, AppDbContext db, Access access, CancellationToken ct)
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
            if (page is not null)
            {
                var label = CommonPages.FirstOrDefault(c => c.Path == page).Label
                    ?? RoleFunctions.All.FirstOrDefault(f => f.Key == page)?.Label;
                text.AppendLine(label is null ? $"They are on the page {page}." : $"They are on the page {label} ({page}).");
            }
            text.AppendLine($"Today is {InstitutionClock.Now:dddd, MMMM d, yyyy} in the Philippines.");
            text.AppendLine();
            await SchoolNowAsync(text, db, ct);
            text.AppendLine();
            text.AppendLine("# Pages this person can open");
            text.AppendLine(string.Join(", ", CommonPages.Select(c => $"{c.Label} ({c.Path})")) + ".");
            if (role is UserRole.SchoolAdmin or UserRole.SuperAdmin) text.AppendLine("Role access (/role-access).");
            foreach (var group in pages.GroupBy(f => f.Group))
            {
                text.AppendLine($"{group.Key}: {string.Join(", ", group.Select(f => $"{f.Label} ({f.Key})"))}.");
            }
            return text.ToString();
        }

        /// <summary>
        /// The term and the switches that decide what people can do today, so Owlie can say "enlistment is
        /// closed right now" or "the limit is 24 units" instead of "unless the school changed it".
        /// </summary>
        private static async Task SchoolNowAsync(StringBuilder text, AppDbContext db, CancellationToken ct)
        {
            var settings = await db.GetSettingsAsync(ct);
            var term = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);
            text.AppendLine("# Right now at the school");
            if (term is null)
            {
                text.AppendLine("No term is active yet, so registration and enlistment are not open.");
            }
            else
            {
                text.AppendLine($"Active term: {term.Name}. Its enrollment stage: {EnrollmentCyclePolicy.Label(term.EnrollmentStage)}.");
                var gate = await EnrollmentCyclePolicy.CheckEnlistmentAsync(db, ct);
                text.AppendLine(gate.Open
                    ? "Subject enlistment is open: cleared students can request seats now."
                    : $"Subject enlistment is not open. What students are told: {gate.Reason}");
                text.AppendLine(settings.TermActivationOpen
                    ? "Returning students can request term activation."
                    : "Term activation requests are paused.");

                var today = InstitutionClock.Today;
                var periods = await db.ClearancePeriods.AsNoTracking().Include(p => p.ClearanceType)
                    .Where(p => p.SemesterId == term.Id).ToListAsync(ct);
                foreach (var p in periods.OrderBy(p => p.OpenDate))
                {
                    var name = p.ClearanceType?.Name ?? "Clearance";
                    var state = p.IsOpenOn(today) ? "open now" : today < p.OpenDate ? "not open yet" : "closed";
                    text.AppendLine($"{name} period: {p.OpenDate:MMMM d, yyyy} to {p.CloseDate:MMMM d, yyyy} ({state}).");
                }
                if (periods.Count == 0) text.AppendLine("The clearance period for this term is not set yet.");
            }
            text.AppendLine(settings.MaxEnlistmentUnitsPerStudent > 0
                ? $"Unit limit: {settings.MaxEnlistmentUnitsPerStudent} units a term, unless the Registrar granted that student an overload."
                : "Unit limit: none is set, so students may hold any number of units.");
            text.AppendLine(settings.AutoPreAuthorize
                ? "Pre-authorization is automatic once a registration is confirmed."
                : "Pre-authorization is done by the Admission Office or Registrar.");
            text.AppendLine(settings.AutoApproveSeats
                ? "Seat requests are approved automatically when they pass every check."
                : "The Registrar approves each seat request.");
            text.AppendLine(settings.CloseTermEnabled
                ? "Close the term is turned on for the Registrar."
                : "Close the term is turned off; results are recorded per student or by Excel import.");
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
