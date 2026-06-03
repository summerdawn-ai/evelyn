using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Clean;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Enrich;

namespace Summerdawn.Evelyn.Tests.Enrich;

public sealed class ContactPromptBuilderTests
{
    private readonly ContactPromptBuilder builder = new();

    [Fact]
    public void BuildEnrichmentPrompt_WithNotesAndProfile_IncludesBothSources()
    {
        ContactRecord contact = new(
            "contact-1",
            "Provisional",
            "OutlookContact",
            "Alice Example",
            "Alice",
            "Example",
            "Example Corp",
            "Founder",
            null,
            null,
            null,
            null,
            null,
            "2025-01-01T00:00:00Z",
            "2025-01-01T00:00:00Z");
        ContactIdentityRecord linkedInIdentity = new(
            "identity-1",
            "contact-1",
            "LinkedInProfileUrl",
            "https://www.linkedin.com/in/alice-example",
            "LinkedInConnection",
            true,
            1.0,
            "seed",
            "2025-01-01T00:00:00Z");

        var context = new ContactEnrichmentContext(
            ContactRecordWithIdentities.Create(contact, [linkedInIdentity]),
            new RawContactRecord(
                "outlook-1",
                "Alice Example",
                "Alice",
                "Example",
                "Example Corp",
                "Founder",
                "Met through the local AI meetup. Interested in applied ML tooling.",
                null,
                null,
                null,
                null,
                null,
                null,
                null),
            new RawLinkedInConnectionRecord(
                "https://www.linkedin.com/in/alice-example",
                "Alice",
                "Example",
                "Alice Example",
                "Example Corp",
                "Founder",
                "2024-03-04",
                null),
            new LinkedInProfile(
                "https://www.linkedin.com/in/alice-example",
                "Founder at Example Corp",
                "Building developer tools for applied AI teams.",
                "Zurich, Switzerland",
                "Software",
                [
                    new LinkedInPosition(
                        "Example Corp",
                        "Founder",
                        "Building AI tooling for software teams.",
                        "Zurich",
                        "2022-01",
                        null),
                ]));

        string prompt = builder.BuildEnrichmentPrompt(context);

        Assert.Contains("Personal notes: Met through the local AI meetup. Interested in applied ML tooling.", prompt);
        Assert.Contains("Headline: Founder at Example Corp", prompt);
        Assert.Contains("Employment history:", prompt);
        Assert.Contains("2022-01 - present", prompt);
        Assert.Contains("Building AI tooling for software teams.", prompt);
    }
}
