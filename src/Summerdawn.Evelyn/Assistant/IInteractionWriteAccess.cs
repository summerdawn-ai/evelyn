namespace Summerdawn.Evelyn.Assistant;

/// <summary>
/// Checks the current host's authority to record an interaction on this turn.
/// </summary>
public interface IInteractionWriteAccess
{
    /// <summary>
    /// Gets whether the current caller is the owner.
    /// </summary>
    public bool IsOwner { get; }
}
