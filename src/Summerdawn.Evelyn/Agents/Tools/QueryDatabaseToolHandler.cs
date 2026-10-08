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
internal static class QueryDatabaseToolHandler
{
    private static readonly JsonSerializerOptions RowSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    /// <summary>
    /// Creates the owner-facing database query function.
    /// </summary>
    internal static AIFunction CreateAssistant(IServiceProvider services) =>
        Create(services, "query_database", "query-database-description.md");

    /// <summary>
    /// Creates the contact-deduplication database query function.
    /// </summary>
    internal static AIFunction CreateDeduplication(IServiceProvider services) =>
        Create(services, "query_database_deduplication", "query-database-deduplication-description.md");

    /// <summary>
    /// Creates the contact-attribution database query function.
    /// </summary>
    internal static AIFunction CreateAttribution(IServiceProvider services) =>
        Create(services, "query_database_attribution", "query-database-attribution-description.md");

    /// <summary>
    /// Creates the federation database query function.
    /// </summary>
    internal static AIFunction CreateFederation(IServiceProvider services) =>
        Create(services, "query_database_federation", "query-database-federation-description.md");

    private static AIFunction Create(IServiceProvider services, string toolName, string descriptionFileName)
    {
        var dbContextFactory = services.GetRequiredService<IDbContextFactory<EvelynDerivedDbContext>>();
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(QueryDatabaseToolHandler).FullName!) ?? NullLogger.Instance;

        async Task<string> QueryDatabase(string query, CancellationToken cancellationToken)
        {
            await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            logger.LogDebug("Agent {ToolName} submitted query {Query}.", toolName, query);
            var rows = await dbContext.ExecuteReadOnlyQueryAsync(query, cancellationToken);
            return JsonSerializer.Serialize(rows, RowSerializerOptions);
        }

        string description = AgentResourceLoader.Load($"Tools/Descriptions/{descriptionFileName}");
        return AIFunctionFactory.Create(QueryDatabase, name: toolName, description: description);
    }

    /// <summary>
    /// Replaces database tool calls and results with safe protocol-visible content.
    /// </summary>
    internal static AIContent Anonymize(AIContent content) =>
        content switch
        {
            FunctionCallContent functionCall => new FunctionCallContent(functionCall.CallId, functionCall.Name,
                new Dictionary<string, object?>()),
            FunctionResultContent functionResult => new FunctionResultContent(functionResult.CallId, string.Empty),
            _ => content,
        };
}
