namespace Summerdawn.Evelyn.Database.Raw;

public sealed record RawLinkedInConnectionRecord(
    string ProfileUrl,
    string? FirstName,
    string? LastName,
    string? FullName,
    string? Company,
    string? Position,
    string? ConnectedOn,
    string? EmailAddress);
