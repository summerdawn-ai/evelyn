using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Splits raw LinkedIn messages into conversation windows using conversation id and an inactivity gap.
/// </summary>
public sealed class LinkedInConversationSplitter(TimeSpan? maximumGap = null)
{
    private readonly TimeSpan maximumGap = maximumGap ?? TimeSpan.FromDays(7);

    /// <summary>
    /// Splits the supplied LinkedIn messages into conversation windows.
    /// </summary>
    /// <param name="messages">The raw LinkedIn messages to split.</param>
    /// <returns>The ordered conversation windows split by inactivity gaps.</returns>
    public IReadOnlyList<SplitLinkedInConversation> Split(IReadOnlyCollection<LinkedInMessageRecord> messages)
    {
        var results = new List<SplitLinkedInConversation>();

        foreach (var group in messages.GroupBy(message => message.ConversationId, StringComparer.OrdinalIgnoreCase))
        {
            var orderedMessages = group
                // Skip untimestamped rows so window boundaries and source references always come from real UTC values.
                .Where(message => message.SentAtUtc is not null)
                .OrderBy(message => message.SentAtUtc)
                .ToList();

            if (orderedMessages.Count == 0)
            {
                continue;
            }

            var windows = new List<List<LinkedInMessageRecord>>();
            var currentWindow = new List<LinkedInMessageRecord>();
            DateTime? previousTimestamp = null;

            foreach (var message in orderedMessages)
            {
                var currentTimestamp = message.SentAtUtc;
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
                IReadOnlyList<LinkedInMessageRecord> window = windows[index];
                var startedAtUtc = window[0].SentAtUtc;
                var endedAtUtc = window[^1].SentAtUtc;

                results.Add(new SplitLinkedInConversation(group.Key, index, SourceReferenceCodec.LinkedInConversation(group.Key, startedAtUtc, endedAtUtc),
                    startedAtUtc, endedAtUtc, window));
            }
        }

        return results
            .OrderBy(result => result.SourceReference, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

}
