using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Reports.Live
{
    /// <summary>
    /// SignalR hub behind the live pages. Clients only listen: the server pushes a lightweight
    /// "reportsChanged" signal and the page refetches whatever it is showing.
    /// <para>
    /// Staff join one group and hear about every area. A student hears only about their own notices: when
    /// every student's page refetched on every seat request, the requests grew with the square of the
    /// number of students online.
    /// </para>
    /// </summary>
    [Authorize]
    public sealed class ReportsHub : Hub
    {
        internal const string StaffGroup = "staff";

        public override async Task OnConnectedAsync()
        {
            if (Context.User is { } user && Common.Auth.RoleAccess.RoleOf(user) is { } role && role != UserRole.Student)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, StaffGroup);
            }
            await base.OnConnectedAsync();
        }
    }

    /// <summary>
    /// Fire-and-forget announcer injected into mutation endpoints. Deliberately never throws
    /// and never blocks the request: real-time refresh is best-effort sugar on top of the
    /// committed change.
    /// <para>
    /// Announcements of the same thing within <see cref="Window"/> go out as one. Every notice and audit
    /// entry announces itself, so a bulk action would otherwise send one message per student.
    /// </para>
    /// </summary>
    public sealed class ReportsBroadcaster
    {
        internal static readonly TimeSpan Window = TimeSpan.FromMilliseconds(500);

        private readonly IHubContext<ReportsHub> _hub;
        private readonly ILogger<ReportsBroadcaster> _logger;
        private readonly ConcurrentDictionary<(string Area, Guid? UserId), byte> _waiting = new();

        public ReportsBroadcaster(IHubContext<ReportsHub> hub, ILogger<ReportsBroadcaster> logger)
        {
            _hub = hub;
            _logger = logger;
        }

        /// <summary>Tells every staff page that data feeding the given area changed (e.g. "enlistment").</summary>
        public void Announce(string area) => Queue(area, null);

        /// <summary>Tells one account's open pages that something of theirs changed (e.g. "notifications").</summary>
        public void AnnounceTo(Guid userId, string area) => Queue(area, userId);

        private void Queue(string area, Guid? userId)
        {
            if (_waiting.TryAdd((area, userId), 0)) _ = SendAsync(area, userId);
        }

        private async Task SendAsync(string area, Guid? userId)
        {
            try
            {
                await Task.Delay(Window);
                // Before sending, so a change made from here on gets a message of its own.
                _waiting.TryRemove((area, userId), out _);
                var audience = userId is { } id ? _hub.Clients.User(id.ToString()) : _hub.Clients.Group(ReportsHub.StaffGroup);
                await audience.SendAsync("reportsChanged", new { area, atUtc = DateTime.UtcNow.ToString("o") });
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Reports broadcast for {Area} failed.", area);
            }
        }
    }
}
