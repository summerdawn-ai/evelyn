namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Represents one public employment-history item from a LinkedIn profile.
/// </summary>
/// <param name="CompanyName">
/// The employer or organization name.
/// </param>
/// <param name="Title">
/// The role title.
/// </param>
/// <param name="Description">
/// The free-form position description.
/// </param>
/// <param name="Location">
/// The position location.
/// </param>
/// <param name="StartedOn">
/// The parsed start date text.
/// </param>
/// <param name="EndedOn">
/// The parsed end date text.
/// </param>
public sealed record LinkedInPosition(
    string? CompanyName, string? Title, string? Description, string? Location, string? StartedOn, string? EndedOn);
