namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Specifies the action chosen by the contact-deduplication agent.
/// </summary>
public enum ContactDeduplicationAction
{
    /// <summary>
    /// Indicates that the candidate identity should attach to an existing contact.
    /// </summary>
    Attach,

    /// <summary>
    /// Indicates that the candidate should remain as its own canonical contact.
    /// </summary>
    Promote,

    /// <summary>
    /// Indicates that the identity should remain unresolved until a later deduplication pass.
    /// </summary>
    Skip,

    /// <summary>
    /// Indicates that the candidate should be deleted.
    /// </summary>
    Delete,
}
