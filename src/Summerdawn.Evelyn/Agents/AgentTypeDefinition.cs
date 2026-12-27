using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Represents the configured provider and model selection for one agent type.
/// </summary>
public sealed class AgentTypeDefinition
{
    /// <summary>
    /// Gets or sets the provider key to use for this agent type.
    /// </summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the provider model or deployment name.
    /// </summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the estimated token budget for conversation messages before automatic context compaction.
    /// </summary>
    /// <remarks>
    /// The maximum context size depends on the configured model and provider, and the budget
    /// should leave room for instructions, tool definitions, output, and estimation error.
    /// </remarks>
    public int? ConversationTokenBudget { get; set; }

    /// <summary>
    /// Gets or sets the optional reasoning effort for this agent type.
    /// </summary>
    public ReasoningEffort? ReasoningEffort { get; set; }

    /// <summary>
    /// Gets or sets how reasoning content is included in responses for this agent type.
    /// </summary>
    /// <remarks>
    /// This is an internal deployment setting, not a user-facing option, and is relevant only to
    /// conversational agents. When omitted, reasoning output remains disabled.
    /// </remarks>
    public ReasoningOutput? ReasoningOutput { get; set; }

    /// <summary>
    /// Gets or sets the names of tools that agents of this type are allowed to use.
    /// </summary>
    public string[] AllowedTools { get; set; } = [];
}
