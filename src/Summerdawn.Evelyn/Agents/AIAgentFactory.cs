using System.Reflection;
using System.Text.Json;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents.Middleware;
using Summerdawn.Evelyn.Agents.Tools;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Creates configured <see cref="AIAgent"/> instances.
/// Agent definitions (key, type, description, system prompt, tools) are loaded from the
/// embedded <c>agents.json</c> resource. Runtime provider/model selection comes from
/// <c>Evelyn:Agents:Types</c>. Tool implementations are registered in code and composed per
/// agent via the JSON config, allowing multiple agents to share the same tools.
/// </summary>
/// <remarks>
/// Configured prompt additions are loaded immediately before an agent run and passed as system
/// messages. This keeps application and request data current without rebuilding long-lived agents.
/// </remarks>
public sealed class AIAgentFactory(ChatClientFactory chatClientFactory) : IAIAgentFactory
{
    private static readonly Assembly ThisAssembly = typeof(AIAgentFactory).Assembly;
    private const string AgentsResourceNamespace = "Summerdawn.Evelyn.Agents";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Dictionary of available tool factories keyed by tool name.
    /// Each factory receives an IServiceProvider and returns an AIFunction instance.
    /// </summary>
    internal static readonly Dictionary<string, Func<IServiceProvider, AIFunction>> Tools =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["execute_sql"] = QueryDatabaseToolHandler.Create,
            ["ask_another_agent"] = AskAnotherAgentToolHandler.Create,
            ["list_federation_peers"] = FederationToolHandler.CreateListPeers,
            ["list_federation_grants"] = FederationToolHandler.CreateListGrants,
            ["create_federation_grant"] = FederationToolHandler.CreateAddGrant,
            ["update_federation_grant"] = FederationToolHandler.CreateUpdateGrant,
            ["delete_federation_grant"] = FederationToolHandler.CreateDeleteGrant
        };

    /// <summary>
    /// Dictionary of available system-message builders keyed by configured message name.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, Func<IServiceProvider, CancellationToken, Task<ChatMessage>>> SystemMessageBuilders =
        new Dictionary<string, Func<IServiceProvider, CancellationToken, Task<ChatMessage>>>(StringComparer.OrdinalIgnoreCase)
        {
            ["federation_peers"] = FederationSystemMessageBuilder.BuildPeersMessageAsync,
            ["federation_grant"] = FederationSystemMessageBuilder.BuildGrantMessageAsync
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

        // Resolve the (singleton) system prompt for the agent based on its configuration.
        string systemPrompt = ResolveSystemPrompt(config);

        // Resolve the system-message builders configured for this agent.
        var systemMessageBuilders = config.SystemMessages
            .Select(messageName => (Func<CancellationToken, Task<ChatMessage>>)(cancellationToken => SystemMessageBuilders[messageName](scopedServices, cancellationToken)))
            .ToArray();

        // Resolve the (singleton) tools for the agent based on its configuration.
        var tools = config.Tools
            .Select(toolKey => Tools[toolKey](scopedServices))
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

        // Add current system messages before every agent invocation.
        agent = agent.AsBuilder()
            .Use(runFunc: null, runStreamingFunc: new SystemMessageMiddleware(systemMessageBuilders).RunStreamingAsync)
            .Build(scopedServices);

        // Add the logging middleware to the agent's pipeline so that all tool activities
        // and errors are logged.
        agent = agent.AsBuilder().UseLogging().Build(scopedServices);
        agent = agent.AsBuilder()
            .Use(runFunc: null, runStreamingFunc: ToolActivityAnonymizationMiddleware.RunStreamingAsync)
            .Build(scopedServices);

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
