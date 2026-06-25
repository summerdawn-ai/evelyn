namespace Summerdawn.Evelyn;

/// <summary>
/// Represents one participant candidate observed while deterministically converting an interaction.
/// </summary>
/// <param name="Address">The email address, when the source exposes one.</param>
/// <param name="Name">The participant display name, when the source exposes one.</param>
/// <param name="LinkedInProfileUrl">The LinkedIn profile URL, when the source exposes one.</param>
/// <param name="IsSender">Indicates whether the participant appeared as a sender or originator.</param>
/// <param name="SortOrder">Gets the stable encounter order used for deterministic tie-breaking.</param>
public sealed record InteractionFilterParticipant(string? Address, string? Name, string? LinkedInProfileUrl, bool IsSender, int SortOrder);
