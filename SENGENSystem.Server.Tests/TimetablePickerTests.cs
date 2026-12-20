using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Enlistment.Recommended;

namespace SENGENSystem.Server.Tests
{
    /// <summary>The set of classes proposed to a student must be one they can attend, and the fullest there is.</summary>
    public class TimetablePickerTests
    {
        private static TimeSlot At(DayOfWeek day, int from, int to) => new() { Day = day, StartMinutes = from * 60, EndMinutes = to * 60 };

        private static ClassChoice Class(TimeSlot at, bool preferred = false) => new(Guid.NewGuid(), preferred, [at]);

        private static WantedSubject Subject(int units, bool carried, params ClassChoice[] choices) => new(Guid.NewGuid(), units, carried, choices);

        [Fact]
        public void It_gives_up_a_first_choice_when_that_lets_every_subject_fit()
        {
            // Taking the best class of the first subject would leave the second with nowhere to go.
            var early = Class(At(DayOfWeek.Monday, 8, 10), preferred: true);
            var late = Class(At(DayOfWeek.Tuesday, 8, 10));
            var flexible = Subject(3, false, early, late);
            var fixedTime = Subject(3, false, Class(At(DayOfWeek.Monday, 9, 11)));

            var picked = TimetablePicker.Pick([flexible, fixedTime], [], null);

            Assert.Equal(2, picked.Count);
            Assert.Equal(late.SectionId, picked[flexible.SubjectId]);
        }

        [Fact]
        public void A_carried_subject_wins_when_only_one_of_two_can_be_taken()
        {
            var current = Subject(3, false, Class(At(DayOfWeek.Monday, 8, 10), preferred: true));
            var carried = Subject(3, true, Class(At(DayOfWeek.Monday, 9, 11)));

            Assert.Equal([carried.SubjectId], TimetablePicker.Pick([current, carried], [], null).Keys);
        }

        [Fact]
        public void It_keeps_clear_of_held_classes_and_prefers_the_students_block()
        {
            var clash = Class(At(DayOfWeek.Monday, 8, 10), preferred: true);
            var other = Class(At(DayOfWeek.Wednesday, 8, 10));
            var block = Class(At(DayOfWeek.Friday, 8, 10), preferred: true);
            var subject = Subject(3, false, clash, other, block);

            Assert.Equal(block.SectionId, TimetablePicker.Pick([subject], [At(DayOfWeek.Monday, 9, 12)], null)[subject.SubjectId]);
        }

        [Fact]
        public void It_stays_within_the_unit_limit()
        {
            var subjects = Enumerable.Range(0, 4).Select(i => Subject(3, false, Class(At((DayOfWeek)(i + 1), 8, 10)))).ToList();

            Assert.Equal(2, TimetablePicker.Pick(subjects, [], 8).Count);
            Assert.Empty(TimetablePicker.Pick(subjects, [], 0));
        }

        [Fact]
        public void Many_subjects_at_the_same_few_times_still_get_an_answer_quickly()
        {
            // Nothing like this is ever offered; it only shows that the search cannot hold up the page.
            var subjects = Enumerable.Range(0, 25)
                .Select(i => Subject(3, i % 5 == 0, [.. Enumerable.Range(0, 8).Select(k => Class(At((DayOfWeek)(1 + (i + k) % 5), 7 + k, 9 + k)))]))
                .ToList();

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var picked = TimetablePicker.Pick(subjects, [], null);

            Assert.True(picked.Count >= 15, $"{picked.Count} subjects");
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), clock.Elapsed.ToString());
        }
    }
}
