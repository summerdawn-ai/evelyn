namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Represents a failure to validate a federation peer before it is saved.
/// </summary>
public sealed class FederationPeerValidationException : InvalidOperationException
{
    /// <summary>
    /// Initializes an empty validation exception.
    /// </summary>
    public FederationPeerValidationException()
    {
    }

    /// <summary>
    /// Initializes a validation exception with a caller-safe explanation.
    /// </summary>
    /// <param name="message">The validation failure explanation.</param>
    public FederationPeerValidationException(string message) : base(message)
    {
    }

    /// <summary>
    /// Initializes a validation exception with a message and inner exception.
    /// </summary>
    /// <param name="message">The validation failure explanation.</param>
    /// <param name="innerException">The underlying exception.</param>
    public FederationPeerValidationException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
