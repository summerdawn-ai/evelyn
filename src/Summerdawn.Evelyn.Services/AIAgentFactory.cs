using System.ClientModel;
using System.Reflection;
using System.Text.Json;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

using OpenAI;

using Summerdawn.Evelyn.Services.Agents;
using Summerdawn.Evelyn.Services.Configuration;
using Summerdawn.Evelyn.Services.Data;

namespace Summerdawn.Evelyn.Services;

/// <summary>
/// Singleton factory that creates configured <see cref="AIAgent"/> instances.
/// Agent definitions (key, description, model, system prompt, tools) are loaded from the
/// embedded <c>Agents/agents.json</c> resource. Tool implementations are registered in code
/// and composed per agent via the JSON config, allowing multiple agents to share the same tools.
/// </summary>
public sealed class AIAgentFactory(IOptions<EvelynOptions> options) : IAIAgentFactory
{
    private static readonly Assembly ThisAssembly = typeof(AIAgentFactory).Assembly;
    private const string AgentsResourceNamespace = "Summerdawn.Evelyn.Services.Agents";

    private static readonly JsonSerializerOptions RowSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Tool definitions: each lambda closes over deps resolved from the caller's scoped IServiceProvider.
    // Adding a new tool: add an entry here and reference it by key in agents.json.
    private static readonly Dictionary<string, Func<IServiceProvider, AIFunction>> Tools =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["execute_sql"] = sp =>
            {
                var repo = sp.GetRequiredService<IEvelynRepository>();

                async Task<string> ExecuteSql(string query, CancellationToken cancellationToken)
                {
                    var rows = await repo.ExecuteQueryAsync(query, cancellationToken);
                    return JsonSerializer.Serialize(rows, RowSerializerOptions);
                }

                return AIFunctionFactory.Create(
                    ExecuteSql,
                    name: "execute_sql",
                    description: "Execute a SQLite SELECT query (or CTE) against the Evelyn enriched database. " +
                                 "Returns a JSON array of row objects. The 'query' parameter must be a valid SQLite SELECT statement.");
            }
        };

    // Loaded once from the embedded agents.json at class initialization.
    private static readonly IReadOnlyDictionary<string, AgentConfig> AgentConfigs = LoadAgentConfigs();

    private readonly OpenAIClient openAIClient = new(
        new ApiKeyCredential(options.Value.Agent.ResolveApiKey()),
        new OpenAIClientOptions { Endpoint = new Uri(options.Value.Agent.BaseUrl) });

    /// <inheritdoc/>
    public Task<AIAgent> CreateAsync(string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default)
    {
        if (!AgentConfigs.TryGetValue(key, out var config))
        {
            throw new KeyNotFoundException($"No agent defined for key '{key}'. Check Agents/agents.json.");
        }

        string systemPrompt = ResolveSystemPrompt(config);

        var tools = config.Tools
            .Select(toolKey => Tools.TryGetValue(toolKey, out var factory)
                ? factory(scopedServices)
                : throw new KeyNotFoundException($"Tool '{toolKey}' referenced by agent '{key}' is not registered in {nameof(AIAgentFactory)}."))
            .ToArray();

        AIAgent agent = openAIClient
            .GetChatClient(config.Model)
            .AsIChatClient()
            .AsAIAgent(
                instructions: systemPrompt,
                name: key,
                description: config.Description,
                tools: tools);

        return Task.FromResult(agent);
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

        throw new InvalidOperationException(
            $"Agent '{config.Key}' must specify either 'SystemPrompt' or 'SystemPromptFile' in agents.json.");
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
            ?? throw new InvalidOperationException("Failed to deserialize Agents/agents.json.");
        return file.Agents.ToDictionary(a => a.Key, StringComparer.OrdinalIgnoreCase);
    }
}