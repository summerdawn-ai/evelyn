using System.Text.Json;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Records a derived stage only after its workers have finished their own database commits.
/// </summary>
internal static class DerivedPipelineRun
{
    /// <summary>
    /// Preserves the worker's outcome even if recording a failure also fails.
    /// </summary>
    public static async Task<T> ExecuteAsync<T>(EvelynDerivedDbContext dbContext, ILogger logger, string operation, string type, Func<Task<T>> run,
        Func<T, (string State, string DetailsJson)> summarize)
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
                await dbContext.RecordPipelineRunAsync(operation, type, startedAtUtc, state, "{}", error);
            }
            catch (Exception historyException)
            {
                logger.LogError(historyException, "Failed to record the {Operation} failure for {Type}.", operation, type);
            }

            throw;
        }

        var (outcome, details) = summarize(result);
        await dbContext.RecordPipelineRunAsync(operation, type, startedAtUtc, outcome, details);
        return result;
    }
}
