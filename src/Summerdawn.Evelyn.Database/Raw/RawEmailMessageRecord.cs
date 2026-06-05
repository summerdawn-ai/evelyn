namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one raw email message row loaded from the import database.
/// </summary>
/// <param name="MessageId">The source message identifier.</param>
/// <param name="ConversationId">The source conversation identifier.</param>
/// <param name="Subject">The source subject line.</param>
/// <param name="BodyPreview">The source preview text.</param>
/// <param name="BodyContent">The full source body payload.</param>
/// <param name="FromName">The sender name from the <c>from</c> envelope.</param>
/// <param name="FromAddress">The sender address from the <c>from</c> envelope.</param>
/// <param name="SenderName">The sender name from the <c>sender</c> envelope.</param>
/// <param name="SenderAddress">The sender address from the <c>sender</c> envelope.</param>
/// <param name="SentAtUtc">The source sent timestamp.</param>
/// <param name="ReceivedAtUtc">The source received timestamp.</param>
/// <param name="CreatedAtUtc">The source creation timestamp.</param>
public sealed record RawEmailMessageRecord(
    string MessageId, string? ConversationId, string? Subject, string? BodyPreview, string? BodyContent,
    string? FromName, string? FromAddress, string? SenderName, string? SenderAddress, string? SentAtUtc,
    string? ReceivedAtUtc, string? CreatedAtUtc);
