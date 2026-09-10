namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Specifies the Microsoft Graph resource to import.
/// </summary>
public enum MicrosoftImportResource
{
    /// <summary>
    /// Imports contacts.
    /// </summary>
    Contacts,

    /// <summary>
    /// Imports email messages.
    /// </summary>
    Email,

    /// <summary>
    /// Imports calendar events.
    /// </summary>
    Calendar,
}
