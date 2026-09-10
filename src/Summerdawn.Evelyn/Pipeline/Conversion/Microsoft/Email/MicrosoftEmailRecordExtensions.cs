using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Pipeline.Conversion;

/// <summary>
/// Extension methods for raw Microsoft email records.
/// </summary>
internal static class MicrosoftEmailRecordExtensions
{
    private static readonly DateTime MinValidTimestamp = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Returns the best available timestamp for a raw Microsoft email message.
    /// Prefers the received timestamp; falls back to the sent timestamp only when received is absent or a clearly invalid placeholder date.
    /// </summary>
    internal static DateTime? GetCanonicalTimestampUtc(this MicrosoftEmailRecord message)
    {
        if (message.ReceivedAtUtc is { } received && received >= MinValidTimestamp)
        {
            return received;
        }

        return message.SentAtUtc ?? message.CreatedAtUtc;
    }
}
