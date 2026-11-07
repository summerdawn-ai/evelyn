namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Represents one agent definition loaded from the embedded <c>agents.json</c> resource.
/// </summary>
internal sealed record AgentConfig
{
    /// <summary>
    /// Gets the unique key used to select the agent.
    /// </summary>
    public required string Key { get; init; }

    /// <summary>
    /// Gets the configured provider and model selection for the agent.
    /// </summary>
    public required AgentType Type { get; init; }

    /// <summary>
    /// Gets the client-facing description of the agent's purpose.
    /// </summary>
    public required string Description { get; init; }

    /// <summary>
    /// Gets the inline instructions supplied to the agent.
    /// </summary>
    public string? Instructions { get; init; }

    /// <summary>
    /// Gets the embedded resource containing the agent instructions.
    /// </summary>
    public string? InstructionsFile { get; init; }

    /// <summary>
    /// Gets the keys of system-message builders added before each agent run.
    /// </summary>
    public string[] SystemMessages { get; init; } = [];

    /// <summary>
    /// Gets the keys of tools available to the agent.
    /// </summary>
    public required string[] Tools { get; init; }

    /// <summary>
    /// Gets whether this agent can receive provider-hosted tools assigned to its type.
    /// </summary>
    public bool AllowProviderTools { get; init; }

    /// <summary>
    /// Gets whether this agent can use MCP tools assigned to its type.
    /// </summary>
    public bool AllowMcpTools { get; init; }

    /// <summary>
    /// Gets a value indicating whether tool errors include detailed exception messages.
    /// </summary>
    public bool IncludeDetailedToolErrors { get; init; }
}
