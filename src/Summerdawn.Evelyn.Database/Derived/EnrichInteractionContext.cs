using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// An interaction loaded for enrichment, including its already linked contacts.
/// </summary>
/// <param name="Interaction">
/// The interaction row to enrich.
/// </param>
/// <param name="LinkedContactNames">
/// The display names of contacts already linked to the interaction.
/// </param>
/// <param name="LinkedContactIds">
/// The identifiers of contacts already linked to the interaction.
/// </param>
public sealed record EnrichInteractionContext(
    InteractionEntity Interaction, IReadOnlyList<string> LinkedContactNames, IReadOnlyList<string> LinkedContactIds);
