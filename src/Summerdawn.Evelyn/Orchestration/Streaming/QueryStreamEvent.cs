namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Represents one safe progress or answer update for a streaming query.
/// </summary>
/// <param name="QueryId">The identifier shared by all updates for one query.</param>
/// <param name="Type">The kind of update.</param>
/// <param name="Phase">The high-level query phase, when the update is a progress update.</param>
/// <param name="Label">The user-safe progress label, when the update is a progress update.</param>
/// <param name="Result">The final query result, when the update contains an answer.</param>
/// <param name="Timestamp">The UTC time at which the update was created.</param>
public sealed record QueryStreamEvent(
    Guid QueryId,
    QueryStreamEventType Type,
    QueryStreamPhase? Phase,
    string? Label,
    QueryResult? Result,
    DateTimeOffset Timestamp);
