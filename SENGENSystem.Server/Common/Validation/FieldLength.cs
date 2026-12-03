using Microsoft.EntityFrameworkCore;

namespace SENGENSystem.Server.Common.Validation
{
    /// <summary>
    /// Refuses a value longer than its database column, as a field error the form can show.
    /// <para>
    /// Without this, an over-long entry reached SQL Server, failed as a truncation error, and came
    /// back as a bare 500 — on the public SIS that meant a student lost the whole form over, say, two
    /// mobile numbers typed into one 20-character box. The limits are read from the EF model, so they
    /// are always the columns' own and cannot drift from a copy kept here.
    /// </para>
    /// </summary>
    public static class FieldLength
    {
        /// <param name="fields">
        /// The form key the error is reported under, the entity property it is stored in, and the
        /// submitted value. Null values and keys that already carry an error are skipped. Lengths are
        /// measured trimmed, since that is what gets stored.
        /// </param>
        public static void Check<TEntity>(
            DbContext db, Dictionary<string, string[]> errors,
            params (string Key, string Property, string? Value)[] fields)
        {
            foreach (var (key, limit) in TooLong<TEntity>(db, fields))
            {
                if (!errors.ContainsKey(key))
                {
                    errors[key] = [$"This is too long — {limit} characters at most."];
                }
            }
        }

        /// <summary>The keys whose value exceeds its column, with that column's limit.</summary>
        public static List<(string Key, int Limit)> TooLong<TEntity>(
            DbContext db, params (string Key, string Property, string? Value)[] fields)
        {
            var entity = db.Model.FindEntityType(typeof(TEntity))
                ?? throw new InvalidOperationException($"{typeof(TEntity).Name} is not part of the model.");

            var tooLong = new List<(string Key, int Limit)>();
            foreach (var (key, property, value) in fields)
            {
                if (value is null) continue;

                var max = (entity.FindProperty(property)
                    ?? throw new InvalidOperationException($"{typeof(TEntity).Name}.{property} is not mapped.")).GetMaxLength();
                if (max is { } limit && value.Trim().Length > limit)
                {
                    tooLong.Add((key, limit));
                }
            }
            return tooLong;
        }
    }
}
