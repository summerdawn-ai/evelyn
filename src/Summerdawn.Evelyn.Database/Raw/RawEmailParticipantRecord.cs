namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one raw email participant row loaded from the import database.
/// </summary>
/// <param name="MessageId">The source message identifier.</param>
/// <param name="Role">The participant role, such as To, Cc, or Bcc.</param>
/// <param name="DisplayName">The participant display name.</param>
/// <param name="Address">The participant email address.</param>
/// <param name="Ordinal">The stable participant order within the message.</param>
public sealed record RawEmailParticipantRecord(
    string MessageId, string Role, string? DisplayName, string? Address, int Ordinal);
