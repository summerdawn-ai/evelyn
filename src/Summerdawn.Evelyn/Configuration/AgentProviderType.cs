namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Specifies the supported runtime agent provider endpoint types.
/// </summary>
public enum AgentProviderType
{
    /// <summary>
    /// Specifies an OpenAI-compatible chat completions endpoint.
    /// </summary>
    Chat,

    /// <summary>
    /// Specifies an OpenAI Responses endpoint.
    /// </summary>
    Responses,
}
