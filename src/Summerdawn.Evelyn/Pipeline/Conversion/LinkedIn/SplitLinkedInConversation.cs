using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Pipeline.Conversion;

/// <summary>
/// Represents one split LinkedIn conversation window ready for conversion.
/// </summary>
public sealed record SplitLinkedInConversation(string ConversationId, int WindowSequence, string SourceReference, DateTime StartedAtUtc, DateTime EndedAtUtc, IReadOnlyList<LinkedInMessageRecord> Messages);
