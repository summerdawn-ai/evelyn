namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents a derived interaction together with its participation rows.
/// </summary>
public sealed record InteractionRecordWithParticipations(
    string Id,
    string ProcessingState,
    string Type,
    string? Title,
    string? Description,
    string? Summary,
    bool IsConfidential,
    bool IsIrrelevant,
    string? StartedAtUtc,
    string? EndedAtUtc,
    string? LocationText,
    string SourceReference,
    string CreatedAtUtc,
    string UpdatedAtUtc,
    IReadOnlyList<ParticipationRecord> Participations)
    : InteractionRecord(
        Id,
        ProcessingState,
        Type,
        Title,
        Description,
        Summary,
        IsConfidential,
        IsIrrelevant,
        StartedAtUtc,
        EndedAtUtc,
        LocationText,
        SourceReference,
        CreatedAtUtc,
        UpdatedAtUtc)
{
    /// <summary>
    /// Creates a wrapped interaction from a persisted interaction row and its participations.
    /// </summary>
    /// <param name="interaction">The base interaction record.</param>
    /// <param name="participations">The participations associated with the interaction.</param>
    /// <returns>The wrapped interaction record.</returns>
    public static InteractionRecordWithParticipations Create(
        InteractionRecord interaction,
        IReadOnlyList<ParticipationRecord> participations) =>
        new(
            interaction.Id,
            interaction.ProcessingState,
            interaction.Type,
            interaction.Title,
            interaction.Description,
            interaction.Summary,
            interaction.IsConfidential,
            interaction.IsIrrelevant,
            interaction.StartedAtUtc,
            interaction.EndedAtUtc,
            interaction.LocationText,
            interaction.SourceReference,
            interaction.CreatedAtUtc,
            interaction.UpdatedAtUtc,
            participations);
}
