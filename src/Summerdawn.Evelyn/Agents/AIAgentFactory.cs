using System.Reflection;
using System.Text.Json;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Creates configured <see cref="AIAgent"/> instances.
/// Agent definitions (key, type, description, system prompt, tools) are loaded from the
/// embedded <c>agents.json</c> resource. Runtime provider/model selection comes from
/// <c>Evelyn:Agents:Types</c>. Tool implementations are registered in code and composed per
/// agent via the JSON config, allowing multiple agents to share the same tools.
/// </summary>
public sealed class AIAgentFactory(ChatClientFactory chatClientFactory) : IAIAgentFactory
{
    private static readonly Assembly ThisAssembly = typeof(AIAgentFactory).Assembly;
    private const string AgentsResourceNamespace = "Summerdawn.Evelyn.Agents";

    private static readonly JsonSerializerOptions RowSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Tool definitions: each lambda closes over deps resolved from the caller's scoped IServiceProvider.
    // Adding a new tool: add an entry here and reference it by key in agents.json.
    internal static readonly Dictionary<string, Func<IServiceProvider, AIFunction>> Tools =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["execute_sql"] = sp =>
            {
                var dbContext = sp.GetRequiredService<EvelynDerivedDbContext>();
                var logger = sp.GetRequiredService<ILogger<AIAgentFactory>>();

                async Task<string> ExecuteSql(string[] queries, CancellationToken cancellationToken)
                {
                    if (queries is not { Length: >= 1 and <= 5 })
                    {
                        throw new ArgumentException("queries must contain between 1 and 5 SQL statements.");
                    }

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
        };

    // Loaded once from the embedded agents.json at class initialization.
    private static readonly IReadOnlyDictionary<string, AgentConfig> AgentConfigs = LoadAgentConfigs();

    /// <inheritdoc/>
    public Task<AIAgent> CreateAsync(string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default)
    {
        if (!AgentConfigs.TryGetValue(key, out var config))
        {
            throw new KeyNotFoundException($"No agent defined for key '{key}'. Check agents.json.");
        }

        string systemPrompt = ResolveSystemPrompt(config);

        var tools = config.Tools
            .Select(toolKey => Tools.TryGetValue(toolKey, out var factory)
                ? factory(scopedServices)
                : throw new KeyNotFoundException($"Tool '{toolKey}' referenced by agent '{key}' is not registered in {nameof(AIAgentFactory)}."))
            .ToArray();

        var chatClient = chatClientFactory.CreateChatClient(config.Type);
        var typeConfig = chatClientFactory.GetAgentType(config.Type);

        // The framework sends handled tool exceptions back to the model so it can retry,
        // but logs each failed attempt at Error.
        AIAgent agent = new ChatClientAgent(
            chatClient,
            new ChatClientAgentOptions
            {
                Name = key,
                Description = config.Description,
                ChatOptions = new ChatOptions
                {
                    Instructions = systemPrompt,
                    Tools = tools,
                    Reasoning = new ReasoningOptions { Effort = typeConfig.ReasoningEffort }
                },
            },
            services: scopedServices);

        // Wrap the agent with the framework's built-in invocation logging middleware.
        var loggingAgent = agent.AsBuilder().UseLogging().Build(scopedServices);
        return Task.FromResult(loggingAgent);
    }

    private static string ResolveSystemPrompt(AgentConfig config)
    {
        if (config.SystemPrompt is { Length: > 0 })
        {
            return config.SystemPrompt;
        }

        if (config.SystemPromptFile is { Length: > 0 })
        {
            string resourceName = $"{AgentsResourceNamespace}.{config.SystemPromptFile.Replace('/', '.').Replace('\\', '.')}";
            return LoadEmbeddedResource(resourceName);
        }

        throw new InvalidOperationException($"Agent '{config.Key}' must specify either 'SystemPrompt' or 'SystemPromptFile' in agents.json.");
    }

    private static string LoadEmbeddedResource(string resourceName)
    {
        using var stream = ThisAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{resourceName}' not found. " +
                $"Available resources: {string.Join(", ", ThisAssembly.GetManifestResourceNames())}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static IReadOnlyDictionary<string, AgentConfig> LoadAgentConfigs()
    {
        string json = LoadEmbeddedResource($"{AgentsResourceNamespace}.agents.json");
        var file = JsonSerializer.Deserialize<AgentsFileConfig>(json, JsonOptions)
            ?? throw new InvalidOperationException("Failed to deserialize agents.json.");
        return file.Agents.ToDictionary(a => a.Key, StringComparer.OrdinalIgnoreCase);
    }
}
