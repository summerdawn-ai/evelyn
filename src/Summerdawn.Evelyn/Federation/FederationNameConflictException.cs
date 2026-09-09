namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Represents an attempt to reuse a federation entity name.
/// </summary>
public sealed class FederationNameConflictException : InvalidOperationException
{
    /// <summary>
    /// Initializes an empty conflict exception.
    /// </summary>
    public FederationNameConflictException()
    {
    }

    /// <summary>
    /// Initializes a conflict exception with a message.
    /// </summary>
    /// <param name="message">The exception message.</param>
    public FederationNameConflictException(string? message) : base(message)
    {
    }

    /// <summary>
    /// Initializes a conflict exception with a message and inner exception.
    /// </summary>
    /// <param name="message">The exception message.</param>
    /// <param name="innerException">The underlying exception.</param>
    public FederationNameConflictException(string? message, Exception? innerException) : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a conflict exception for a duplicated federation entity name.
    /// </summary>
    /// <param name="entityType">The duplicated federation entity type.</param>
    /// <param name="name">The duplicated friendly name.</param>
    public FederationNameConflictException(string entityType, string name)
        : base($"A federation {entityType} named '{name}' already exists.")
    {
        EntityType = entityType;
        Name = name;
    }

    /// <summary>
    /// Gets the federation entity type whose name conflicted.
    /// </summary>
    public string EntityType { get; } = string.Empty;

    /// <summary>
    /// Gets the conflicting friendly name.
    /// </summary>
    public string Name { get; } = string.Empty;
}
