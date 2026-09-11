using System.Text.Json.Serialization;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Specifies the runtime behavior and provider configuration shared by a category of agents.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AgentType
{
    /// <summary>
    /// Indicates a conversational agent that interacts directly with a person or another agent.
    /// </summary>
    Interactive,

    /// <summary>
    /// Indicates an agent that performs bounded work within the data-processing pipeline.
    /// </summary>
    Pipeline
}
