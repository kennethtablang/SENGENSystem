using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests
{
    public class OjtDutyHourTests
    {
        private static OjtDutyHour Duty(DayOfWeek day, int from, int to) => new() { Day = day, StartMinutes = from * 60, EndMinutes = to * 60 };

        private static TimeSlot Class(DayOfWeek day, int from, int to) => new() { Day = day, StartMinutes = from * 60, EndMinutes = to * 60 };

        [Theory]
        [InlineData(DayOfWeek.Monday, 10, 12, true)]
        [InlineData(DayOfWeek.Monday, 7, 9, true)]
        [InlineData(DayOfWeek.Monday, 6, 8, false)] // ends as the duty starts
        [InlineData(DayOfWeek.Monday, 17, 19, false)] // starts as the duty ends
        [InlineData(DayOfWeek.Tuesday, 10, 12, false)]
        public void A_day_duty_overlaps_only_classes_inside_it(DayOfWeek day, int from, int to, bool expected) =>
            Assert.Equal(expected, Duty(DayOfWeek.Monday, 8, 17).OverlapsWith(Class(day, from, to)));

        [Theory]
        [InlineData(DayOfWeek.Saturday, 20, 23, true)]
        [InlineData(DayOfWeek.Sunday, 5, 8, true)]
        [InlineData(DayOfWeek.Sunday, 7, 9, false)]
        [InlineData(DayOfWeek.Saturday, 5, 8, false)]
        public void A_night_duty_also_covers_the_next_morning(DayOfWeek day, int from, int to, bool expected)
        {
            var night = Duty(DayOfWeek.Saturday, 22, 6);
            Assert.Equal(8 * 60, night.LengthMinutes);
            Assert.Equal(expected, night.OverlapsWith(Class(day, from, to)));
        }
    }
}
