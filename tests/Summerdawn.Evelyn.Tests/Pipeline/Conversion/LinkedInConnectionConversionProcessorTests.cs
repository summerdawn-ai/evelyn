using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Conversion;

namespace Summerdawn.Evelyn.Tests.Pipeline.Conversion;

public sealed class LinkedInConnectionConversionProcessorTests
{
    [Fact]
    public void ConvertLinkedInConnections_WithLinkedInOnlyContact_CreatesStandaloneUnresolvedIdentity()
    {
        var processor = new LinkedInConnectionConversionProcessor();

        var result = processor.ConvertLinkedInConnections([new LinkedInConnectionRecord(
            "https://www.linkedin.com/in/bob-example",
            "Bob",
            "Example",
            "Bob Example",
            "Example Ventures",
            "Founder",
            DateOnly.Parse("2025-01-10"),
            null)]);

        var identity = Assert.Single(result);
        Assert.Null(identity.ContactId);
        Assert.Equal("Bob Example", identity.DisplayName);
        Assert.Equal(ContactIdentityType.LinkedInProfileUrl, identity.Type);
        Assert.Equal("https://www.linkedin.com/in/bob-example", identity.Value);
        Assert.Equal(DataSourceKind.LinkedInConnection, identity.SourceKind);
    }

    [Fact]
    public void ConvertLinkedInConnections_WithLinkedInConnection_PopulatesSourceCreatedUtcOnStandaloneIdentity()
    {
        var processor = new LinkedInConnectionConversionProcessor();

        var result = processor.ConvertLinkedInConnections([new LinkedInConnectionRecord(
            "https://www.linkedin.com/in/alice-example",
            "Alice",
            "Example",
            "Alice Example",
            "Example Ventures",
            "Founder",
            DateOnly.Parse("2025-01-10"),
            "alice@example.com")]);

        var identity = Assert.Single(result);
        Assert.Equal(DateTime.ParseAsUtc("2025-01-10T00:00:00Z"), identity.SourceCreatedUtc);
    }
}
