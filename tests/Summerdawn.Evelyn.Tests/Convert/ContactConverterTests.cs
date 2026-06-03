using Summerdawn.Evelyn.Convert;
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
                null,
                null,
                null,
                null,
                "[\"alice@example.com\"]",
                null,
                "2025-01-01T00:00:00Z",
                "2025-01-01T00:00:00Z"),
        ];

        RawLinkedInConnectionRecord[] linkedInConnections =
        [
            new(
                "https://www.linkedin.com/in/alice-example",
                "Alice",
                "Example",
                "Alice Example",
                "Example Ventures",
                "Founder",
                "2025-01-10",
                "alice@example.com"),
        ];

        var result = converter.Convert(contacts, linkedInConnections);

        var contact = Assert.Single(result);
        Assert.Equal("Outlook:outlook-1", contact.Contact.Id);
        Assert.Contains(contact.Identities, identity => identity.Identity.Kind == "LinkedInProfileUrl");
    }
}
