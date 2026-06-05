namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one raw LinkedIn inbox message row loaded from the import database.
/// </summary>
/// <param name="Id">The source message identifier.</param>
/// <param name="ConversationId">The source conversation identifier.</param>
/// <param name="SentAtUtc">The normalized UTC sent timestamp.</param>
/// <param name="Subject">The source subject text.</param>
/// <param name="ConversationTitle">The source conversation title.</param>
/// <param name="Folder">The source folder name.</param>
/// <param name="FromName">The source sender display name.</param>
/// <param name="ToName">The source recipient display name.</param>
/// <param name="SenderProfileUrl">The source sender profile URL.</param>
/// <param name="RecipientProfileUrlsJson">The raw recipient-profile JSON payload.</param>
/// <param name="Content">The source message content.</param>
public sealed record RawLinkedInMessageRecord(
    long Id, string ConversationId, string SentAtUtc, string? Subject, string? ConversationTitle, string? Folder,
    string? FromName, string? ToName, string? SenderProfileUrl, string? RecipientProfileUrlsJson, string? Content);
