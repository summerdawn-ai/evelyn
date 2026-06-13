using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Convert;

public sealed class ContactConverterTests
{
    [Fact]
    public void Convert_WithMatchingLinkedInConnection_MergesIntoExistingOutlookContact()
    {
        var converter = new ContactConverter();
        RawContactRecord[] contacts =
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

        RawLinkedInConnectionRecord[] linkedInConnections =
        [
            new(
                "https://www.linkedin.com/in/alice-example", "Alice", "Example", "Alice Example", "Example Ventures",
                "Founder", "2025-01-10", "alice@example.com"),
        ];

        var result = converter.Convert(contacts, linkedInConnections);

        var contact = Assert.Single(result);
        Assert.True(Guid.TryParse(contact.Contact.Id, out _));
        Assert.Contains(contact.Identities, identity => identity.Identity.Type == ContactIdentityType.LinkedInProfileUrl);
        var note = Assert.Single(contact.Contact.Notes);
        Assert.Equal(NoteType.ImportedNote, note.Type);
        Assert.Equal(DataSourceKind.OutlookContact, note.SourceKind);
        Assert.Equal(DataSourceMethod.Deterministic, note.SourceMethod);
        Assert.Equal("Imported note from Outlook.", note.Text);
    }
}
