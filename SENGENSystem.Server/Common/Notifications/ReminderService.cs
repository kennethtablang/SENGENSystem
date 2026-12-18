using Microsoft.Extensions.Options;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Features.Clearance;
using SENGENSystem.Server.Features.Ojt;

namespace SENGENSystem.Server.Common.Notifications
{
    /// <summary>Runs the OJT and clearance reminder sweeps and the backup of uploaded files once an hour (and shortly after start).</summary>
    public sealed class ReminderService(IServiceProvider services, ILogger<ReminderService> logger) : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                while (true)
                {
                    await RunAsync("Clearance", ClearanceReminders.SweepAsync, stoppingToken);
                    await RunAsync("OJT", OjtReminders.SweepAsync, stoppingToken);
                    await RunAsync("File backup", Features.FileBackups.FileBackupSchedule.SweepAsync, stoppingToken);
                    await Task.Delay(Interval, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Shutting down.
            }
        }

        /// <summary>Each sweep gets its own scope, so one that fails never stops the other or the next hour's.</summary>
        private async Task RunAsync(string name,
            Func<AppDbContext, EmailOutbox, Notifier, string, DateOnly, CancellationToken, Task<int>> sweep, CancellationToken ct)
        {
            try
            {
                await using var scope = services.CreateAsyncScope();
                var get = scope.ServiceProvider;
                var queued = await sweep(get.GetRequiredService<AppDbContext>(), get.GetRequiredService<EmailOutbox>(),
                    get.GetRequiredService<Notifier>(), get.GetRequiredService<IOptions<EmailOptions>>().Value.ClientBaseUrl,
                    InstitutionClock.Today, ct);
                if (queued > 0) logger.LogInformation("{Name} reminders queued: {Count}", name, queued);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogError(ex, "{Name} reminder sweep failed; retrying next interval.", name);
            }
        }
    }
}
