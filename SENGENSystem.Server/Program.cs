using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using SENGENSystem.Server.Common.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Auth;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.AcademicRecords;
using SENGENSystem.Server.Features.Clearance;
using SENGENSystem.Server.Features.Ojt;
using SENGENSystem.Server.Features.AcademicSetup.Buildings;
using SENGENSystem.Server.Features.Analytics.RoomUtilization;
using SENGENSystem.Server.Features.AcademicSetup.ClassSections;
using SENGENSystem.Server.Features.AcademicSetup.Rooms;
using SENGENSystem.Server.Features.AcademicSetup.SchoolYears;
using SENGENSystem.Server.Features.AcademicSetup.Semesters;
using SENGENSystem.Server.Features.Audit.GetAuditTrail;
using SENGENSystem.Server.Features.Curriculum.Curricula;
using SENGENSystem.Server.Features.Curriculum.Subjects;
using SENGENSystem.Server.Features.Dashboard;
using SENGENSystem.Server.Features.EnrollmentCycle;
using SENGENSystem.Server.Features.Documents.Checklist;
using SENGENSystem.Server.Features.Documents.Reminders;
using SENGENSystem.Server.Features.Documents.Transfer;
using SENGENSystem.Server.Features.Documents.Requirements;
using SENGENSystem.Server.Features.Enlistment.Approvals;
using SENGENSystem.Server.Features.Enlistment.Overloads;
using SENGENSystem.Server.Features.Enlistment.SeatCounts;
using SENGENSystem.Server.Features.Enlistment.Browse;
using SENGENSystem.Server.Features.Enlistment.MyEnlistment;
using SENGENSystem.Server.Features.Enlistment.Recommended;
using SENGENSystem.Server.Features.Enlistment.RequestSlot;
using SENGENSystem.Server.Features.FacultyLoad;
using SENGENSystem.Server.Features.FacultyLoad.Preferences;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Features.StudentApp;
using SENGENSystem.Server.Features.SystemInfo;
using SENGENSystem.Server.Features.Navigation;
using SENGENSystem.Server.Features.Notifications;
using SENGENSystem.Server.Features.Notifications.Outbox;
using SENGENSystem.Server.Features.Survey;
using SENGENSystem.Server.Features.Feedback;
using SENGENSystem.Server.Features.FileBackups;
using SENGENSystem.Server.Features.PreEnrollment.Import;
using SENGENSystem.Server.Features.PreEnrollment.PreAuthorize;
using SENGENSystem.Server.Features.Registration.AssignStudentNumber;
using SENGENSystem.Server.Features.Registration.LinkAccount;
using SENGENSystem.Server.Features.Auth.ForgotPassword;
using SENGENSystem.Server.Features.Auth.Login;
using SENGENSystem.Server.Features.Auth.TwoFactor;
using SENGENSystem.Server.Features.Profile.TwoFactor;
using SENGENSystem.Server.Features.Auth.Me;
using SENGENSystem.Server.Features.Auth.Register;
using SENGENSystem.Server.Features.Profile.ChangeEmail;
using SENGENSystem.Server.Features.Profile.ChangePassword;
using SENGENSystem.Server.Features.Profile.UpdateProfile;
using SENGENSystem.Server.Features.Profile.Avatar;
using SENGENSystem.Server.Features.Publishing.GetPublishedSchedule;
using SENGENSystem.Server.Features.Publishing.PublishSchedule;
using SENGENSystem.Server.Features.Registration.Manage;
using SENGENSystem.Server.Features.Registration.SelfService;
using SENGENSystem.Server.Features.Registration.Shift;
using SENGENSystem.Server.Features.Reports;
using SENGENSystem.Server.Features.Reports.FacultyLoading;
using SENGENSystem.Server.Features.Reports.Live;
using SENGENSystem.Server.Features.Reports.RoomGrid;
using SENGENSystem.Server.Features.Reports.SemesterExport;
using SENGENSystem.Server.Features.Reports.SystemExport;
using SENGENSystem.Server.Features.Registration.RegisterStudent;
using SENGENSystem.Server.Features.Registration.TermActivation;
using SENGENSystem.Server.Features.Registration.TransfereeEvaluation;
using SENGENSystem.Server.Features.Reports.Prospectus;
using SENGENSystem.Server.Features.SystemParameters;
using SENGENSystem.Server.Features.Scheduling.Board;
using SENGENSystem.Server.Features.Scheduling.Engine;
using SENGENSystem.Server.Features.Scheduling.Finalize;
using SENGENSystem.Server.Features.Scheduling.GenerateSchedule;
using SENGENSystem.Server.Features.Scheduling.GetSchedule;
using SENGENSystem.Server.Features.Scheduling.SoftConstraints;
using SENGENSystem.Server.Features.Scheduling.MySchedule;
using SENGENSystem.Server.Features.UserManagement.CreateUser;
using SENGENSystem.Server.Features.UserManagement.ListDepartments;
using SENGENSystem.Server.Features.UserManagement.ListUsers;
using SENGENSystem.Server.Features.UserManagement.ResetUserPassword;
using SENGENSystem.Server.Features.UserManagement.SetUserActive;
using SENGENSystem.Server.Features.UserManagement.UpdateUser;

namespace SENGENSystem.Server
{
    public class Program
    {
        /// <summary>
        /// Names the sign-in rate-limit policy. A constant rather than a literal so the registration
        /// and the endpoint that opts into it cannot drift apart — a typo on either side would
        /// silently leave login unlimited, which is the one failure mode this must not have.
        /// </summary>
        internal const string LoginRateLimitPolicy = "auth-login";

        /// <summary>
        /// The anonymous forms that write or answer a lookup: self-registration, the public SIS,
        /// term activation, the emailed survey link, and email confirmation. None was limited, and
        /// two of them matter: the SIS sends an email to whatever address is typed, so a script
        /// could turn the school's sender into a mailer for arbitrary addresses (and get that Gmail
        /// account suspended); and the term-activation lookup answers "does this student number
        /// and surname match?", so unlimited guesses enumerate students.
        /// </summary>
        internal const string PublicFormRateLimitPolicy = "public-form";

        /// <summary>
        /// The public clearance-certificate check behind the QR code (CLR-14). Its own allowance, so
        /// a registrar's office scanning a stack of certificates never eats into the budget students
        /// on the same network need for the registration forms — and the other way round. Reference
        /// numbers carry 8 random characters, so 60 a minute is no help to anyone guessing them.
        /// </summary>
        internal const string ClearanceVerifyRateLimitPolicy = "clearance-verify";

        public static async Task Main(string[] args)
        {
            // QuestPDF is used for the Consolidated Faculty Loading Report (FR-RPT-02).
            // The Community license is free for organizations under $1M USD annual revenue;
            // above that threshold this must be changed to a purchased license type.
            QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

            // Sizing a column measures its text, and by default the first workbook reads every font
            // installed on the server to do it: 30 seconds with 500 fonts, again after each restart.
            // Carlito comes with ClosedXML and is as wide as Calibri, the font the workbooks use.
            Common.Formatting.WorkbookFonts.UseBundledOnly();

            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddControllers();
            builder.Services.AddOpenApi();

            // Swagger / Swashbuckle — interactive API surface for monitoring and testing.
            // Served dev-only below (mirrors the MapOpenApi guard). The Bearer security
            // definition adds an "Authorize" button so JWT-protected endpoints are testable.
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen(options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo
                {
                    Title = "SEN-GEN API",
                    Version = "v1",
                    Description = "SEN-GEN scheduling & enrollment system API."
                });

                // JwtBearerDefaults.AuthenticationScheme == "Bearer"
                options.AddSecurityDefinition(JwtBearerDefaults.AuthenticationScheme, new OpenApiSecurityScheme
                {
                    Name = "Authorization",
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    In = ParameterLocation.Header,
                    Description = "Paste a JWT access token (the raw token — the 'Bearer ' prefix is added automatically)."
                });

                options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(JwtBearerDefaults.AuthenticationScheme, document, null)] = new List<string>()
                });
            });

            // Without this, an unhandled exception returns a bare 500 with an *empty* body, so the
            // client has nothing to show but a generic "Something went wrong". ProblemDetails +
            // the exception handler below guarantee every failure carries a JSON body with a
            // message and a trace id the user can quote when reporting it.
            builder.Services.AddProblemDetails();

            builder.Services.AddDbContext<AppDbContext>(options =>
                options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

            // Lists travel as JSON, often over a student's mobile data. Static files are already compressed
            // at publish (MapStaticAssets), and what is already compressed is left alone. Safe over HTTPS
            // here: the session is a header, not a cookie another site could make the browser send.
            builder.Services.AddResponseCompression(options =>
            {
                options.EnableForHttps = true;
                options.MimeTypes = ["application/json", "application/problem+json"];
            });

            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
            builder.Services.AddScoped<AuditLog>();
            builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.SectionName));
            builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
            builder.Services.AddScoped<Notifier>();
            // Bulk email is queued on the caller's transaction and drained in the background, so an
            // enrollment-sized sweep no longer runs inside the request that triggered it. Single
            // interactive mail (password reset, 2FA code) still goes out inline via IEmailSender.
            builder.Services.AddScoped<EmailOutbox>();
            // NFR-11: medical certificates are encrypted before they are stored.
            builder.Services.AddSingleton<SENGENSystem.Server.Common.Files.FileProtector>();
            builder.Services.AddHostedService<OutboxDispatcher>();
            // OJT and clearance reminders (CLR-11, SH-04): an hourly sweep, each reminder sent once.
            // Off in the test host, where the suite runs the sweep itself at chosen dates.
            if (!builder.Environment.IsEnvironment("Testing"))
            {
                builder.Services.AddHostedService<SENGENSystem.Server.Common.Notifications.ReminderService>();
            }
            builder.Services.AddSingleton<SENGENSystem.Server.Features.StudentApp.StudentAppReleases>();
            builder.Services.AddSignalR();
            builder.Services.AddSingleton<ReportsBroadcaster>();
            builder.Services.AddSingleton<JwtTokenService>();
            builder.Services.AddSingleton<CspScheduler>();
            // Owlie AI (FR-HELP-01): the key stays on the server, in Owlie:ApiKey or ANTHROPIC_API_KEY.
            builder.Services.Configure<SENGENSystem.Server.Features.Owlie.OwlieOptions>(builder.Configuration.GetSection(SENGENSystem.Server.Features.Owlie.OwlieOptions.Section));
            builder.Services.AddSingleton<SENGENSystem.Server.Features.Owlie.IOwlieModel, SENGENSystem.Server.Features.Owlie.ClaudeOwlieModel>();
            builder.Services.AddSingleton<SENGENSystem.Server.Features.Owlie.OwlieQuota>();
            builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));

            var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
                ?? throw new InvalidOperationException("Missing Jwt configuration section.");
            JwtOptions.EnsureUsableKey(jwt.Key, builder.Environment.IsDevelopment());

            builder.Services
                .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = jwt.Issuer,
                        ValidAudience = jwt.Audience,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key))
                    };
                    // SignalR cannot send an Authorization header on WebSocket connects — the
                    // standard pattern is the access_token query parameter, scoped to hub paths.
                    options.Events = new JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            var accessToken = context.Request.Query["access_token"];
                            if (!string.IsNullOrEmpty(accessToken)
                                && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                            {
                                context.Token = accessToken;
                            }
                            return Task.CompletedTask;
                        }
                    };
                });
            // A School Admin oversees the whole system: this hands their principal every role
            // claim so every RequireRole endpoint accepts them (FR-AUTH-08).
            builder.Services.AddSingleton<Microsoft.AspNetCore.Authentication.IClaimsTransformation, SchoolAdminClaimsTransformation>();
            builder.Services.AddAuthorization();
            builder.Services.AddSingleton<SENGENSystem.Server.Common.Auth.RoleAccess>();
            builder.Services.AddScoped<SENGENSystem.Server.Features.Ojt.OjtScope>();

            // Brute-force defence, part one: cap sign-in attempts per source address. This is the
            // half that stops one attacker working through many accounts; LoginThrottle is the half
            // that stops many sources working on one account. Before either existed, failed logins
            // were audited in detail and otherwise unimpeded.
            //
            // Partitioned by IP rather than by email so an attacker cannot sidestep it by varying
            // the address they claim — the whole point is to limit the attempts, not the targets.
            // Uptime monitoring and container liveness/readiness probes had nothing to call: the
            // only way to know the app was up was to request a real page, and the only way to know
            // the database was reachable was to wait for a user to hit an error. The DB check is the
            // part that matters — the process answering while its database is gone is precisely the
            // state a probe exists to catch.
            builder.Services.AddHealthChecks()
                .AddDbContextCheck<AppDbContext>("database");

            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.AddPolicy(LoginRateLimitPolicy, context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        // A shared campus NAT would otherwise share one budget; 20 a minute is well
                        // clear of a lab full of students signing in at once and nowhere near what
                        // guessing needs.
                        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 20,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0
                        }));
                // Looser than sign-in on purpose: on registration day a computer lab behind one
                // campus address can file many SISes in the same minute, and refusing a real
                // enrollee costs far more than the margin gives an attacker. 30 a minute still caps
                // a script at a few dozen emails, not thousands.
                options.AddPolicy(PublicFormRateLimitPolicy, context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 30,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0
                        }));
                options.AddPolicy(ClearanceVerifyRateLimitPolicy, context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 60,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0
                        }));
            });

            var app = builder.Build();

            await DbInitializer.InitializeAsync(app.Services);

            // Global safety net: turn any unhandled exception into a JSON ProblemDetails response
            // instead of an empty-bodied 500. Registered first so it wraps the whole pipeline.
            app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
            {
                var feature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>();
                var ex = feature?.Error;
                var traceId = context.TraceIdentifier;

                // Not a fault of the server: a value that is missing or unreadable, or an upload over
                // the limit. It carries its own status, and calling it a 500 sends staff looking for a bug.
                if (ex is BadHttpRequestException bad)
                {
                    context.Response.StatusCode = bad.StatusCode;
                    var reason = bad.StatusCode == StatusCodes.Status413PayloadTooLarge
                        ? "The file is too large to upload."
                        : "The request is missing something or could not be read. Check the form and try again.";
                    await context.Response.WriteAsJsonAsync(new { title = reason, status = bad.StatusCode, reference = traceId, message = reason });
                    return;
                }

                var logger = context.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("UnhandledException");
                logger.LogError(ex, "Unhandled exception on {Path} [trace {TraceId}]",
                    feature?.Path, traceId);

                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "application/problem+json";

                // The exception itself stays in the server log: its message can name tables, file
                // paths, or query text, which is not something to hand to a browser. The trace id
                // is the lead staff quote when reporting it — it finds the full stack trace above.
                const string Detail = "Something went wrong on the server. Quote the reference below when reporting this.";
                await context.Response.WriteAsJsonAsync(new
                {
                    title = "The server hit an unexpected error.",
                    detail = Detail,
                    status = StatusCodes.Status500InternalServerError,
                    reference = traceId,
                    message = Detail
                });
            }));

            app.UseResponseCompression();
            app.UseDefaultFiles();
            app.MapStaticAssets();


            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();

                app.UseSwagger();
                app.UseSwaggerUI(options =>
                {
                    options.SwaggerEndpoint("/swagger/v1/swagger.json", "SEN-GEN API v1");
                    options.DocumentTitle = "SEN-GEN API";
                });
            }

            app.UseHttpsRedirection();
            // Before authentication, so even an anonymous or rejected request carries the headers.
            app.UseSecurityHeaders();
            // Outside the rate limiter so a 429 is logged too; the user name is read after the
            // request has run, by which point authentication further in has populated it.
            app.UseRequestLogging();
            app.UseRateLimiter();

            app.UseAuthentication();
            // After authentication (it needs the user) and before authorization and the endpoints:
            // a must-change-password account reaches only what the first-login screen needs.
            app.UsePasswordChangeGate();
            // Functions an admin turned on or off for a role (the Role access page).
            app.UseRoleAccess();
            // Faculty members the Academic Head made OJT Coordinators, for their own programs' students.
            app.UseOjtCoordinators();
            app.UseAuthorization();

            app.MapControllers();

            /* Two probes, because liveness and readiness answer different questions and conflating
               them causes restart loops. `/health/live` says the process is running and should be
               left alone; it deliberately runs **no** checks, since a database outage is not a
               reason to kill and restart the app. `/health` (readiness) includes the database, so an
               orchestrator stops routing traffic here while the DB is unreachable but does not
               recycle the container over it.

               Anonymous by design: a probe that needs a bearer token is a probe that cannot run
               before the app is ready. Neither endpoint reveals more than up/down and the check
               names. */
            app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
                .AllowAnonymous();
            app.MapHealthChecks("/health").AllowAnonymous();
            app.MapVersion();

            // Feature slices (Vertical Slice Architecture)
            app.MapRegister();
            app.MapLogin();
            app.MapTwoFactor();
            app.MapMe();
            app.MapForgotPassword();

            // The installable student app: its releases and downloads
            app.MapStudentApp();

            // What the signed-out landing page shows live: term, open gates, requirement catalog
            app.MapPublicEnrollment();

            // Profile slice (self-service account editing)
            app.MapUpdateProfile();
            app.MapProfileAvatar();
            app.MapChangePassword();
            app.MapChangeEmail();
            app.MapProfileTwoFactor();

            // Scheduling slice (FR-SCHED, FR-FAC)
            app.MapGenerateSchedule();
            app.MapGetSchedule();
            app.MapSoftConstraints();
            app.MapFinalizeSchedule();
            app.MapScheduleBoard();
            app.MapMySchedule();

            // Publishing slice — Registrar publishes finalized schedules (FR-PUB)
            app.MapPublishSchedule();
            app.MapGetPublishedSchedule();

            // Registration slice — digital SIS + term activation (FR-SIS, FR-DOC, FR-NOTIF)
            app.MapRegisterStudent();
            app.MapLookupTermActivation();
            app.MapRequestTermActivation();
            app.MapListTermActivations();
            app.MapValidateTermActivation();
            app.MapBulkApproveTermActivations();
            app.MapTermActivationControl();
            app.MapListRegistrations();
            app.MapGetRegistration();
            app.MapUpdateRegistration();
            app.MapShiftProgram();
            app.MapBulkConfirm();
            app.MapMyRegistration();
            app.MapLinkAccount();
            // Admission Officer records the external student number against a registration (FR-SIS)
            app.MapAssignStudentNumber();
            // FR-EVAL: the credit ruling that decides a transferee's subjects and year level — the
            // gate their enlistment waits on.
            app.MapTransfereeEvaluation();
            // FR-ENL-01/06: the record of what a student has already taken and how it ended — what
            // prerequisite enforcement, repeat subjects, and the year-level ladder are answered from.
            app.MapAcademicRecords();
            // FR-RPT-05: printable curriculum prospectus, evaluation sheet, and certificate of
            // registration — the staff copies and the student's own.
            app.MapProspectus();

            // Documents slice — Admission Officer checklist board + reminder emails (FR-DOC)
            app.MapDocumentChecklist();
            app.MapDocumentReminders();
            app.MapRequirements();
            app.MapChecklistTransfer();

            // Pre-enrollment slice — .xlsx ETL import + Admission Officer pre-authorization (FR-PRE)
            app.MapPreEnrollmentImport();
            app.MapPreAuthorization();

            // Enlistment slice — student slot selection + Registrar approvals (FR-ENL)
            app.MapBrowseSections();
            app.MapRecommendedSubjects();
            app.MapRequestSlot();
            app.MapMyEnlistment();
            app.MapEnlistmentApprovals();
            app.MapUnitOverloads();
            app.MapSeatCounts();

            // Enrollment cycle slice — the active term's stage banner; Registrar advances it
            app.MapEnrollmentStage();

            // Academic setup slice — School Admin manages school years, semesters, buildings, rooms
            app.MapSchoolYears();
            app.MapSemesters();
            app.MapBuildings();
            app.MapRooms();
            app.MapClassSections();

            // Curriculum slice — Academic Head manages program curricula and their subjects (FR-SCHED-04)
            app.MapCurricula();
            app.MapSubjects();

            // Faculty load slice — Academic Head allocates subjects to faculty (FR-FAC-01)
            // and records preferred teaching windows for the engine (FR-SCHED-03)
            app.MapFacultyLoad();
            app.MapFacultyPreferences();

            // System parameters slice — School Admin tunes the scheduling engine's institutional
            // inputs: allowable time slots, unit-load ceilings, section seat cap (FR-SCHED-05)
            app.MapSystemParameters();

            // User management slice — School Admin account CRUD (FR-AUTH-07)
            app.MapListUsers();
            app.MapCreateUser();
            app.MapUpdateUser();
            app.MapListDepartments();
            app.MapSetUserActive();
            app.MapResetUserPassword();
            SENGENSystem.Server.Features.RoleAccess.RoleAccessEndpoints.MapRoleAccess(app);

            // Dashboard slice — live semester-scoped metrics + scheduling transparency (FR-DASH)
            app.MapDashboardMetrics();
            app.MapSchedulingTransparency();

            // Analytics slice — institution-wide classroom usage analysis (FR-DASH-02)
            app.MapRoomUtilizationAnalysis();
            app.MapRoomUtilizationExcel();

            // Reports slice — semester-scoped, exportable reports (FR-RPT) + live push channel
            app.MapReports();
            app.MapFacultyLoadingReports();
            app.MapRoomGridSchedule();
            app.MapSemesterExport();
            app.MapSystemParametersExport();
            app.MapHub<ReportsHub>("/hubs/reports");

            // Notifications slice — the signed-in user's in-app bell notices (FR-NOTIF)
            app.MapNotifications();
            // Operational visibility over the email outbox — which notices went out, which
            // failed permanently, and a way to requeue them after a mail outage.
            app.MapEmailOutbox();

            // Sidebar badge counts — role-scoped outstanding-work numbers for the nav
            app.MapNavBadges();

            // ISO/IEC 25010 rating survey — public token-gated taker + Super Admin dispatch/results
            app.MapSurvey();
            app.MapSurveyAdmin();

            // Bug reports and feedback — any user reports; admins triage and the reporter is told
            app.MapFeedback();
            app.MapFeedbackAdmin();

            // OJT Monitoring subsystem — the OJT student's resume, agency, MOA status, digital DTR and
            // journal; the Academic Head's hours, MOA, reviews, completion and terminations (OJT-*)
            app.MapOjtStudent();
            app.MapOjtAdmin();
            app.MapOjtCoordinators();
            app.MapOjtQuickNotes();
            app.MapOjtAgencyMoa();
            app.MapSubsystemCards();
            app.MapFileBackups();
            SENGENSystem.Server.Features.Owlie.OwlieEndpoints.MapOwlie(app);

            // Student Clearance subsystem — request, approval, ordered signing through each office's
            // digital queue, holds and deficiencies, Fully Cleared, certificate and its QR check (CLR-*)
            app.MapClearanceStudent();
            app.MapClearanceHolds();
            app.MapClearanceStaff();
            app.MapClearanceSetup();
            app.MapClearanceOverview();
            app.MapClearanceProgress();
            app.MapClearanceDeficiencyImport();

            // Audit trail slice (FR-AUD)
            app.MapGetAuditTrail();

            app.MapFallbackToFile("/index.html");

            app.Logger.LogInformation("SEN-GEN {Version} (build {Build})", AppVersion.Number, AppVersion.Build ?? "unknown");
            await app.RunAsync();
        }
    }
}
