namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Specifies the normalized kind of contact identity stored on a contact.
/// </summary>
public enum ContactIdentityType
{
    /// <summary>
    /// Specifies the immutable identifier imported from an Outlook contact row.
    /// </summary>
    OutlookContactId,

    /// <summary>
    /// Specifies an email-address identity.
    /// </summary>
    EmailAddress,

    /// <summary>
    /// Specifies a LinkedIn profile URL identity.
    /// </summary>
    LinkedInProfileUrl,
}
