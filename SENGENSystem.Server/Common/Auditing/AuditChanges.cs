using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Common.Auditing
{
    /// <summary>
    /// Writes the old and new values onto the OJT and clearance audit entries being saved (SH-05).
    /// They are read from the very record each entry names, at the moment it is saved, so an action
    /// cannot forget them or state something other than what was stored.
    /// </summary>
    public static class AuditChanges
    {
        public const int MaxLength = 1000;

        private const int MaxValueLength = 160;

        private static readonly HashSet<Type> Covered =
        [
            typeof(OjtRequirement), typeof(OjtPaperDetails), typeof(StudentOjt), typeof(OjtPlacement), typeof(DutyDay), typeof(DtrPunch),
            typeof(Clearance), typeof(ClearanceItem), typeof(ClearanceOffice), typeof(ClearancePeriod), typeof(ClearanceSignatory),
            typeof(ClearanceCertificate), typeof(ClearanceType), typeof(Deficiency)
        ];

        // A journal is the student's own writing, and the MOA wording runs to pages: neither belongs in the log.
        private static readonly HashSet<string> Skipped =
            [nameof(DutyDay.Activities), nameof(DutyDay.Reflection), nameof(OjtPlacement.MoaTemplateText)];

        public static void Fill(ChangeTracker tracker)
        {
            var all = tracker.Entries().ToList();
            var audits = all.Where(e => e.State == EntityState.Added).Select(e => e.Entity).OfType<AuditEntry>()
                .Where(a => a.EntityId is not null).ToList();
            if (audits.Count == 0) return;

            var changed = all.Where(e => Covered.Contains(e.Metadata.ClrType)
                    && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                .ToLookup(e => Convert.ToString(e.Property("Id").CurrentValue, CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase);
            foreach (var audit in audits)
            {
                if (changed[audit.EntityId].FirstOrDefault() is not { } entry) continue;
                var fields = entry.Properties.Where(p => IsShown(p) && (entry.State != EntityState.Modified || !Equals(p.OriginalValue, p.CurrentValue)))
                    .OrderBy(p => p.Metadata.Name == "Status" ? 0 : 1).ToList();
                audit.OldValue = entry.State == EntityState.Added ? null : Text(fields, p => p.OriginalValue);
                audit.NewValue = entry.State == EntityState.Deleted ? null : Text(fields, p => p.CurrentValue);
            }
        }

        /// <summary>Links and "when it happened" stamps are left out: the entry already has its own time.</summary>
        private static bool IsShown(PropertyEntry property)
        {
            var name = property.Metadata.Name;
            return name != "Id" && !name.EndsWith("Id", StringComparison.Ordinal) && !name.EndsWith("AtUtc", StringComparison.Ordinal)
                && property.Metadata.ClrType != typeof(byte[]) && !property.Metadata.IsShadowProperty() && !Skipped.Contains(name);
        }

        private static string? Text(IEnumerable<PropertyEntry> fields, Func<PropertyEntry, object?> value)
        {
            var parts = fields.Select(p => (Name: Label(p.Metadata.Name), Value: Show(value(p))))
                .Where(x => x.Value.Length > 0).Select(x => $"{x.Name}: {x.Value}").ToList();
            if (parts.Count == 0) return null;
            var text = string.Join("; ", parts);
            return text.Length <= MaxLength ? text : text[..(MaxLength - 1)] + "…";
        }

        private static string Show(object? value)
        {
            var text = value switch
            {
                null => string.Empty,
                bool b => b ? "yes" : "no",
                DateTime t => InstitutionClock.ToLocal(t).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Enum e => Words(e.ToString()).ToLowerInvariant(),
                IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString() ?? string.Empty
            };
            return text.Length <= MaxValueLength ? text : text[..(MaxValueLength - 1)] + "…";
        }

        private static string Label(string name)
        {
            if (name.EndsWith("Utc", StringComparison.Ordinal)) name = name[..^3];
            if (name.EndsWith("ByName", StringComparison.Ordinal)) name = name[..^4];
            // The pages call the agency's person the coordinator.
            var words = Words(name.Replace("Supervisor", "Coordinator")).ToLowerInvariant();
            return char.ToUpperInvariant(words[0]) + words[1..];
        }

        private static string Words(string pascal)
        {
            var text = new StringBuilder();
            foreach (var c in pascal)
            {
                if (char.IsUpper(c) && text.Length > 0) text.Append(' ');
                text.Append(c);
            }
            return text.ToString();
        }
    }
}
