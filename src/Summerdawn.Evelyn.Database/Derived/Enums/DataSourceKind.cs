namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Specifies the source category that produced a derived note or attribute.
/// </summary>
public enum DataSourceKind
{
    /// <summary>
    /// Specifies data entered directly by the user.
    /// </summary>
    User,

    /// <summary>
    /// Specifies data originating from a Microsoft contact.
    /// </summary>
    MicrosoftContact,

    /// <summary>
    /// Specifies data originating from a LinkedIn connection.
    /// </summary>
    LinkedInConnection,

    /// <summary>
    /// Specifies data originating from an email conversation.
    /// </summary>
    EmailConversation,

    /// <summary>
    /// Specifies data originating from a calendar event.
    /// </summary>
    CalendarEvent,

    /// <summary>
    /// Specifies data originating from a LinkedIn conversation.
    /// </summary>
    LinkedInConversation,

    /// <summary>
    /// Specifies data produced by contact enrichment.
    /// </summary>
    ContactEnrichment,

    /// <summary>
    /// Specifies data produced by interaction enrichment.
    /// </summary>
    InteractionEnrichment,

    /// <summary>
    /// Specifies data produced by contact rollup.
    /// </summary>
    ContactRollup,
}
