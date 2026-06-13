using System.Globalization;

using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Builds deterministic source date attributes from converted contacts and their source identities.
/// </summary>
public sealed class ContactSourceAttributeBuilder
{
    /// <summary>
    /// Builds contact source date attributes for the supplied converted contacts.
    /// </summary>
    /// <param name="contacts">The converted contacts.</param>
    /// <returns>
    /// The contact attributes that record each contact source date, one per Outlook or LinkedIn identity.
    /// </returns>
    public IReadOnlyList<ContactAttributeEntity> Build(IReadOnlyCollection<ConvertedContact> contacts)
    {
        var attributes = new List<ContactAttributeEntity>();

        foreach (var contact in contacts.OrderBy(item => item.Contact.Id, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var identity in contact.Identities
                .Where(identity => identity.Identity.Type is ContactIdentityType.OutlookContactId or ContactIdentityType.LinkedInProfileUrl)
                .OrderBy(identity => identity.Identity.Type)
                .ThenBy(identity => identity.Identity.Value, StringComparer.Ordinal))
            {
                var attribute = CreateAttribute(contact.Contact, identity);
                if (attribute is not null)
                {
                    attributes.Add(attribute);
                }
            }
        }

        return attributes;
    }

    private static ContactAttributeEntity? CreateAttribute(ContactEntity contact, ConvertedContactIdentity identity)
    {
        string relation;
        string evidence;

        switch (identity.Identity.Type)
        {
            case ContactIdentityType.OutlookContactId:
                relation = "outlook-contact-created-on";
                evidence = "Outlook contact creation date imported from source.";
                break;

            case ContactIdentityType.LinkedInProfileUrl:
                relation = "linkedin-connected-on";
                evidence = "LinkedIn connection date imported from source.";
                break;

            default:
                return null;
        }

        // Extract the date-only portion (YYYY-MM-DD) from the full ISO timestamp.
        string dateValue = identity.SourceObservedUtc.Length >= 10
            ? identity.SourceObservedUtc[..10]
            : identity.SourceObservedUtc;

        return new ContactAttributeEntity
        {
            Id = Guid.NewGuid().ToString("D"),
            ContactId = contact.Id,
            Type = AttributeType.Date,
            Value = dateValue,
            Relation = relation,
            ObservedUtc = DateOnly.ParseExact(dateValue, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            Stability = AttributeStability.Permanent,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = identity.Identity.Type == ContactIdentityType.OutlookContactId ? DataSourceKind.OutlookContact : DataSourceKind.LinkedInConnection,
            SourceConfidence = 1.0,
            SourceEvidence = evidence,
        };
    }
}
