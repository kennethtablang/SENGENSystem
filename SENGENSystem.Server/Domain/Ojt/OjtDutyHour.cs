namespace SENGENSystem.Server.Domain
{
    /// <summary>
    /// One weekday of a placement's agreed duty schedule (INT-03). An end at or before the start
    /// means the shift runs past midnight into the next day.
    /// </summary>
    public class OjtDutyHour
    {
        private const int Midnight = 24 * 60;

        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid PlacementId { get; set; }

        public OjtPlacement? Placement { get; set; }

        public DayOfWeek Day { get; set; }

        /// <summary>Minutes from midnight, like <see cref="TimeSlot.StartMinutes"/>.</summary>
        public int StartMinutes { get; set; }

        public int EndMinutes { get; set; }

        public bool EndsNextDay => EndMinutes <= StartMinutes;

        public int LengthMinutes => EndMinutes - StartMinutes + (EndsNextDay ? Midnight : 0);

        /// <summary>True when the weekly duty and a weekly class meeting share any time.</summary>
        public bool OverlapsWith(TimeSlot meeting)
        {
            if (meeting.Day == Day && StartMinutes < meeting.EndMinutes
                && meeting.StartMinutes < (EndsNextDay ? Midnight : EndMinutes))
            {
                return true;
            }
            return EndsNextDay && meeting.Day == (DayOfWeek)(((int)Day + 1) % 7) && meeting.StartMinutes < EndMinutes;
        }
    }
}
