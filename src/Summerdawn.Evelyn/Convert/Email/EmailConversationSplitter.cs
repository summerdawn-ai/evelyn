using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Splits raw email messages into conversation windows using conversation id and an inactivity gap.
/// </summary>
public sealed class EmailConversationSplitter(TimeSpan? maximumGap = null)
{
    private readonly TimeSpan maximumGap = maximumGap ?? TimeSpan.FromDays(7);

    /// <summary>
    /// Splits the supplied raw email messages into conversation windows.
    /// </summary>
    /// <param name="messages">
    /// The raw email messages to split.
    /// </param>
    /// <returns>
    /// The split conversation windows.
    /// </returns>
    public IReadOnlyList<SplitEmailConversation> Split(IReadOnlyCollection<RawEmailMessageRecord> messages)
    {
        var results = new List<SplitEmailConversation>();

        foreach (var group in messages
            .Where(message => !string.IsNullOrWhiteSpace(message.ConversationId))
            .GroupBy(message => message.ConversationId!, StringComparer.OrdinalIgnoreCase))
        {
            var orderedMessages = group
                .OrderBy(message => GetSortTimestamp(message), StringComparer.OrdinalIgnoreCase)
                .ToList();

            var windows = new List<List<RawEmailMessageRecord>>();
            var currentWindow = new List<RawEmailMessageRecord>();
            DateTimeOffset? previousTimestamp = null;

            foreach (var message in orderedMessages)
            {
                var currentTimestamp = ConvertHeuristics.ParseUtcish(GetSortTimestamp(message));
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
                IReadOnlyList<RawEmailMessageRecord> window = windows[index];
                string? startedAtUtc = GetSortTimestamp(window[0]);
                string? endedAtUtc = GetSortTimestamp(window[^1]);

                results.Add(
                    new SplitEmailConversation(group.Key, index, BuildSourceReference(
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
    /// Chooses the best available timestamp for ordering and windowing raw email messages.
    /// </summary>
    private static string? GetSortTimestamp(RawEmailMessageRecord message) =>
        message.SentAtUtc ?? message.ReceivedAtUtc ?? message.CreatedAtUtc;

    /// <summary>
    /// Encodes the split conversation identity and its window bounds into the derived source reference.
    /// </summary>
    private static string BuildSourceReference(
        string conversationId,
        string? startedAtUtc,
        string? endedAtUtc) =>
        $"EmailConversation:ConversationId={conversationId};"
        + $"First={startedAtUtc ?? string.Empty};"
        + $"Last={endedAtUtc ?? string.Empty}";
}
