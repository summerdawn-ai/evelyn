namespace Summerdawn.Evelyn.Database.Raw;

public sealed record RawEmailParticipantRecord(
    string MessageId,
    string Role,
    string? DisplayName,
    string? Address,
    int Ordinal);
