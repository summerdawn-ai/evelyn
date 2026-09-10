using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the evidence bundle used for one contact-attribution decision.
/// </summary>
/// <param name="Contact">The contact being reviewed.</param>
/// <param name="LinkedInIdentity">The LinkedIn identity whose source-created date anchors the window.</param>
/// <param name="LinkedInConnectionDateUtc">The normalized UTC start of the LinkedIn connection day.</param>
/// <param name="WindowStartUtc">The UTC start of the candidate-event window.</param>
/// <param name="WindowEndExclusiveUtc">The exclusive UTC end of the candidate-event window.</param>
/// <param name="CandidateEvents">The visible calendar events in the window.</param>
public sealed record ContactAttributionContext(ContactEntity Contact, ContactIdentityEntity LinkedInIdentity, string LinkedInConnectionDateUtc, string WindowStartUtc,
    string WindowEndExclusiveUtc, IReadOnlyList<InteractionEntity> CandidateEvents);
