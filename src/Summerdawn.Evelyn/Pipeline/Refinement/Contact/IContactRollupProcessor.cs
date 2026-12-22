namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Rolls one contact up from its interaction-derived evidence.
/// </summary>
public interface IContactRollupProcessor
{
    /// <summary>
    /// Builds and rolls up one contact from its interaction-derived evidence.
    /// </summary>
    public Task<ContactRollupResult> RollupAsync(ContactRollupContext context, CancellationToken cancellationToken = default);
}

