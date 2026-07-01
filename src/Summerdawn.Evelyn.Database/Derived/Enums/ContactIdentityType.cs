namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Specifies the type of a contact identity.
/// </summary>
/// <remarks>
/// A contact identity is a specific, concrete way to identify a person — such as an email
/// address, a profile URL, or a name that appears in source data. Multiple identities of
/// different types can be associated with the same contact, and each identity carries its
/// own provenance. An identity with a null <c>ContactId</c> has not yet been resolved
/// to a contact.
/// </remarks>
public enum ContactIdentityType
{
    /// <summary>
    /// Specifies an identity based on a Microsoft contact.
    /// The value is the immutable contact ID assigned by Microsoft.
    /// </summary>
    MicrosoftContactId,

    /// <summary>
    /// Specifies an identity representing a LinkedIn connection, identified by the
    /// person's LinkedIn profile URL.
    /// </summary>
    LinkedInProfileUrl,

    /// <summary>
    /// Specifies an identity identified by an email address.
    /// The value is the canonicalized lowercase email address with no surrounding whitespace.
    /// </summary>
    EmailAddress,

    /// <summary>
    /// Specifies an identity based on a phone number imported from a source contact.
    /// The value is the canonicalized E.164-style phone number with no whitespace or formatting characters.
    /// </summary>
    PhoneNumber,

    /// <summary>
    /// Specifies an identity representing how a participant appeared in an interaction.
    /// The value is the participant email address, while <c>DisplayName</c> preserves the
    /// source-era participant label that accompanied that address.
    /// </summary>
    InteractionParticipant,

    /// <summary>
    /// Specifies an identity defined by a name mentioned in interaction source data.
    /// The value is the name as it appeared in the source interaction.
    /// </summary>
    InteractionMention,
}
