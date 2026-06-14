namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Specifies the action chosen by the contact-deduplication agent.
/// </summary>
public enum ContactDeduplicationAction
{
    /// <summary>
    /// Indicates that the candidate should merge into an existing contact.
    /// </summary>
    Merge,

    /// <summary>
    /// Indicates that the candidate should remain as its own canonical contact.
    /// </summary>
    Promote,

    /// <summary>
    /// Indicates that the candidate should be deleted.
    /// </summary>
    Delete,
}
