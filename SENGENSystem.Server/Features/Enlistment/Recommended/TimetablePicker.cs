using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Enlistment.Recommended
{
    /// <summary>A class that could be picked for a subject. <paramref name="Preferred"/>: it is in the student's block.</summary>
    internal sealed record ClassChoice(Guid SectionId, bool Preferred, IReadOnlyList<TimeSlot> Meetings);

    /// <param name="Carried">From an earlier year, or being taken again: it goes first when not everything fits.</param>
    /// <param name="Choices">Best first.</param>
    internal sealed record WantedSubject(Guid SubjectId, int Units, bool Carried, IReadOnlyList<ClassChoice> Choices);

    /// <summary>
    /// Picks one class for each subject so that no two meet at the same time (FR-ENL-24). A regular student's
    /// block already fits together. An irregular student takes subjects of different years, whose blocks were
    /// never timetabled against each other, so the first class of each subject is often not a set they can attend.
    /// </summary>
    internal static class TimetablePicker
    {
        // A student has about ten subjects with a few classes each, which is finished far below this. The limit
        // keeps an unusual term from holding the page: the best set found so far is used.
        private const int MaxSteps = 50_000;

        /// <summary>
        /// Subject → class. The most subjects win; then carried subjects; then classes in the student's block.
        /// </summary>
        /// <param name="held">Meetings of the classes the student already has.</param>
        /// <param name="unitsLeft">What is left of the unit ceiling, or null when there is none.</param>
        public static IReadOnlyDictionary<Guid, Guid> Pick(
            IReadOnlyList<WantedSubject> subjects, IReadOnlyList<TimeSlot> held, int? unitsLeft)
        {
            // Carried first and fewest choices next, so a good answer is found early and the rest is cut short.
            var order = subjects
                .Select(s => s with { Choices = s.Choices.Where(c => !Clashes(c.Meetings, held)).ToList() })
                .Where(s => s.Choices.Count > 0)
                .OrderByDescending(s => s.Carried).ThenBy(s => s.Choices.Count)
                .ToList();
            // The most that the subjects from each position on could still add.
            var most = new int[order.Count + 1];
            for (var i = order.Count - 1; i >= 0; i--)
            {
                most[i] = most[i + 1] + Worth(order[i], order[i].Choices.Any(c => c.Preferred));
            }

            var best = new Dictionary<Guid, Guid>();
            var bestWorth = 0;
            var steps = 0;
            var current = new Stack<(Guid Subject, ClassChoice Choice)>();

            void Visit(int index, int worth, int units)
            {
                if (worth > bestWorth)
                {
                    bestWorth = worth;
                    best = current.ToDictionary(c => c.Subject, c => c.Choice.SectionId);
                }
                if (index == order.Count || worth + most[index] <= bestWorth || ++steps > MaxSteps) return;

                var subject = order[index];
                if (unitsLeft is null || units + subject.Units <= unitsLeft)
                {
                    foreach (var choice in subject.Choices)
                    {
                        if (current.Any(c => Clashes(c.Choice.Meetings, choice.Meetings))) continue;
                        current.Push((subject.SubjectId, choice));
                        Visit(index + 1, worth + Worth(subject, choice.Preferred), units + subject.Units);
                        current.Pop();
                    }
                }
                Visit(index + 1, worth, units);
            }

            Visit(0, 0, 0);
            return best;
        }

        public static bool Clashes(IEnumerable<TimeSlot> a, IReadOnlyCollection<TimeSlot> b) => a.Any(x => b.Any(x.OverlapsWith));

        private static int Worth(WantedSubject subject, bool preferred) =>
            10_000 + (subject.Carried ? 100 : 0) + (preferred ? 1 : 0);
    }
}
