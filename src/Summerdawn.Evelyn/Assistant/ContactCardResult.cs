namespace Summerdawn.Evelyn.Assistant;

/// <summary>
/// Represents the displayable fields of a resolved contact, including its optional derived relationship category.
/// </summary>
internal sealed record ContactCardResult(string ContactId, string? DisplayName, string? Company, string? Title, string? Relationship);
