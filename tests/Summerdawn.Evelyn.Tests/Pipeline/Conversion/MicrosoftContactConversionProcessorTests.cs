using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Conversion;

namespace Summerdawn.Evelyn.Tests.Pipeline.Conversion;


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
        Assert.Equal("Alice Example", contact.DisplayName);
        Assert.Equal("Alice", contact.GivenName);
        Assert.Equal("Example", contact.FamilyName);
        Assert.Equal("Example Ventures", contact.PrimaryCompany);
        Assert.Equal("Founder", contact.PrimaryTitle);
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
    public void ConvertContacts_WithGraphEmailAddressObjects_StoresLowercaseEmailIdentityValue()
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
                """[{"name":"Alice Example","address":"alice@example.com"}]""", null, null, DateTime.ParseAsUtc("2025-01-01T00:00:00Z"), DateTime.ParseAsUtc("2025-02-01T00:00:00Z")),
        ];

        var result = converter.ConvertContacts(contacts);

        var contact = Assert.Single(result);
        var microsoftIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.MicrosoftContactId);
        var emailIdentity = Assert.Single(contact.Identities, identity => identity.Type == ContactIdentityType.EmailAddress);
        Assert.Equal(DateTime.ParseAsUtc("2025-01-01T00:00:00Z"), microsoftIdentity.SourceCreatedUtc);
        Assert.Null(emailIdentity.SourceCreatedUtc);
    }

    [Fact]
    public void ConvertContacts_WithCategories_CreatesImportedLabelAttributes()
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
        var attributes = contact.Attributes.Where(attribute => attribute.Type == AttributeType.ImportedLabel).OrderBy(attribute => attribute.Value).ToArray();
        Assert.Equal(2, attributes.Length);
        Assert.Equal("investor", attributes[0].Value);
        Assert.Equal("recruiter", attributes[1].Value);
        Assert.All(attributes, attribute =>
        {
            Assert.Equal("has-a", attribute.Relation);
            Assert.Equal(AttributeStability.Durable, attribute.Stability);
            Assert.Equal(DataSourceKind.MicrosoftContact, attribute.SourceKind);
            Assert.Equal(DataSourceMethod.Deterministic, attribute.SourceMethod);
        });
    }

    [Fact]
    public void ConvertContacts_WithCategoriesAndNotes_CreatesBothImportedAttributeAndImportedNoteRows()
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
        Assert.Single(contact.Attributes, attribute => attribute.Type == AttributeType.ImportedLabel);
    }

    [Fact]
    public void ConvertContacts_WithEmptyCategories_CreatesNoImportedLabelAttributes()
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
        Assert.DoesNotContain(contact.Attributes, attribute => attribute.Type == AttributeType.ImportedLabel);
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
                "+41 79 123 45 67",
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
                """["+41 44 123 45 67","+41 44 234 56 78"]""",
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
                "+41 79 123 45 67",
                null,
                """["+41 79 123 45 67"]""",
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
                """["0041 44 123 45 67"]""",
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
