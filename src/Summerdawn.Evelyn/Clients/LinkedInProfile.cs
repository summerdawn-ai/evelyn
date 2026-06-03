namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Represents the structured public LinkedIn profile data used for contact enrichment prompts.
/// </summary>
/// <param name="ProfileUrl">The public profile URL.</param>
/// <param name="Headline">The profile headline or tagline.</param>
/// <param name="Summary">The free-form profile summary.</param>
/// <param name="Location">The public location string.</param>
/// <param name="Industry">The public industry label.</param>
/// <param name="Positions">The parsed employment history shown on the profile.</param>
public sealed record LinkedInProfile(
    string ProfileUrl,
    string? Headline,
    string? Summary,
    string? Location,
    string? Industry,
    IReadOnlyList<LinkedInPosition> Positions);

/// <summary>
/// Represents one public employment-history item from a LinkedIn profile.
/// </summary>
/// <param name="CompanyName">The employer or organization name.</param>
/// <param name="Title">The role title.</param>
/// <param name="Description">The free-form position description.</param>
/// <param name="Location">The position location.</param>
/// <param name="StartedOn">The parsed start date text.</param>
/// <param name="EndedOn">The parsed end date text.</param>
public sealed record LinkedInPosition(
    string? CompanyName,
    string? Title,
    string? Description,
    string? Location,
    string? StartedOn,
    string? EndedOn);
