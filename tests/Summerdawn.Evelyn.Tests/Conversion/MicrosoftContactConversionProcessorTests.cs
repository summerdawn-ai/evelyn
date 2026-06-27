using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Conversion;


public sealed class MicrosoftContactConversionProcessorTests
{
    [Fact]
    public void ConvertContacts_WithMicrosoftContact_PreservesMicrosoftSeedData()
    {
        var converter = new MicrosoftContactConversionProcessor();
        MicrosoftContactRecord[] contacts =
        [
            new(
                "microsoft-1",
                "Alice Example",
                "Alice",
                "Example",
                "Example Ventures",
                "Founder",
                "Imported note from Microsoft.",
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
        var microsoftIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.MicrosoftContactId);
        Assert.Equal("Alice Example", microsoftIdentity.DisplayName);
        var note = Assert.Single(contact.Notes);
        Assert.Equal(NoteType.ImportedNote, note.Type);
        Assert.Equal(DataSourceKind.MicrosoftContact, note.SourceKind);
        Assert.Equal(DataSourceMethod.Deterministic, note.SourceMethod);
        Assert.Equal("Imported note from Microsoft.", note.Text);
    }

    [Fact]
    public void ConvertContacts_WithUppercaseEmailIdentity_StoresLowercaseEmail()
    {
        var converter = new MicrosoftContactConversionProcessor();
        MicrosoftContactRecord[] contacts =
        [
            new(
                "microsoft-1",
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
        var converter = new MicrosoftContactConversionProcessor();
        MicrosoftContactRecord[] contacts =
        [
            new(
                "microsoft-1",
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
        Assert.Equal("ContactId=microsoft-1;EmailAddress=alice.example@example.com", identity.SourceReference);
    }

    [Fact]
    public void ConvertContacts_WithMicrosoftContact_PopulatesSourceCreatedUtcOnlyForMicrosoftContactIdentity()
    {
        var converter = new MicrosoftContactConversionProcessor();
        MicrosoftContactRecord[] contacts =
        [
            new(
                "microsoft-1",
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
        var microsoftIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.MicrosoftContactId);
        var emailIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.EmailAddress);
        Assert.Equal(DateTime.ParseAsUtc("2025-01-01T00:00:00Z"), microsoftIdentity.SourceCreatedUtc);
        Assert.Null(emailIdentity.SourceCreatedUtc);
    }

    [Fact]
    public void ConvertContacts_WithCategories_CreatesImportedTagNotes()
    {
        var converter = new MicrosoftContactConversionProcessor();
        MicrosoftContactRecord[] contacts =
        [
            new(
                "microsoft-1",
                "Alice Example",
                "Alice",
                "Example",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                """["recruiter","investor"]""",
                null),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        var tags = contact.Notes.Where(note => note.Type == NoteType.ImportedTag).OrderBy(note => note.Text).ToArray();
        Assert.Equal(2, tags.Length);
        Assert.Equal("investor", tags[0].Text);
        Assert.Equal("recruiter", tags[1].Text);
        Assert.All(tags, tag =>
        {
            Assert.Equal(DataSourceKind.MicrosoftContact, tag.SourceKind);
            Assert.Equal(DataSourceMethod.Deterministic, tag.SourceMethod);
        });
    }

    [Fact]
    public void ConvertContacts_WithCategoriesAndNotes_CreatesBothImportedTagAndImportedNoteRows()
    {
        var converter = new MicrosoftContactConversionProcessor();
        MicrosoftContactRecord[] contacts =
        [
            new(
                "microsoft-1",
                "Alice Example",
                "Alice",
                "Example",
                null,
                null,
                "Interesting person.",
                null,
                null,
                null,
                null,
                """["recruiter"]""",
                null),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        Assert.Single(contact.Notes, note => note.Type == NoteType.ImportedNote);
        Assert.Single(contact.Notes, note => note.Type == NoteType.ImportedTag);
    }

    [Fact]
    public void ConvertContacts_WithEmptyCategories_CreatesNoTagNotes()
    {
        var converter = new MicrosoftContactConversionProcessor();
        MicrosoftContactRecord[] contacts =
        [
            new(
                "microsoft-1",
                "Alice Example",
                "Alice",
                "Example",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                "[]",
                null),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        Assert.DoesNotContain(contact.Notes, note => note.Type == NoteType.ImportedTag);
    }

    [Fact]
    public void ConvertContacts_WithMobilePhone_CreatesPhoneNumberIdentity()
    {
        var converter = new MicrosoftContactConversionProcessor();
        MicrosoftContactRecord[] contacts =
        [
            new(
                "microsoft-1",
                "Alice Example",
                "Alice",
                "Example",
                null,
                null,
                null,
                "+41791234567",
                null,
                null,
                null,
                null,
                null),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        var phoneIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.PhoneNumber);
        Assert.Equal("+41791234567", phoneIdentity.Value);
        Assert.Equal(DataSourceKind.MicrosoftContact, phoneIdentity.SourceKind);
        Assert.Equal(DataSourceMethod.Deterministic, phoneIdentity.SourceMethod);
        Assert.Equal("ContactId=microsoft-1;PhoneNumber=+41791234567", phoneIdentity.SourceReference);
    }

    [Fact]
    public void ConvertContacts_WithHomePhonesJson_CreatesPhoneNumberIdentitiesFromArray()
    {
        var converter = new MicrosoftContactConversionProcessor();
        MicrosoftContactRecord[] contacts =
        [
            new(
                "microsoft-1",
                "Alice Example",
                "Alice",
                "Example",
                null,
                null,
                null,
                null,
                null,
                """["+41441234567","+41442345678"]""",
                null,
                null,
                null),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        var phoneIdentities = contact.Identities.Where(identity => identity.Type == ContactIdentityType.PhoneNumber).ToArray();
        Assert.Equal(2, phoneIdentities.Length);
        Assert.Contains(phoneIdentities, identity => identity.Value == "+41441234567");
        Assert.Contains(phoneIdentities, identity => identity.Value == "+41442345678");
    }

    [Fact]
    public void ConvertContacts_WithMobileAndHomePhones_DeduplicatesIdenticalNumbers()
    {
        var converter = new MicrosoftContactConversionProcessor();
        MicrosoftContactRecord[] contacts =
        [
            new(
                "microsoft-1",
                "Alice Example",
                "Alice",
                "Example",
                null,
                null,
                null,
                "+41791234567",
                null,
                """["+41791234567"]""",
                null,
                null,
                null),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.PhoneNumber);
    }

    [Fact]
    public void ConvertContacts_WithBusinessPhonesOnly_CreatesNoPhoneNumberIdentities()
    {
        var converter = new MicrosoftContactConversionProcessor();
        MicrosoftContactRecord[] contacts =
        [
            new(
                "microsoft-1",
                "Alice Example",
                "Alice",
                "Example",
                null,
                null,
                null,
                null,
                """["+41441234567"]""",
                null,
                null,
                null,
                null),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        Assert.DoesNotContain(contact.Identities, identity => identity.Type == ContactIdentityType.PhoneNumber);
    }

}
