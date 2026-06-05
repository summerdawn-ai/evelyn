using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Splits raw LinkedIn messages into conversation windows using conversation id and an inactivity gap.
/// </summary>
public sealed class LinkedInConversationSplitter(TimeSpan? maximumGap = null)
{
    private readonly TimeSpan maximumGap = maximumGap ?? TimeSpan.FromDays(7);

    /// <summary>
    /// Splits the supplied LinkedIn messages into conversation windows.
    /// </summary>
    /// <param name="messages">
    /// The raw LinkedIn messages to split.
    /// </param>
    /// <returns>
    /// The split conversation windows.
    /// </returns>
    public IReadOnlyList<SplitLinkedInConversation> Split(IReadOnlyCollection<RawLinkedInMessageRecord> messages)
    {
        var results = new List<SplitLinkedInConversation>();

        foreach (var group in messages.GroupBy(message => message.ConversationId, StringComparer.OrdinalIgnoreCase))
        {
            var orderedMessages = group
                .OrderBy(message => message.SentAtUtc, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var windows = new List<List<RawLinkedInMessageRecord>>();
            var currentWindow = new List<RawLinkedInMessageRecord>();
            DateTimeOffset? previousTimestamp = null;

            foreach (var message in orderedMessages)
            {
                var currentTimestamp = ConvertHeuristics.ParseUtcish(message.SentAtUtc);
                bool startNewWindow = currentWindow.Count > 0 &&
                    currentTimestamp is not null &&
                    previousTimestamp is not null &&
                    currentTimestamp.Value - previousTimestamp.Value > maximumGap;

                if (startNewWindow)
                {
                    windows.Add(currentWindow);
                    currentWindow = [];
                }

                currentWindow.Add(message);
                previousTimestamp = currentTimestamp ?? previousTimestamp;
            }

            if (currentWindow.Count > 0)
            {
                windows.Add(currentWindow);
            }

            for (int index = 0; index < windows.Count; index++)
            {
                IReadOnlyList<RawLinkedInMessageRecord> window = windows[index];
                string startedAtUtc = window[0].SentAtUtc;
                string endedAtUtc = window[^1].SentAtUtc;

                results.Add(
                    new SplitLinkedInConversation(group.Key, index, BuildSourceReference(
                        group.Key, startedAtUtc, endedAtUtc),
                        startedAtUtc,
                        endedAtUtc,
                        window));
            }
        }

        return results
            .OrderBy(result => result.SourceReference, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Encodes the split LinkedIn conversation identity and its window bounds into the derived source reference.
    /// </summary>
    private static string BuildSourceReference(
        string conversationId,
        string? startedAtUtc,
        string? endedAtUtc) =>
        $"LinkedInConversation:ConversationId={conversationId};"
        + $"First={startedAtUtc ?? string.Empty};"
        + $"Last={endedAtUtc ?? string.Empty}";
}
