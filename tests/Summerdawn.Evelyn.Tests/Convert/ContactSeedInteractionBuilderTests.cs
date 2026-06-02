using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Clean;

namespace Summerdawn.Evelyn.Tests.Convert;

public sealed class ContactSeedInteractionBuilderTests
{
    [Fact]
    public void Build_WithOutlookAndLinkedInIdentity_ReturnsSeedInteractionsForBothSources()
    {
        var converter = new ContactConverter();
        var builder = new ContactSeedInteractionBuilder();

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

        var convertedContacts = converter.Convert(contacts, linkedInConnections);

        var interactions = builder.Build(convertedContacts);

        Assert.Equal(2, interactions.Count);
        Assert.Contains(interactions, item => item.Type == "OutlookContactCreated" && item.SourceReference == "OutlookContact:ContactId=outlook-1");
        Assert.Contains(interactions, item => item.Type == "LinkedInConnectionCreated" && item.SourceReference == "LinkedInConnection:ProfileUrl=https://www.linkedin.com/in/alice-example");
        Assert.Contains(interactions, item => item.Type == "LinkedInConnectionCreated" && item.StartedAtUtc == "2025-01-10T00:00:00Z");
    }
}
