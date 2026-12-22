using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the evidence and start time for one contact rollup.
/// </summary>
/// <param name="Contact">The contact with its identities and attributes.</param>
/// <param name="VisibleInteractions">All visible interactions in chronological order.</param>
/// <param name="CurrentRollupUtc">The UTC start time that determines the review period and becomes <see cref="ContactEntity.LastRollupUtc"/> on success.</param>
public sealed record ContactRollupContext(ContactEntity Contact, IReadOnlyList<InteractionEntity> VisibleInteractions, DateTime CurrentRollupUtc);
