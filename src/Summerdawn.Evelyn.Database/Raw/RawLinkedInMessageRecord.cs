namespace Summerdawn.Evelyn.Database.Raw;

public sealed record RawLinkedInMessageRecord(
    long Id,
    string ConversationId,
    string SentAtUtc,
    string? Subject,
    string? ConversationTitle,
    string? Folder,
    string? FromName,
    string? ToName,
    string? SenderProfileUrl,
    string? RecipientProfileUrlsJson,
    string? Content);
