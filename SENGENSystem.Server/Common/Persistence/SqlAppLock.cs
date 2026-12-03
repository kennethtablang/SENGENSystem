using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace SENGENSystem.Server.Common.Persistence
{
    /// <summary>
    /// An exclusive SQL Server application lock on a named resource, held by a transaction and
    /// released when it ends — for a read-then-write that must not interleave with another request
    /// doing the same.
    /// <para>
    /// Committing on dispose is deliberate: the transaction is there to serialize, not to make the
    /// caller all-or-nothing, so each <c>SaveChangesAsync</c> inside stays durable as it would be
    /// without the lock. If the commit itself fails, disposing the transaction rolls it back.
    /// </para>
    /// <para>
    /// A no-op on the in-memory provider (no transactions or locks there) and when the caller already
    /// owns a transaction (it decides that transaction's fate).
    /// </para>
    /// </summary>
    internal sealed class SqlAppLock : IAsyncDisposable
    {
        private const int TimeoutMilliseconds = 10_000;

        private IDbContextTransaction? transaction;

        private SqlAppLock(IDbContextTransaction? transaction) => this.transaction = transaction;

        /// <param name="busyMessage">The error raised if the lock is still held after the timeout.</param>
        public static async Task<SqlAppLock> AcquireAsync(
            AppDbContext db, string resource, string busyMessage, CancellationToken cancellationToken)
        {
            if (!db.Database.IsRelational() || db.Database.CurrentTransaction is not null)
            {
                return new SqlAppLock(null);
            }

            var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                await db.Database.ExecuteSqlInterpolatedAsync($@"
DECLARE @result int;
EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive',
    @LockOwner = 'Transaction', @LockTimeout = {TimeoutMilliseconds};
IF @result < 0 THROW 50001, {busyMessage}, 1;",
                    cancellationToken);
            }
            catch
            {
                await transaction.DisposeAsync();
                throw;
            }
            return new SqlAppLock(transaction);
        }

        public async ValueTask DisposeAsync()
        {
            // Idempotent, so a caller can release early (before slow work) inside an `await using`.
            if (transaction is not { } held) return;
            transaction = null;
            try
            {
                await held.CommitAsync();
            }
            catch
            {
                // The transaction is already doomed (e.g. the connection dropped). Disposing it
                // rolls back; the original failure, if any, is the one worth surfacing.
            }
            finally
            {
                await held.DisposeAsync();
            }
        }
    }
}
