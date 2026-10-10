using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.App;

namespace Summerdawn.Evelyn.Security;

/// <summary>
/// Coordinates credential persistence across processes through the application database.
/// </summary>
public sealed class CredentialStore(IDbContextFactory<EvelynAppDbContext> contexts)
{
    /// <summary>
    /// Runs a complete cache operation under a SQLite write reservation to prevent lost refresh updates.
    /// </summary>
    public async Task<T> ExecuteAsync<T>(CredentialCategory category, string key, CredentialValueType type,
        Func<EvelynAppDbContext, CredentialEntity?, Task<T>> operation, CancellationToken cancellationToken)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var connection = (SqliteConnection)context.Database.GetDbConnection();
        // Reserve the writer before reading; deferred transactions can read a cache another process subsequently refreshes.
        using var transaction = connection.BeginTransaction(deferred: false);
        await context.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
        var credential = await context.Credentials.AsNoTracking().SingleOrDefaultAsync(row => row.Category == category && row.Key == key, cancellationToken)
            .ConfigureAwait(false);
        if (credential is not null && credential.Type != type)
        {
            // Reject an unexpected payload format before the caller attempts to interpret its value.
            throw new InvalidOperationException($"Credential '{category}/{key}' contains '{credential.Type}' instead of expected type '{type}'.");
        }
        // Keep the caller's read-modify-write operation inside the reserved transaction to prevent stale concurrent updates.
        var result = await operation(context, credential).ConfigureAwait(false);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }
}
