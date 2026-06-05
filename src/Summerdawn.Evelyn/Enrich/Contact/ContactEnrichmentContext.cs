using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Represents the full source bundle used to build one contact-enrichment prompt.
/// </summary>
/// <param name="Contact">
/// The derived contact row being enriched.
/// </param>
/// <param name="RawOutlookContact">
/// The matching raw Outlook contact, when one exists.
/// </param>
/// <param name="RawLinkedInConnection">
/// The matching raw LinkedIn connection, when one exists.
/// </param>
/// <param name="LinkedInProfile">
/// The cached or fetched public LinkedIn profile, when one exists.
/// </param>
public sealed record ContactEnrichmentContext(
    ContactEntity Contact, RawContactRecord? RawOutlookContact, RawLinkedInConnectionRecord? RawLinkedInConnection,
    LinkedInProfile? LinkedInProfile);
