namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents the source bundle used by convert and enrich workflows.
/// </summary>
/// <param name="Contacts">The raw Outlook contacts.</param>
/// <param name="LinkedInConnections">The raw LinkedIn connections.</param>
/// <param name="LinkedInMessages">The raw LinkedIn inbox messages.</param>
/// <param name="EmailMessages">The raw email messages.</param>
/// <param name="CalendarEvents">The raw calendar events.</param>
public sealed record EnrichmentSnapshot(IReadOnlyList<ContactRecord> Contacts, IReadOnlyList<LinkedInConnectionRecord> LinkedInConnections, IReadOnlyList<LinkedInMessageRecord> LinkedInMessages, IReadOnlyList<EmailMessageRecord> EmailMessages, IReadOnlyList<CalendarEventRecord> CalendarEvents);
