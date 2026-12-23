using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Pipeline.Cleanup;

/// <summary>
/// Represents raw source material still needed by pending refinement work for one resource.
/// </summary>
/// <remarks>
/// Events and profiles match individual source keys. Messages match inclusive windows within a conversation,
/// so an unfinished interaction need not protect the entire thread. Import coverage is checked separately.
/// </remarks>
internal sealed class CleanupPendingSources(DataSourceKind kind)
{
    private readonly HashSet<string> keys = new(kind == DataSourceKind.LinkedInConnection ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private readonly Dictionary<string, List<(DateTime First, DateTime Last)>> windows = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Marks an event or profile for retention while refinement still needs it.
    /// </summary>
    /// <param name="key">The Microsoft event ID, Microsoft contact ID, or LinkedIn profile URL.</param>
    public void AddSource(string key) => keys.Add(key);

    /// <summary>
    /// Marks messages within an inclusive conversation window for retention without protecting the entire thread.
    /// </summary>
    /// <param name="conversationId">The provider's conversation ID.</param>
    /// <param name="first">The earliest message timestamp to retain in UTC, or <see cref="DateTime.MinValue"/> for no lower bound.</param>
    /// <param name="last">The latest message timestamp to retain in UTC, or <see cref="DateTime.MaxValue"/> for no upper bound.</param>
    public void AddConversationWindow(string conversationId, DateTime first, DateTime last)
    {
        if (!windows.TryGetValue(conversationId, out var ranges))
        {
            ranges = [];
            windows.Add(conversationId, ranges);
        }

        ranges.Add((first, last));
    }

    /// <summary>
    /// Determines whether pending refinement requires retaining a raw record.
    /// </summary>
    /// <remarks>
    /// A message without a usable timestamp matches any pending window in its conversation.
    /// </remarks>
    /// <param name="candidate">A raw record from the resource being cleaned.</param>
    /// <returns>True if the record matches a pending source key or conversation window.</returns>
    public bool Contains(CleanupCandidateProjection candidate)
    {
        if (kind is not (DataSourceKind.EmailConversation or DataSourceKind.LinkedInConversation))
        {
            return keys.Contains(StringHelper.NormalizeWhitespace((string)candidate.Id));
        }

        if (candidate.ConversationId is null || !windows.TryGetValue(StringHelper.NormalizeWhitespace(candidate.ConversationId), out var ranges))
        {
            return false;
        }

        return candidate.MessageTimestampUtc is not { } timestamp || ranges.Any(range => timestamp >= range.First && timestamp <= range.Last);
    }
}
