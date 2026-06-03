namespace Summerdawn.Evelyn.Database.Shared;

/// <summary>
/// Represents one cached public LinkedIn profile payload stored in the shared database.
/// </summary>
/// <param name="Id">Gets the unique identifier of the cached profile row.</param>
/// <param name="LinkedInProfileUrl">Gets the public LinkedIn profile URL.</param>
/// <param name="SourceKind">Gets the provider identifier that produced the cached profile.</param>
/// <param name="ProfileJson">Gets the cached normalized profile JSON, or the JSON literal <c>null</c> for a tombstone.</param>
/// <param name="RawResponseJson">Gets the cached raw provider response JSON.</param>
public sealed record LinkedInProfileRecord(
    string Id,
    string LinkedInProfileUrl,
    string SourceKind,
    string ProfileJson,
    string RawResponseJson);
