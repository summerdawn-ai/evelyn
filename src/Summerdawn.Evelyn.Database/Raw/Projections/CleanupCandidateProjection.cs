namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents the metadata of a raw record and its writing import without loading the sensitive payload.
/// </summary>
/// <param name="Resource">The source table containing the record.</param>
/// <param name="Id">The primary key, an integer for LinkedIn messages and a string otherwise.</param>
/// <param name="RunReference">The original import reference used to detect replacements before deletion.</param>
/// <param name="ImportCompletedAtUtc">The matching import's completion time, or null if unavailable or not requested.</param>
/// <param name="ConversationId">The conversation containing the message, when available.</param>
/// <param name="MessageTimestampUtc">The timestamp used by conversion to place the message in a conversation window, when available.</param>
public sealed record CleanupCandidateProjection(string Resource, object Id, string RunReference, DateTime? ImportCompletedAtUtc,
    string? ConversationId, DateTime? MessageTimestampUtc);
