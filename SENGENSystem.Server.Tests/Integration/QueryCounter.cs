using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// Counts the database commands each tagged request runs. A test sends the header
    /// <see cref="Header"/> with a tag of its own and reads <see cref="For"/> afterwards; requests
    /// without the header, and work outside a request (the mail outbox, reminders), are not counted.
    /// </summary>
    public sealed class QueryCounter(IHttpContextAccessor http) : DbCommandInterceptor
    {
        public const string Header = "X-Test-Query-Tag";
        private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> seen = new();

        public int For(string tag) => seen.TryGetValue(tag, out var q) ? q.Count : 0;

        /// <summary>The SQL of each query the tagged request ran, in order: for finding the one that repeats.</summary>
        public IReadOnlyList<string> TextsFor(string tag) => seen.TryGetValue(tag, out var q) ? [.. q] : [];

        private void Count(DbCommand command)
        {
            var tag = http.HttpContext?.Request.Headers[Header].ToString();
            if (!string.IsNullOrEmpty(tag)) seen.GetOrAdd(tag, _ => new()).Enqueue(command.CommandText);
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        { Count(command); return result; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        { Count(command); return ValueTask.FromResult(result); }

        public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
        { Count(command); return result; }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
        { Count(command); return ValueTask.FromResult(result); }

        public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
        { Count(command); return result; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        { Count(command); return ValueTask.FromResult(result); }
    }
}
