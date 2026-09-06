namespace Summerdawn.Evelyn.Sharing;

/// <summary>
/// Exposes the share identity that the HTTP layer authenticated for the current request.
/// </summary>
/// <remarks>
/// Share tools read the caller identity from this context instead of from prompt text, so an external
/// caller cannot claim another share by asking the agent for it.
/// </remarks>
public interface IShareContext
{
    /// <summary>
    /// Gets the identifier of the share grant that the current request was authenticated for, or <see langword="null"/> outside a share request.
    /// </summary>
    public string? ShareId { get; }
}
