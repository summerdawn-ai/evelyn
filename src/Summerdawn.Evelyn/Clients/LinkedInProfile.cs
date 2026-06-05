namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Represents the structured public LinkedIn profile data used for contact enrichment prompts.
/// </summary>
/// <param name="ProfileUrl">
/// The public profile URL.
/// </param>
/// <param name="Headline">
/// The profile headline or tagline.
/// </param>
/// <param name="Summary">
/// The free-form profile summary.
/// </param>
/// <param name="Location">
/// The public location string.
/// </param>
/// <param name="Industry">
/// The public industry label.
/// </param>
/// <param name="Positions">
/// The parsed employment history shown on the profile.
/// </param>
public sealed record LinkedInProfile(
    string ProfileUrl, string? Headline, string? Summary, string? Location, string? Industry,
    IReadOnlyList<LinkedInPosition> Positions);
