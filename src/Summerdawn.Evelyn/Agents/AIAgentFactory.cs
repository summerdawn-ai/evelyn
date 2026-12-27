using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Compaction;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Agents.Middleware;
using Summerdawn.Evelyn.Agents.Tools;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Creates configured <see cref="AIAgent"/> instances.
/// </summary>
/// <remarks>
/// Configured prompt additions are loaded immediately before an agent run and passed as system
/// messages. This keeps application and request data current without rebuilding long-lived agents.
/// </remarks>
internal sealed class AIAgentFactory(ChatClientFactory chatClientFactory, IMcpToolRegistry mcpToolRegistry, IOptions<AgentFactoryOptions> agentOptions) : IAIAgentFactory
{
    private static readonly JsonSerializerOptions AgentsJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Dictionary of available tool factories keyed by tool name.
    /// Each factory receives an IServiceProvider and returns an AIFunction instance.
    /// </summary>
    internal static readonly Dictionary<string, Func<IServiceProvider, AIFunction>> Tools =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["query_database"] = QueryDatabaseToolHandler.CreateAssistant,
            ["query_database_deduplication"] = QueryDatabaseToolHandler.CreateDeduplication,
            ["query_database_attribution"] = QueryDatabaseToolHandler.CreateAttribution,
            ["query_database_federation"] = QueryDatabaseToolHandler.CreateFederation,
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
    internal static readonly IReadOnlyDictionary<string, Func<IServiceProvider, CancellationToken, Task<ChatMessage>>> SystemMessageBuilders =
        new Dictionary<string, Func<IServiceProvider, CancellationToken, Task<ChatMessage>>>(StringComparer.OrdinalIgnoreCase)
        {
            ["federation_peers"] = FederationSystemMessageBuilder.BuildPeersMessageAsync,
            ["federation_grant"] = FederationSystemMessageBuilder.BuildGrantMessageAsync
        };

    // Loaded once from the embedded agents.json at class initialization.
    internal static readonly IReadOnlyDictionary<string, AgentConfig> AgentConfigs = LoadAgentConfigs();

    private readonly IReadOnlyDictionary<AgentType, (McpServerDefinition Server, string ToolName)[]> allowedMcpToolsByType =
        BuildAllowedMcpTools(agentOptions.Value);

    private readonly IReadOnlyDictionary<AgentType, AITool[]> allowedProviderToolsByType = BuildAllowedProviderTools(agentOptions.Value);

    /// <inheritdoc/>
    public async Task<AIAgent> CreateAsync(string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default)
    {
        if (!AgentConfigs.TryGetValue(key, out var config))
        {
            throw new KeyNotFoundException($"No agent defined for key '{key}'. Check agents.json.");
        }

        // Resolve the (singleton) instructions for the agent based on its configuration.
        string instructions = ResolveInstructions(config);

        // Resolve the system-message builders configured for this agent.
        var systemMessageBuilders = config.SystemMessages
            .Select(messageName => (Func<CancellationToken, Task<ChatMessage>>)(cancellationToken => SystemMessageBuilders[messageName](scopedServices, cancellationToken)))
            .ToArray();

        // Resolve the (singleton) tools for the agent based on its configuration.
        var tools = config.Tools
            .Select(toolKey => Tools[toolKey](scopedServices))
            .Cast<AITool>()
            .ToList();

        // Add selected tools from MCP servers only when this agent allows MCP tools.
        if (config.AllowMcpTools)
        {
            foreach (var (server, toolName) in allowedMcpToolsByType[config.Type])
            {
                var tool = await mcpToolRegistry.GetToolAsync(server, toolName, cancellationToken);
                if (tools.Any(existing => string.Equals(existing.Name, tool.Name, StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException($"Agent '{key}' has more than one tool named '{tool.Name}'.");
                }

                tools.Add(tool);
            }
        }

        if (config.AllowProviderTools)
        {
            foreach (var tool in allowedProviderToolsByType[config.Type])
            {
                if (tools.Any(existing => string.Equals(existing.Name, tool.Name, StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException($"Agent '{key}' has more than one tool named '{tool.Name}'.");
                }

                tools.Add(tool);
            }
        }

        var typeConfig = agentOptions.Value.Types[config.Type];
        var chatClient = chatClientFactory.CreateChatClient(config.Type, typeConfig.Model);

        // Reduce only outgoing requests inside the tool loop. The session store needs the full history to append by position.
        if (config.Type is AgentType.Assistant or AgentType.Federation && typeConfig.ConversationTokenBudget is int budget)
        {
#pragma warning disable MAAI001, MEAI001 // Agent Framework compaction and chat reducers are experimental.
            var strategy = new SlidingWindowCompactionStrategy(CompactionTriggers.TokensExceed(budget), minimumPreservedTurns: 1);
            chatClient = new ReducingChatClient(chatClient, strategy.AsChatReducer());
#pragma warning restore MAAI001, MEAI001
        }

        // Enable detailed tool errors for specific (pipeline) agents, otherwise the agents only receive 
        // "Error: Function failed", which is not very useful for e.g. invalid SQL during database queries.
        // The framework logs failed tool call attempts at Error either way, but allows the agent to try 
        // again a limited number of times.
        chatClient = new FunctionInvokingChatClient(chatClient, scopedServices.GetService<ILoggerFactory>(), scopedServices)
        {
            IncludeDetailedErrors = config.IncludeDetailedToolErrors
        };

        AIAgent agent = new ChatClientAgent(
            chatClient,
            new ChatClientAgentOptions
            {
                Name = key,
                Description = config.Description,
                ChatHistoryProvider = new InMemoryChatHistoryProvider(),
                ChatOptions = new ChatOptions
                {
                    Instructions = instructions,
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

        // Add the logging middleware to the agent's pipeline so that all tool activities
        // and errors are logged.
        agent = agent.AsBuilder().UseLogging().Build(scopedServices);

        // Add current system messages before every agent invocation.
        var systemMessageMiddleware = new SystemMessageMiddleware(systemMessageBuilders);
        agent = agent.AsBuilder()
            .Use(runFunc: systemMessageMiddleware.RunAsync, runStreamingFunc: systemMessageMiddleware.RunStreamingAsync)
            .Build(scopedServices);

        // Surface terminal stream failures inside the logging boundary.
        agent = agent.AsBuilder()
            .Use(runFunc: ClientStreamingErrorMiddleware.RunAsync, runStreamingFunc: ClientStreamingErrorMiddleware.RunStreamingAsync)
            .Build(scopedServices);

        // Anonymize tool calls.
        agent = agent.AsBuilder()
            .Use(runFunc: ToolActivityAnonymizationMiddleware.RunAsync, runStreamingFunc: ToolActivityAnonymizationMiddleware.RunStreamingAsync)
            .Build(scopedServices);

        return agent;
    }

    private static string ResolveInstructions(AgentConfig config)
    {
        if (config.Instructions is { Length: > 0 })
        {
            return config.Instructions;
        }

        if (config.InstructionsFile is { Length: > 0 })
        {
            return AgentResourceLoader.Load(config.InstructionsFile);
        }

        throw new InvalidOperationException($"Agent '{config.Key}' must specify either 'Instructions' or 'InstructionsFile' in agents.json.");
    }

    private static IReadOnlyDictionary<AgentType, (McpServerDefinition Server, string ToolName)[]> BuildAllowedMcpTools(AgentFactoryOptions options) =>
        options.Types.ToDictionary(
            type => type.Key,
            type => options.McpServers.Values
                .SelectMany(server => server.Tools
                    .Where(toolName => type.Value.AllowedTools.Contains(toolName, StringComparer.Ordinal))
                    .Select(toolName => (Server: server, ToolName: toolName)))
                .ToArray());

    private static IReadOnlyDictionary<AgentType, AITool[]> BuildAllowedProviderTools(AgentFactoryOptions options)
    {
        var providers = options.Providers.Select(provider => (
            provider.Key,
            provider.Value.Type,
            Tools: provider.Value.Tools.Distinct(StringComparer.Ordinal).Select<string, AITool>(toolName => toolName switch
            {
                "web_search" => new HostedWebSearchTool(),
                _ => throw new InvalidOperationException($"Provider '{provider.Key}' has unsupported tool '{toolName}'. Supported provider tools: web_search.")
            }).ToArray())).ToArray();

        // Filter providers to only include those that match the agent type 
        // and are not chat providers (which do not support hosted tools).
        return options.Types.ToDictionary(
            type => type.Key,
            type => providers
                .Where(provider => provider.Type != AgentProviderType.Chat && string.Equals(provider.Key, type.Value.Provider, StringComparison.OrdinalIgnoreCase))
                .SelectMany(provider => provider.Tools)
                .Where(tool => type.Value.AllowedTools.Contains(tool.Name, StringComparer.Ordinal))
                .ToArray());
    }

    private static IReadOnlyDictionary<string, AgentConfig> LoadAgentConfigs()
    {
        string json = AgentResourceLoader.Load("agents.json");
        var file = JsonSerializer.Deserialize<AgentsFileConfig>(json, AgentsJsonOptions)
            ?? throw new InvalidOperationException("Failed to deserialize agents.json.");
        return file.Agents.ToDictionary(a => a.Key, StringComparer.OrdinalIgnoreCase);
    }

    private sealed record AgentsFileConfig
    {
        public required AgentConfig[] Agents { get; init; }
    }
}
