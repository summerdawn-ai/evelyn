namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Represents a terminal provider failure delivered as content in an agent response stream.
/// </summary>
/// <param name="errorCode">The error code supplied by the provider.</param>
/// <param name="message">The error message supplied by the provider.</param>
internal sealed class ClientStreamingException(string errorCode, string message) : Exception(message)
{
    /// <summary>
    /// Gets the error code supplied by the provider.
    /// </summary>
    public string ErrorCode { get; } = errorCode;
}
