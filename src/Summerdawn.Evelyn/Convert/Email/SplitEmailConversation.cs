using Summerdawn.Evelyn.Database.Clean;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Represents one split email conversation window ready for conversion.
/// </summary>
public sealed record SplitEmailConversation(
    string ConversationId,
    int WindowSequence,
    string SourceReference,
    string? StartedAtUtc,
    string? EndedAtUtc,
    IReadOnlyList<RawEmailMessageRecord> Messages);
