namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Represents one normalized LinkedIn profile result returned by an external-data client.
/// </summary>
/// <param name="Profile">
/// The normalized public LinkedIn profile, or <see langword="null"/> when the provider definitively
/// confirmed the profile does not exist (404 tombstone).  A <see langword="null"/> result from
/// <see cref="ILinkedInProfileClient.GetProfileAsync"/> indicates a transient failure and is distinct
/// from a non-<see langword="null"/> result whose <c>Profile</c> property is <see langword="null"/>.
/// </param>
/// <param name="RawResponseJson">
/// The raw JSON body returned by the upstream API.
/// </param>
/// <param name="SourceKind">
/// The provider identifier that produced this result.
/// </param>
public sealed record LinkedInProfileClientResult(LinkedInProfile? Profile, string RawResponseJson, string SourceKind);
