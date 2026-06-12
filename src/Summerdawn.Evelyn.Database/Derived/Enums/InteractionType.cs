namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Specifies the normalized kind of derived interaction stored in the graph.
/// </summary>
public enum InteractionType
{
    /// <summary>
    /// Specifies an interaction built from an email conversation.
    /// </summary>
    EmailConversation,

    /// <summary>
    /// Specifies an interaction built from a LinkedIn conversation.
    /// </summary>
    LinkedInConversation,

    /// <summary>
    /// Specifies an interaction built from a calendar event.
    /// </summary>
    CalendarEvent,
}
