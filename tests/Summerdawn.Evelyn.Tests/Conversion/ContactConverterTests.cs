using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Conversion;

public sealed class ContactConverterTests
{
    [Fact]
    public void ConvertContacts_WithOutlookContact_PreservesOutlookSeedData()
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

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        Assert.True(Guid.TryParse(contact.Id, out _));
        Assert.True(contact.NeedsEnrichment);
        Assert.False(contact.NeedsRollup);
        var outlookIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.OutlookContactId);
        Assert.Equal("Alice Example", outlookIdentity.DisplayName);
        Assert.False(outlookIdentity.NeedsDeduplication);
        var note = Assert.Single(contact.Notes);
        Assert.Equal(NoteType.ImportedNote, note.Type);
        Assert.Equal(DataSourceKind.OutlookContact, note.SourceKind);
        Assert.Equal(DataSourceMethod.Deterministic, note.SourceMethod);
        Assert.Equal("Imported note from Outlook.", note.Text);
    }

    [Fact]
    public void ConvertLinkedInIdentities_WithLinkedInOnlyContact_CreatesStandaloneUnresolvedIdentity()
    {
        var converter = new ContactConverter();

        var result = converter.ConvertLinkedInIdentities([new LinkedInConnectionRecord(
            "https://www.linkedin.com/in/bob-example",
            "Bob",
            "Example",
            "Bob Example",
            "Example Ventures",
            "Founder",
            "2025-01-10",
            null)]);

        var identity = Assert.Single(result);
        Assert.Null(identity.ContactId);
        Assert.Equal("Bob Example", identity.DisplayName);
        Assert.Equal(ContactIdentityType.LinkedInProfileUrl, identity.Type);
        Assert.Equal("https://www.linkedin.com/in/bob-example", identity.Value);
        Assert.Equal(DataSourceKind.LinkedInConnection, identity.SourceKind);
        Assert.True(identity.NeedsDeduplication);
    }

    [Fact]
    public void ConvertLinkedInIdentities_WithLinkedInCredentials_StripsPostNominalSuffixes()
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

        var result = converter.ConvertLinkedInIdentities(linkedInConnections);

        var identity = Assert.Single(result);
        Assert.Equal("Ella Dehghani", identity.DisplayName);
    }

    [Fact]
    public void ConvertContacts_WithUppercaseEmailIdentity_StoresLowercaseEmail()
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

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        var identity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.EmailAddress);
        Assert.Equal("alice.example@example.com", identity.Value);
        Assert.Equal("Alice Example", identity.DisplayName);
    }

    [Fact]
    public void ConvertContacts_WithOutlookContact_PopulatesSourceCreatedUtcOnlyForOutlookContactIdentity()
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
                "[\"alice@example.com\"]", null, "2025-01-01T00:00:00Z", "2025-02-01T00:00:00Z"),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        var outlookIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.OutlookContactId);
        var emailIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.EmailAddress);
        Assert.Equal("2025-01-01T00:00:00Z", outlookIdentity.SourceCreatedUtc);
        Assert.Null(emailIdentity.SourceCreatedUtc);
    }

    [Fact]
    public void ConvertLinkedInIdentities_WithLinkedInConnection_PopulatesSourceCreatedUtcOnStandaloneIdentity()
    {
        var converter = new ContactConverter();

        var result = converter.ConvertLinkedInIdentities([new LinkedInConnectionRecord(
            "https://www.linkedin.com/in/alice-example",
            "Alice",
            "Example",
            "Alice Example",
            "Example Ventures",
            "Founder",
            "2025-01-10",
            "alice@example.com")]);

        var identity = Assert.Single(result);
        Assert.Equal("2025-01-10T00:00:00Z", identity.SourceCreatedUtc);
    }
}
