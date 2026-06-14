using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Conversion;

public sealed class ContactConverterTests
{
    [Fact]
    public void Convert_WithMatchingLinkedInConnection_MergesIntoExistingOutlookContact()
    {
        var converter = new ContactConverter();
        ContactRecord[] contacts =
        [
            new(
                "outlook-1",
                "Alice Example",
                "Alice",
                "Example",
                "Example Ventures",
                "Founder",
                "Imported note from Outlook.",
                null,
                null,
                null,
                "[\"alice@example.com\"]", null, "2025-01-01T00:00:00Z", "2025-01-01T00:00:00Z"),
        ];

        LinkedInConnectionRecord[] linkedInConnections =
        [
            new(
                "https://www.linkedin.com/in/alice-example", "Alice", "Example", "Alice Example", "Example Ventures",
                "Founder", "2025-01-10", "alice@example.com"),
        ];

        var result = converter.Convert(contacts, linkedInConnections);

        var contact = Assert.Single(result);
        Assert.True(Guid.TryParse(contact.Contact.Id, out _));
        Assert.True(contact.Contact.NeedsEnrichment);
        Assert.False(contact.Contact.NeedsDeduplication);
        Assert.False(contact.Contact.NeedsRollup);
        Assert.Contains(contact.Identities, identity => identity.Identity.Type == ContactIdentityType.LinkedInProfileUrl);
        var note = Assert.Single(contact.Contact.Notes);
        Assert.Equal(NoteType.ImportedNote, note.Type);
        Assert.Equal(DataSourceKind.OutlookContact, note.SourceKind);
        Assert.Equal(DataSourceMethod.Deterministic, note.SourceMethod);
        Assert.Equal("Imported note from Outlook.", note.Text);
    }

    [Fact]
    public void Convert_WithLinkedInOnlyContact_CreatesImportedContactNeedingEnrichmentButNotDeduplication()
    {
        var converter = new ContactConverter();

        var result = converter.Convert([], [new RawLinkedInConnectionRecord(
            "https://www.linkedin.com/in/bob-example",
            "Bob",
            "Example",
            "Bob Example",
            "Example Ventures",
            "Founder",
            "2025-01-10",
            null)]);

        var contact = Assert.Single(result);
        Assert.Equal(DataSourceKind.LinkedInConnection, contact.Contact.SourceKind);
        Assert.True(contact.Contact.NeedsEnrichment);
        Assert.False(contact.Contact.NeedsDeduplication);
        Assert.False(contact.Contact.NeedsRollup);
    }

    [Fact]
    public void Convert_WithLinkedInCredentials_StripsPostNominalSuffixes()
    {
        var converter = new ContactConverter();

        LinkedInConnectionRecord[] linkedInConnections =
        [
            new(
                "https://www.linkedin.com/in/ella-dehghani",
                "Ella",
                "Dehghani, Dr. Sc.",
                "Ella Dehghani, Dr. Sc.",
                "EllaVates",
                "Helvetia Preventive Initiative",
                "2025-01-10",
                null),
        ];

        var result = converter.Convert([], linkedInConnections);

        var contact = Assert.Single(result).Contact;
        Assert.Equal("Ella Dehghani", contact.DisplayName);
        Assert.Equal("Ella", contact.GivenName);
        Assert.Equal("Dehghani", contact.FamilyName);
    }

    [Fact]
    public void Convert_WithUppercaseEmailIdentity_StoresLowercaseEmail()
    {
        var converter = new ContactConverter();
        ContactRecord[] contacts =
        [
            new(
                "outlook-1",
                "Alice Example",
                "Alice",
                "Example",
                null,
                null,
                null,
                null,
                null,
                null,
                "[\"Alice.Example@Example.COM\"]", null, "2025-01-01T00:00:00Z", "2025-01-01T00:00:00Z"),
        ];

        var result = converter.Convert(contacts, []);

        var contact = Assert.Single(result);
        var identity = Assert.Single(contact.Identities, identity => identity.Identity.Type == ContactIdentityType.EmailAddress);
        Assert.Equal("alice.example@example.com", identity.Identity.Value);
    }
}
