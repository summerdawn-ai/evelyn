using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn;

/// <summary>
/// Represents the parsed components of one canonical source reference.
/// </summary>
/// <param name="SourceKind">The source kind that owns the reference format.</param>
/// <param name="Primary">The primary source identifier for this reference.</param>
/// <param name="Value">The optional secondary value for contact-scoped identity references.</param>
/// <param name="First">The optional first timestamp boundary encoded in conversation references.</param>
/// <param name="Last">The optional last timestamp boundary encoded in conversation references.</param>
public sealed record ParsedSourceReference(DataSourceKind SourceKind, string Primary, string? Value = null, string? First = null, string? Last = null)
{
    /// <summary>
    /// Gets the source conversation identifier for email or LinkedIn conversations.
    /// </summary>
    public string? ConversationId =>
        SourceKind is DataSourceKind.EmailConversation or DataSourceKind.LinkedInConversation
            ? Primary
            : null;

    /// <summary>
    /// Gets the source event identifier for calendar events.
    /// </summary>
    public string? EventId => SourceKind == DataSourceKind.CalendarEvent ? Primary : null;

    /// <summary>
    /// Gets the source contact identifier for Microsoft-contact derived rows.
    /// </summary>
    public string? ContactId => SourceKind == DataSourceKind.MicrosoftContact ? Primary : null;

    /// <summary>
    /// Gets the source profile URL for LinkedIn-connection derived rows.
    /// </summary>
    public string? ProfileUrl => SourceKind == DataSourceKind.LinkedInConnection ? Primary : null;

    /// <summary>
    /// Gets the secondary contact-identity value encoded in one Microsoft-contact identity reference.
    /// </summary>
    public string? SecondaryValue => Value;
}
