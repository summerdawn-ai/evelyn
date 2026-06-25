using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn;

/// <summary>
/// Represents the provider-neutral interaction shape inspected by deterministic conversion filters.
/// </summary>
/// <param name="InteractionType">The derived interaction type being converted.</param>
/// <param name="SourceKind">The deterministic source kind being converted.</param>
/// <param name="Title">The deterministic title candidate for the interaction.</param>
/// <param name="Description">The deterministic description candidate for the interaction.</param>
/// <param name="Participants">The raw observed participant candidates before any identities are created.</param>
public sealed record InteractionFilterCandidate(InteractionType InteractionType, DataSourceKind SourceKind, string? Title, string? Description, IReadOnlyList<InteractionFilterParticipant> Participants);
