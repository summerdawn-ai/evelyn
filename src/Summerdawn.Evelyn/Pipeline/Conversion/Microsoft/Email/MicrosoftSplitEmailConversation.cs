using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Pipeline.Conversion;


/// <summary>
/// Represents one split email conversation window ready for conversion.
/// </summary>
public sealed record MicrosoftSplitEmailConversation(string ConversationId, int WindowSequence, string SourceReference, DateTime? StartedAtUtc, DateTime? EndedAtUtc, IReadOnlyList<MicrosoftEmailRecord> Messages);
