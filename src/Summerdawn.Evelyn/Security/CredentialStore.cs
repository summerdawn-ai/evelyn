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
    /// Reads a detached snapshot without reserving the writer. Callers must use ExecuteAsync for any subsequent update.
    /// </summary>
    internal async Task<byte[]?> ReadAsync(CredentialCategory category, string key, CredentialValueType type, Func<CredentialEntity, byte[]> read,
        CancellationToken cancellationToken)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var credential = await FindAsync(context, category, key, type, cancellationToken).ConfigureAwait(false);
        if (credential is null)
        {
            return null;
        }

        try
        {
            return read(credential);
        }
        catch (Exception exception) when (exception is not OperationCanceledException
            && credential.StorageMethod is CredentialStorageMethod.LinuxKeyring or CredentialStorageMethod.MacKeychain)
        {
            // Logout can remove the secret before committing, and replacement retires the previous reference after commit.
            // Wait for any writer and retry once against the current row. A genuine storage failure still propagates.
            return await ExecuteAsync(category, key, type, (_, current) => Task.FromResult(current is null ? null : read(current)), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Runs a complete cache operation under a SQLite write reservation to prevent lost refresh updates.
    /// </summary>
    public async Task<T> ExecuteAsync<T>(CredentialCategory category, string key, CredentialValueType type,
        Func<EvelynAppDbContext, CredentialEntity?, Task<T>> operation, CancellationToken cancellationToken)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var connection = (SqliteConnection)context.Database.GetDbConnection();
        // Reserve the writer before reading so two processes cannot both redeem the same rotating refresh token.
        using var transaction = connection.BeginTransaction(deferred: false);
        await context.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
        var credential = await FindAsync(context, category, key, type, cancellationToken).ConfigureAwait(false);
        // Keep the caller's read-modify-write operation inside the reserved transaction to prevent stale concurrent updates.
        var result = await operation(context, credential).ConfigureAwait(false);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    private static async Task<CredentialEntity?> FindAsync(EvelynAppDbContext context, CredentialCategory category, string key, CredentialValueType type,
        CancellationToken cancellationToken)
    {
        var credential = await context.Credentials.AsNoTracking().SingleOrDefaultAsync(row => row.Category == category && row.Key == key, cancellationToken)
            .ConfigureAwait(false);
        if (credential is not null && credential.Type != type)
        {
            // Reject an unexpected payload format before the caller attempts to interpret its value.
            throw new InvalidOperationException($"Credential '{category}/{key}' contains '{credential.Type}' instead of expected type '{type}'.");
        }
        return credential;
    }
}
