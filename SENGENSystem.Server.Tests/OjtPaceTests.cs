using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Ojt;

namespace SENGENSystem.Server.Tests
{
    /// <summary>The estimated OJT finish at the student's recent pace, and the flag when it falls after the term.</summary>
    public class OjtPaceTests
    {
        private static readonly DateOnly Start = new(2027, 1, 4); // a Monday
        private static readonly DateOnly Friday = new(2027, 1, 15);

        /// <summary>An OJT under way since <see cref="Start"/>, with these hours approved on each working day before Friday the 15th.</summary>
        private static (StudentOjt Ojt, OjtPlacement Live) Under(int hoursADay)
        {
            var live = new OjtPlacement { Status = PlacementStatus.Ready, StartDate = Start };
            for (var d = Start; d < Friday; d = d.AddDays(1))
            {
                if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
                var timeIn = d.ToDateTime(new TimeOnly(0, 0), DateTimeKind.Utc);
                live.DutyDays.Add(new DutyDay
                {
                    WorkDate = d, Status = DutyDayStatus.Approved, ApprovedMinutes = hoursADay * 60,
                    Punches = [new DtrPunch { TimeInUtc = timeIn, TimeOutUtc = timeIn.AddHours(hoursADay) }]
                });
            }
            var ojt = new StudentOjt { RequiredHours = 320, Status = OjtStatus.InProgress };
            ojt.Placements.Add(live);
            return (ojt, live);
        }

        [Fact]
        public void Nine_days_at_eight_hours_finish_31_working_days_later()
        {
            var (ojt, live) = Under(8);
            var pace = OjtCommon.Pace(ojt, live, 8, Friday, new DateOnly(2027, 3, 31))!;
            Assert.Equal((8.0, 9, 248.0), (pace.HoursPerWorkingDay, pace.WindowWorkingDays, pace.HoursToGo));
            Assert.Equal("2027-02-26", pace.EstimatedFinish); // weekends skipped
            Assert.False(pace.AfterTermEnd);
            Assert.Empty(OjtCommon.Flags(ojt, live, OjtCommon.Hours(ojt, 8), 8, Friday, new DateOnly(2027, 3, 31)));
        }

        [Fact]
        public void A_slow_pace_is_flagged_even_when_full_days_would_still_make_it()
        {
            var (ojt, live) = Under(4);
            var termEnd = new DateOnly(2027, 3, 31);
            var pace = OjtCommon.Pace(ojt, live, 8, Friday, termEnd)!;
            Assert.True(pace.AfterTermEnd);
            var flags = OjtCommon.Flags(ojt, live, OjtCommon.Hours(ojt, 8), 8, Friday, termEnd);
            Assert.Equal(["At this pace, finishes after the term"], flags);
        }

        [Fact]
        public void When_the_days_left_cannot_hold_the_hours_only_that_flag_shows()
        {
            var (ojt, live) = Under(4);
            var flags = OjtCommon.Flags(ojt, live, OjtCommon.Hours(ojt, 8), 8, Friday, new DateOnly(2027, 2, 5));
            Assert.Equal(["Too few days left in the term to finish"], flags);
        }

        [Fact]
        public void Days_not_yet_approved_count_toward_the_pace_and_today_counts_once_worked()
        {
            var (ojt, live) = Under(8);
            var at = Friday.ToDateTime(new TimeOnly(1, 0), DateTimeKind.Utc);
            live.DutyDays.Add(new DutyDay { WorkDate = Friday, Status = DutyDayStatus.Open, Punches = [new DtrPunch { TimeInUtc = at, TimeOutUtc = at.AddHours(8) }] });
            var pace = OjtCommon.Pace(ojt, live, 8, Friday, null)!;
            Assert.Equal((8.0, 10, 240.0, "2027-02-26"), (pace.HoursPerWorkingDay, pace.WindowWorkingDays, pace.HoursToGo, pace.EstimatedFinish));
        }

        [Fact]
        public void No_estimate_in_the_first_week_or_before_the_start()
        {
            var (ojt, live) = Under(8);
            Assert.Null(OjtCommon.Pace(ojt, live, 8, Start.AddDays(3), null)); // four working days in
            live.StartDate = Friday.AddDays(3);
            Assert.Null(OjtCommon.Pace(ojt, live, 8, Friday, null));
        }

        [Fact]
        public void Hours_already_logged_finish_today()
        {
            var (ojt, live) = Under(8);
            ojt.RequiredHours = 60;
            var pace = OjtCommon.Pace(ojt, live, 8, Friday, null)!;
            Assert.Equal((0.0, "2027-01-15"), (pace.HoursToGo, pace.EstimatedFinish));
        }
    }
}
