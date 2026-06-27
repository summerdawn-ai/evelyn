namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Specifies the Microsoft Graph resource to download.
/// </summary>
public enum MicrosoftDownloadResource
{
    /// <summary>
    /// Downloads contacts.
    /// </summary>
    Contacts,

    /// <summary>
    /// Downloads email messages.
    /// </summary>
    Email,

    /// <summary>
    /// Downloads calendar events via the Graph <c>/calendarView</c> endpoint.
    /// </summary>
    CalendarView,
}
