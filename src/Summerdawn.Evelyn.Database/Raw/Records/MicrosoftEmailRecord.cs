namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one email message row loaded from the raw database.
/// </summary>
/// <param name="MessageId">The source message identifier.</param>
/// <param name="ConversationId">The source conversation identifier.</param>
/// <param name="Subject">The source subject line.</param>
/// <param name="BodyPreview">The source preview text.</param>
/// <param name="FromName">The sender name from the <c>from</c> envelope.</param>
/// <param name="FromAddress">The sender address from the <c>from</c> envelope.</param>
/// <param name="SenderName">The sender name from the <c>sender</c> envelope.</param>
/// <param name="SenderAddress">The sender address from the <c>sender</c> envelope.</param>
/// <param name="SentAtUtc">The source sent timestamp.</param>
/// <param name="ReceivedAtUtc">The source received timestamp.</param>
/// <param name="ChangeKey">The source version identifier reported by Microsoft Graph.</param>
/// <param name="CreatedAtUtc">The source creation timestamp.</param>
/// <param name="Participants">The structured message participants stored on the message row.</param>
public sealed record MicrosoftEmailRecord(string MessageId, string? ConversationId, string? Subject, string? BodyPreview, string? FromName, string? FromAddress, string? SenderName, string? SenderAddress, DateTime? SentAtUtc, DateTime? ReceivedAtUtc, string? ChangeKey, DateTime? CreatedAtUtc, IReadOnlyList<MicrosoftEmailRecord.Participant> Participants)
{
    /// <summary>
    /// Gets the timestamp used to split, reload, and protect the message's conversation window.
    /// </summary>
    public DateTime? GetCanonicalTimestampUtc() => GetCanonicalTimestampUtc(ReceivedAtUtc, SentAtUtc, CreatedAtUtc);

    // Graph can supply a placeholder receive date. Fall back to the sent or creation time in that case.
    internal static DateTime? GetCanonicalTimestampUtc(DateTime? received, DateTime? sent, DateTime? created) =>
        received >= DateTime.UnixEpoch ? received : sent ?? created;

    /// <summary>
    /// Represents one participant entry embedded in an email message row.
    /// </summary>
    /// <param name="Role">The participant role, such as To, Cc, or Bcc.</param>
    /// <param name="DisplayName">The participant display name.</param>
    /// <param name="Address">The participant email address.</param>
    /// <param name="Ordinal">The stable participant order within the source message for that role.</param>
    public sealed record Participant(string Role, string? DisplayName, string? Address, int Ordinal);
}
