using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Selects the canonical timestamp for a raw Microsoft email message.
/// </summary>
internal static class MicrosoftEmailTimestampSelector
{
    // Email did not exist before the 1970s; any timestamp earlier than this boundary is a sentinel or placeholder value such as 1800-01-01.
    private static readonly DateTime MinValidTimestamp = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Returns the best available timestamp for a raw Microsoft email message.
    /// Prefers the received timestamp; falls back to the sent timestamp only when received is absent or a clearly invalid placeholder date.
    /// </summary>
    internal static DateTime? GetCanonicalTimestamp(MicrosoftEmailRecord message)
    {
        // Prefer received because it reflects the actual lifecycle moment for both inbound and outbound mail.
        // Sent timestamps can predate the actual receipt window and misorder inbound conversations.
        if (message.ReceivedAtUtc is { } received && received >= MinValidTimestamp)
        {
            return received;
        }

        return message.SentAtUtc ?? message.CreatedAtUtc;
    }
}
