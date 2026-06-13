using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Convert;

public sealed class ContactSourceAttributeBuilderTests
{
    [Fact]
    public void Build_WithOutlookAndLinkedInIdentity_ReturnsDateAttributesForBothSources()
    {
        var converter = new ContactConverter();
        var builder = new ContactSourceAttributeBuilder();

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
                "[\"alice@example.com\"]", null, "2025-01-01T00:00:00Z", "2025-01-01T00:00:00Z"),
        ];

        RawLinkedInConnectionRecord[] linkedInConnections =
        [
            new(
                "https://www.linkedin.com/in/alice-example", "Alice", "Example", "Alice Example", "Example Ventures",
                "Founder", "2025-01-10", "alice@example.com"),
        ];

        var convertedContacts = converter.Convert(contacts, linkedInConnections);

        var attributes = builder.Build(convertedContacts);

        Assert.Contains(
            attributes,
            item =>
                item.Type == AttributeType.Date
                && item.Relation == "outlook-contact-created-on"
                && item.Value == "2025-01-01"
                && item.Stability == AttributeStability.Permanent
                && item.SourceKind == DataSourceKind.OutlookContact
                && item.SourceMethod == DataSourceMethod.Deterministic);
        Assert.Contains(
            attributes,
            item =>
                item.Type == AttributeType.Date
                && item.Relation == "linkedin-connected-on"
                && item.Value == "2025-01-10"
                && item.ObservedUtc == new DateTime(2025, 1, 10, 0, 0, 0, DateTimeKind.Utc)
                && item.SourceKind == DataSourceKind.LinkedInConnection
                && item.SourceMethod == DataSourceMethod.Deterministic);
    }
}
