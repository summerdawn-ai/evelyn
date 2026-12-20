using System.Text.Json;

using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn;

/// <summary>
/// Identifies pipeline runs and records outcomes for stages that write to the derived database.
/// </summary>
internal static class RunHelper
{
    /// <summary>
    /// Identifies the source table shared by Microsoft import and conversion.
    /// </summary>
    public static string GetSourceType(MicrosoftImportResource resource) => resource switch
    {
        MicrosoftImportResource.Email => "MicrosoftEmail",
        MicrosoftImportResource.Calendar => "MicrosoftEvent",
        MicrosoftImportResource.Contacts => "MicrosoftContact",
        _ => throw new ArgumentOutOfRangeException(nameof(resource)),
    };

    /// <summary>
    /// Identifies the source table shared by LinkedIn import and conversion.
    /// </summary>
    public static string GetSourceType(LinkedInImportResource resource) => resource switch
    {
        LinkedInImportResource.Inbox => "LinkedInMessage",
        LinkedInImportResource.Connections => "LinkedInConnection",
        _ => throw new ArgumentOutOfRangeException(nameof(resource)),
    };

    /// <summary>
    /// Builds the reference linking each raw row to the import that last wrote it.
    /// </summary>
    public static string CreateRunReference(Guid runId) => $"RunId={runId:D}";

    /// <summary>
    /// Records a derived stage after its workers finish their own commits. Imports instead checkpoint each page in its write transaction.
    /// </summary>
    public static async Task<T> ExecuteDerivedAsync<T>(EvelynDerivedDbContext dbContext, IDbContextFactory<EvelynDerivedDbContext> dbContextFactory,
        ILogger logger, string operation, string type, Func<Task<T>> run, Func<T, (string State, string DetailsJson)> summarize)
    {
        var startedAtUtc = DateTime.UtcNow;
        T result;
        try
        {
            result = await run();
        }
        catch (Exception exception)
        {
            // A later worker in the same scope must not commit changes left by an interrupted save.
            dbContext.ChangeTracker.Clear();

            // A canceled stage still needs a terminal record. Never store exception messages containing source data.
            string state = exception is OperationCanceledException ? "Canceled" : "Faulted";
            string error = JsonSerializer.Serialize(new { type = exception.GetType().Name });
            try
            {
                await SaveRunAsync(state, "{}", error);
            }
            catch (Exception historyException)
            {
                logger.LogError(historyException, "Failed to record the {Operation} failure for {Type}.", operation, type);
            }

            throw;
        }

        var (outcome, details) = summarize(result);
        await SaveRunAsync(outcome, details);
        return result;

        async Task SaveRunAsync(string state, string detailsJson, string? error = null)
        {
            // Keep the history commit independent of pending graph changes and cancellation of the worker.
            await using var history = await dbContextFactory.CreateDbContextAsync();
            history.Runs.Add(new RunEntity
            {
                Operation = operation,
                Type = type,
                State = state,
                DetailsJson = detailsJson,
                LastErrorResponseJson = error,
                CreatedAtUtc = startedAtUtc,
                UpdatedAtUtc = DateTime.UtcNow,
            });
            await history.SaveChangesAsync();
        }
    }
}
