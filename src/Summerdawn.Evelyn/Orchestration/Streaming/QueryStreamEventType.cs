namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Specifies the kind of update emitted while a query is streaming.
/// </summary>
public enum QueryStreamEventType
{
    /// <summary>
    /// Indicates a safe, high-level query progress update.
    /// </summary>
    Progress,

    /// <summary>
    /// Indicates that the final query answer is available.
    /// </summary>
    Answer,

    /// <summary>
    /// Indicates that the query failed before an answer was available.
    /// </summary>
    Error,
}
