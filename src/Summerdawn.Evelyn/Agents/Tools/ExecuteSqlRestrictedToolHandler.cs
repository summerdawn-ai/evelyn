using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Sharing;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Defines the restricted database query tool used by the shared agent on the external A2A endpoint.
/// </summary>
/// <remarks>
/// The tool resolves the caller from the authenticated request context rather than from prompt text and
/// validates every statement against that caller's approved share profile before running it read-only.
/// </remarks>
internal static class ExecuteSqlRestrictedToolHandler
{
    private static readonly JsonSerializerOptions RowSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    /// <summary>
    /// Creates the restricted database query function using dependencies from the caller's scope.
    /// </summary>
    internal static AIFunction Create(IServiceProvider services)
    {
        var dbContextFactory = services.GetRequiredService<IDbContextFactory<EvelynDerivedDbContext>>();
        var profileProvider = services.GetRequiredService<IShareProfileProvider>();
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(nameof(ExecuteSqlRestrictedToolHandler)) ?? NullLogger.Instance;

        async Task<string> ExecuteSqlRestricted(string[] queries, CancellationToken cancellationToken)
        {
            if (queries is not { Length: >= 1 and <= 5 })
            {
                throw new ArgumentException("queries must contain between 1 and 5 SQL statements.");
            }

            // The share profile is the authorization boundary; without one there is nothing the caller may read.
            var profile = await profileProvider.GetCurrentProfileAsync(cancellationToken)
                ?? throw new InvalidOperationException("This request has no approved share, so no data can be read.");

            foreach (string query in queries)
            {
                RestrictedSqlValidator.ValidateStatementShape(query, profile);
            }

            logger.LogInformation("Running {QueryCount} restricted query/queries for share {ShareName}.", queries.Length, profile.Name);

            await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            var results = new List<object>(queries.Length);
            foreach (string query in queries)
            {
                logger.LogDebug("Share {ShareName} execute_sql_restricted statement:{NewLine}{Query}", profile.Name, Environment.NewLine, query);
                // The database reports the tables the compiled query opens, and the profile decides whether the share may read them.
                var rows = await dbContext.ExecuteReadOnlyQueryAsync(query, tableName => RestrictedSqlValidator.EnsureTableAllowed(tableName, profile), cancellationToken);
                results.Add(rows);
            }

            return JsonSerializer.Serialize(new { results }, RowSerializerOptions);
        }

        const string executeSqlRestrictedDescription =
            "Execute up to 5 read-only SQLite SELECT queries (or CTEs) against the tables that the current caller's approved share allows. "
            + "The 'queries' parameter is an array of 1–5 SQLite SELECT statements. "
            + "Queries that read anything outside the approved share are rejected. "
            + "Returns a JSON object with a 'results' array, where each element is the JSON array of row objects for the corresponding query.";

        return AIFunctionFactory.Create(ExecuteSqlRestricted, name: "execute_sql_restricted", description: executeSqlRestrictedDescription);
    }
}
