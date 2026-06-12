namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Specifies the source category that produced a derived note or attribute.
/// </summary>
public enum DataSourceKind
{
    User,
    OutlookContact,
    LinkedInConnection,
    EmailConversation,
    CalendarEvent,
    LinkedInConversation,
    ContactEnrichment,
    InteractionEnrichment,
}
