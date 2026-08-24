using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Defines the database query tool and anonymizes its activity for client-visible updates.
/// </summary>
internal static class ExecuteSqlToolHandler
{
    private static readonly JsonSerializerOptions RowSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    /// <summary>
    /// Creates the database query function using dependencies from the caller's scope.
    /// </summary>
    internal static AIFunction Create(IServiceProvider services)
    {
        var dbContextFactory = services.GetRequiredService<IDbContextFactory<EvelynDerivedDbContext>>();
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(nameof(ExecuteSqlToolHandler)) ?? NullLogger.Instance;

        async Task<string> ExecuteSql(string[] queries, CancellationToken cancellationToken)
        {
            if (queries is not { Length: >= 1 and <= 5 })
            {
                throw new ArgumentException("queries must contain between 1 and 5 SQL statements.");
            }

            await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            var results = new List<object>(queries.Length);
            foreach (string query in queries)
            {
                logger.LogDebug("Agent execute_sql statement:{NewLine}{Query}", Environment.NewLine, query);
                var rows = await dbContext.ExecuteReadOnlyQueryAsync(query, cancellationToken);
                results.Add(rows);
            }

            return JsonSerializer.Serialize(new { results }, RowSerializerOptions);
        }

        const string executeSqlDescription =
            "Execute up to 5 SQLite SELECT queries (or CTEs) against the Evelyn derived database. "
            + "The 'queries' parameter is an array of 1–5 SQLite SELECT statements. "
            + "Returns a JSON object with a 'results' array, where each element is the JSON array of row objects for the corresponding query.";

        return AIFunctionFactory.Create(ExecuteSql, name: "execute_sql", description: executeSqlDescription);
    }

    /// <summary>
    /// Replaces database tool calls and results with safe protocol-visible content.
    /// </summary>
    internal static AIContent Anonymize(AIContent content) =>
        content switch
        {
            FunctionCallContent functionCall => new FunctionCallContent(functionCall.CallId, "database_query",
                new Dictionary<string, object?>()),
            FunctionResultContent functionResult => new FunctionResultContent(functionResult.CallId,
                functionResult.Exception is null ? "Database query completed." : "Database query could not be completed."),
            _ => content,
        };
}
