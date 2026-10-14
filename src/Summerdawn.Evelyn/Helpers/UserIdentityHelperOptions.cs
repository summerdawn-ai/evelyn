
namespace Summerdawn.Evelyn;

/// <summary>
/// Represents injected runtime settings for the user identity helper.
/// </summary>
internal class UserIdentityHelperOptions
{
    /// <summary>
    /// Gets or sets the known user identities.
    /// </summary>
    public UserIdentityDefinition User { get; set; } = new();
}
