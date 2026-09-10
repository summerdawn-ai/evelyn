using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the full evidence bundle used for one contact-rollup prompt.
/// </summary>
/// <param name="Contact">The current contact aggregate with its currently loaded rollup-owned rows.</param>
/// <param name="VisibleInteractions">The full visible interaction history currently linked to the contact.</param>
/// <param name="AggregatedInteractionAttributes">Grouped interaction attributes with occurrence counts.</param>
public sealed record ContactRollupContext(ContactEntity Contact, IReadOnlyList<InteractionEntity> VisibleInteractions,
    IReadOnlyList<InteractionAttributeAggregate> AggregatedInteractionAttributes);

