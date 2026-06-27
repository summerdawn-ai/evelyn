using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Conversion;

public sealed class SourceReferenceCodecTests
{
    [Theory]
    [MemberData(nameof(CanonicalCases))]
    public void ParseAndBuild_WithCanonicalSourceReference_RoundTripsExactly(DataSourceKind sourceKind, string sourceReference)
    {
        var parsed = SourceReferenceCodec.TryParse(sourceKind, sourceReference);

        Assert.NotNull(parsed);
        Assert.Equal(sourceReference, SourceReferenceCodec.Build(parsed!));

        var reparsed = SourceReferenceCodec.TryParse(sourceKind, SourceReferenceCodec.Build(parsed!));

        Assert.NotNull(reparsed);
        Assert.Equal(parsed, reparsed);
    }

    [Fact]
    public void Build_WithCanonicalContactReferences_UsesStrictCurrentFormats()
    {
        Assert.Equal(
            "ContactId=AAkALgAAAAAAHYQDEapmEc2byACqAC-EWg0AUWo31Kw4i0CqV2CnpLP16gAAAAX9-QAA",
            SourceReferenceCodec.Contact("AAkALgAAAAAAHYQDEapmEc2byACqAC-EWg0AUWo31Kw4i0CqV2CnpLP16gAAAAX9-QAA"));
        Assert.Equal(
            "ContactId=AAkALgAAAAAAHYQDEapmEc2byACqAC-EWg0AUWo31Kw4i0CqV2CnpLP16gAAAAX9rgAA;EmailAddress=peti@backyard.ch",
            SourceReferenceCodec.MicrosoftEmailIdentity(
                "AAkALgAAAAAAHYQDEapmEc2byACqAC-EWg0AUWo31Kw4i0CqV2CnpLP16gAAAAX9rgAA",
                "Peti@Backyard.ch"));
        Assert.Equal(
            "ProfileUrl=https://www.linkedin.com/in/alexageev",
            SourceReferenceCodec.LinkedInConnection("https://www.linkedin.com/in/alexageev"));
    }

    public static TheoryData<DataSourceKind, string> CanonicalCases() =>
        new()
        {
            {
                DataSourceKind.MicrosoftContact,
                "ContactId=AAkALgAAAAAAHYQDEapmEc2byACqAC-EWg0AUWo31Kw4i0CqV2CnpLP16gAAAAX9-QAA"
            },
            {
                DataSourceKind.MicrosoftContact,
                "ContactId=AAkALgAAAAAAHYQDEapmEc2byACqAC-EWg0AUWo31Kw4i0CqV2CnpLP16gAAAAX9rgAA;EmailAddress=peti@backyard.ch"
            },
            {
                DataSourceKind.LinkedInConnection,
                "ProfileUrl=https://www.linkedin.com/in/alexageev"
            },
            {
                DataSourceKind.CalendarEvent,
                "EventId=AAkALgAAAAAAHYQDEapmEc2byACqAC-EWg0AUWo31Kw4i0CqV2CnpLP16gAAAAYbfgAA"
            },
            {
                DataSourceKind.EmailConversation,
                "ConversationId=AAQkAGI5NTI1Yjg3LTRkNjQtNDQyNi04YTgxLTViZTFhYWY0Mzg0MwAQAA0clQ6IOs9InCWt69MdjRs=;First=2025-10-08T19:02:22.0000000Z;Last=2025-10-08T19:02:22.0000000Z"
            },
            {
                DataSourceKind.LinkedInConversation,
                "ConversationId=2-M2ZmMjU4ZDYtYzczOS00MDQyLTliN2ItOGI2MGFjNTk0MzExXzAxMA==;First=2024-07-02T10:01:02.0000000Z;Last=2024-07-02T10:01:02.0000000Z"
            },
        };
}
