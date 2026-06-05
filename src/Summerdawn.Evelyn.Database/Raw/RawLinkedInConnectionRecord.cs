namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one raw LinkedIn connection row loaded from the import database.
/// </summary>
/// <param name="ProfileUrl">The public profile URL.</param>
/// <param name="FirstName">The source first name.</param>
/// <param name="LastName">The source last name.</param>
/// <param name="FullName">The source full display name.</param>
/// <param name="Company">The source company name.</param>
/// <param name="Position">The source position title.</param>
/// <param name="ConnectedOn">The source connection date text.</param>
/// <param name="EmailAddress">The optional source email address.</param>
public sealed record RawLinkedInConnectionRecord(
    string ProfileUrl, string? FirstName, string? LastName, string? FullName, string? Company, string? Position,
    string? ConnectedOn, string? EmailAddress);
