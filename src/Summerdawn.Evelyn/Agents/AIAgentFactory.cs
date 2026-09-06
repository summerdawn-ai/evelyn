using System.Reflection;
using System.Text.Json;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents.Tools;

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

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Tool definitions: each lambda closes over deps resolved from the caller's scoped IServiceProvider.
    // Adding a new tool: add an entry here and reference it by key in agents.json.
    internal static readonly Dictionary<string, Func<IServiceProvider, AIFunction>> Tools =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["execute_sql"] = ExecuteSqlToolHandler.Create,
            ["execute_sql_restricted"] = ExecuteSqlRestrictedToolHandler.Create,
            ["get_share_policy"] = GetSharePolicyToolHandler.Create,
            ["ask_another_agent"] = AskAnotherAgentToolHandler.Create
        };

    // Loaded once from the embedded agents.json at class initialization.
    internal static readonly IReadOnlyDictionary<string, AgentConfig> AgentConfigs = LoadAgentConfigs();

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
                    AllowMultipleToolCalls = true,
                    Reasoning = new ReasoningOptions
                    {
                        Effort = typeConfig.ReasoningEffort,
                        Output = typeConfig.ReasoningOutput
                    }
                },
            },
            services: scopedServices);

        // Apply the same tool anonymization to every consumer so protocols and the legacy stream
        // endpoint cannot diverge in what they expose to callers.
        var loggingAgent = agent.AsBuilder().UseLogging().Build(scopedServices);
        var projectedAgent = loggingAgent.AsBuilder()
            .Use(runFunc: null, runStreamingFunc: ToolActivityAnonymizationMiddleware.RunStreamingAsync)
            .Build(scopedServices);
        return Task.FromResult(projectedAgent);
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
