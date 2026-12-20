using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Claims;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Reports.Live;

namespace SENGENSystem.Server.Tests
{
    /// <summary>
    /// Live updates have to stay cheap on the busiest day: staff hear about every change, a student only about
    /// their own, and a burst of changes is one message.
    /// </summary>
    public class LiveUpdateTests
    {
        /// <summary>Waits for the messages expected, however busy the machine is, then a little longer for any extra.</summary>
        private static async Task ArriveAsync(FakeHub hub, int expected)
        {
            var until = DateTime.UtcNow.AddSeconds(30);
            while (hub.Sent.Count < expected && DateTime.UtcNow < until) await Task.Delay(50);
            await Task.Delay(ReportsBroadcaster.Window * 2);
        }

        [Fact]
        public async Task A_burst_of_the_same_change_is_one_message_to_staff()
        {
            var hub = new FakeHub();
            var broadcaster = new ReportsBroadcaster(hub, NullLogger<ReportsBroadcaster>.Instance);

            for (var i = 0; i < 500; i++) broadcaster.Announce("enlistment");
            broadcaster.Announce("audit");
            await ArriveAsync(hub, 2);

            Assert.Equal(["group:staff audit", "group:staff enlistment"], hub.Sent.Order());
        }

        [Fact]
        public async Task A_change_after_the_message_went_out_gets_its_own()
        {
            var hub = new FakeHub();
            var broadcaster = new ReportsBroadcaster(hub, NullLogger<ReportsBroadcaster>.Instance);

            broadcaster.Announce("enlistment");
            await ArriveAsync(hub, 1);
            broadcaster.Announce("enlistment");
            await ArriveAsync(hub, 2);

            Assert.Equal(2, hub.Sent.Count);
        }

        [Fact]
        public async Task A_notice_reaches_only_the_person_it_is_for()
        {
            var hub = new FakeHub();
            var broadcaster = new ReportsBroadcaster(hub, NullLogger<ReportsBroadcaster>.Instance);
            var (ana, ben) = (Guid.NewGuid(), Guid.NewGuid());

            broadcaster.AnnounceTo(ana, "notifications");
            broadcaster.AnnounceTo(ana, "notifications");
            broadcaster.AnnounceTo(ben, "notifications");
            await ArriveAsync(hub, 2);

            Assert.Equal(new[] { $"user:{ana} notifications", $"user:{ben} notifications" }.Order(), hub.Sent.Order());
        }

        [Theory]
        [InlineData(UserRole.Student, false)]
        [InlineData(UserRole.Registrar, true)]
        [InlineData(UserRole.FacultyMember, true)]
        [InlineData(UserRole.SuperAdmin, true)]
        public async Task Only_staff_join_the_group_that_hears_every_change(UserRole role, bool joins)
        {
            var groups = new FakeGroups();
            using var hub = new ReportsHub { Context = new FakeCaller(role), Groups = groups };

            await hub.OnConnectedAsync();

            Assert.Equal(joins ? [ReportsHub.StaffGroup] : [], groups.Joined);
        }

        [Fact]
        public void A_workbook_is_sized_without_reading_the_installed_fonts()
        {
            Assert.True(Server.Common.Formatting.WorkbookFonts.UseBundledOnly());
            var watch = Stopwatch.StartNew();
            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("Students");
            sheet.Cell(1, 1).Value = "A";
            sheet.Cell(1, 2).Value = "A student with quite a long name";
            sheet.Cell(1, 2).Style.Font.Bold = true;
            sheet.Columns().AdjustToContents();

            Assert.True(sheet.Column(2).Width > sheet.Column(1).Width + 10, $"{sheet.Column(1).Width} / {sheet.Column(2).Width}");
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), watch.Elapsed.ToString());
        }

        private sealed class FakeHub : IHubContext<ReportsHub>, IHubClients
        {
            public ConcurrentBag<string> Sent { get; } = [];
            IHubClients IHubContext<ReportsHub>.Clients => this;
            IGroupManager IHubContext<ReportsHub>.Groups => new FakeGroups();
            private Proxy To(string name) => new(name, Sent);
            public IClientProxy All => To("all");
            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => To("all");
            public IClientProxy Client(string connectionId) => To("client:" + connectionId);
            public IClientProxy Clients(IReadOnlyList<string> connectionIds) => To("clients");
            public IClientProxy Group(string groupName) => To("group:" + groupName);
            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => To("group:" + groupName);
            public IClientProxy Groups(IReadOnlyList<string> groupNames) => To("groups");
            public IClientProxy User(string userId) => To("user:" + userId);
            public IClientProxy Users(IReadOnlyList<string> userIds) => To("users");
        }

        private sealed class Proxy(string name, ConcurrentBag<string> sent) : IClientProxy
        {
            public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
            {
                var area = args[0]!.GetType().GetProperty("area")!.GetValue(args[0]);
                sent.Add($"{name} {area}");
                return Task.CompletedTask;
            }
        }

        private sealed class FakeGroups : IGroupManager
        {
            public List<string> Joined { get; } = [];
            public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
            {
                Joined.Add(groupName);
                return Task.CompletedTask;
            }
            public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }

        private sealed class FakeCaller(UserRole role) : HubCallerContext
        {
            public override string ConnectionId => "one";
            public override string? UserIdentifier => null;
            // As a token carries it: an issuer of its own, unlike the roles an admin gets after sign-in.
            public override ClaimsPrincipal? User { get; } = new(new ClaimsIdentity(
                [new Claim(ClaimTypes.Role, role.ToString(), ClaimValueTypes.String, "SENGEN")], "Bearer"));
            public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
            public override IFeatureCollection Features { get; } = new FeatureCollection();
            public override CancellationToken ConnectionAborted => default;
            public override void Abort() { }
        }
    }
}
