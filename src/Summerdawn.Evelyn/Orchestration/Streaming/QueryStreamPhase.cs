namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Specifies a safe, high-level phase of a streaming query.
/// </summary>
public enum QueryStreamPhase
{
    /// <summary>
    /// Indicates that the query has been accepted and is waiting to start.
    /// </summary>
    Queued,

    /// <summary>
    /// Indicates that the query agent has started processing the request.
    /// </summary>
    Started,

    /// <summary>
    /// Indicates that the query agent is about to invoke a database tool.
    /// </summary>
    ToolStart,

    /// <summary>
    /// Indicates that the database tool has returned.
    /// </summary>
    ToolComplete,

    /// <summary>
    /// Indicates that the query agent has started producing the answer.
    /// </summary>
    DraftStart,

    /// <summary>
    /// Indicates that the final answer is complete.
    /// </summary>
    Completed,

    /// <summary>
    /// Indicates that the query failed before the final answer was complete.
    /// </summary>
    Failed,
}
