using Summerdawn.Evelyn.Database.Clean;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Represents one split LinkedIn conversation window ready for conversion.
/// </summary>
public sealed record SplitLinkedInConversation(
    string ConversationId,
    int WindowSequence,
    string SourceReference,
    string? StartedAtUtc,
    string? EndedAtUtc,
    IReadOnlyList<RawLinkedInMessageRecord> Messages);
