using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Conversion;

public sealed class ContactConversionProcessorTests
{
    [Fact]
    public void ConvertContacts_WithOutlookContact_PreservesOutlookSeedData()
    {
        var converter = new ContactConversionProcessor();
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
                "[\"alice@example.com\"]", null, null, DateTime.ParseAsUtc("2025-01-01T00:00:00Z"), DateTime.ParseAsUtc("2025-01-01T00:00:00Z")),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        Assert.True(Guid.TryParse(contact.Id, out _));
        Assert.True(contact.NeedsEnrichment);
        Assert.Null(contact.LastRollupUtc);
        var outlookIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.OutlookContactId);
        Assert.Equal("Alice Example", outlookIdentity.DisplayName);
        var note = Assert.Single(contact.Notes);
        Assert.Equal(NoteType.ImportedNote, note.Type);
        Assert.Equal(DataSourceKind.OutlookContact, note.SourceKind);
        Assert.Equal(DataSourceMethod.Deterministic, note.SourceMethod);
        Assert.Equal("Imported note from Outlook.", note.Text);
    }

    [Fact]
    public void ConvertContacts_WithUppercaseEmailIdentity_StoresLowercaseEmail()
    {
        var converter = new ContactConversionProcessor();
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
                "[\"Alice.Example@Example.COM\"]", null, null, DateTime.ParseAsUtc("2025-01-01T00:00:00Z"), DateTime.ParseAsUtc("2025-01-01T00:00:00Z")),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        var identity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.EmailAddress);
        Assert.Equal("alice.example@example.com", identity.Value);
        Assert.Equal("Alice Example", identity.DisplayName);
    }

    [Fact]
    public void ConvertContacts_WithGraphEmailAddressObjects_CreatesEmailIdentity()
    {
        var converter = new ContactConversionProcessor();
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
                """[{"name":"Alice Example","address":"Alice.Example@Example.COM"}]""", null, null, DateTime.ParseAsUtc("2025-01-01T00:00:00Z"), DateTime.ParseAsUtc("2025-01-01T00:00:00Z")),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        var identity = Assert.Single(contact.Identities, item => item.Type == ContactIdentityType.EmailAddress);
        Assert.Equal("alice.example@example.com", identity.Value);
        Assert.Equal("ContactId=outlook-1;EmailAddress=alice.example@example.com", identity.SourceReference);
    }

    [Fact]
    public void ConvertContacts_WithOutlookContact_PopulatesSourceCreatedUtcOnlyForOutlookContactIdentity()
    {
        var converter = new ContactConversionProcessor();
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
                "[\"alice@example.com\"]", null, null, DateTime.ParseAsUtc("2025-01-01T00:00:00Z"), DateTime.ParseAsUtc("2025-02-01T00:00:00Z")),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        var outlookIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.OutlookContactId);
        var emailIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.EmailAddress);
        Assert.Equal(DateTime.ParseAsUtc("2025-01-01T00:00:00Z"), outlookIdentity.SourceCreatedUtc);
        Assert.Null(emailIdentity.SourceCreatedUtc);
    }

}
