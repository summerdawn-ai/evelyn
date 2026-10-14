namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents the dedicated configuration shape consumed by <see cref="IUserIdentityHelper"/>.
/// </summary>
internal class UserIdentityHelperOptions
{
    /// <summary>
    /// Gets or sets the known user identities.
    /// </summary>
    public UserOptions User { get; set; } = new();
}
