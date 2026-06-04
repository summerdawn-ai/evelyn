namespace Summerdawn.Evelyn.Database.Raw;

public sealed record RawEmailMessageRecord(
    string MessageId,
    string? ConversationId,
    string? Subject,
    string? BodyPreview,
    string? BodyContent,
    string? FromName,
    string? FromAddress,
    string? SenderName,
    string? SenderAddress,
    string? SentAtUtc,
    string? ReceivedAtUtc,
    string? CreatedAtUtc);
