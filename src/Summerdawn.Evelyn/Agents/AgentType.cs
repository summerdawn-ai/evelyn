namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Specifies the runtime behavior and provider configuration shared by a category of agents.
/// </summary>
public enum AgentType
{
    /// <summary>
    /// Indicates an agent that performs bounded work within the data-processing pipeline.
    /// </summary>
    Pipeline,

    /// <summary>
    /// Indicates the owner's conversational assistant.
    /// </summary>
    Assistant,

    /// <summary>
    /// Indicates the conversational agent that answers external callers under a federation grant.
    /// </summary>
    Federation
}
