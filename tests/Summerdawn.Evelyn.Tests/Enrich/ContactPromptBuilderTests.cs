using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Enrich;

namespace Summerdawn.Evelyn.Tests.Enrich;

public sealed class ContactPromptBuilderTests
{
    private readonly ContactPromptBuilder builder = new();

    [Fact]
    public void BuildEnrichmentPrompt_WithNotesAndProfile_IncludesBothSources()
    {
        var context = new ContactEnrichmentContext(
            new ContactEntity
            {
                Id = "contact-1",
                ProcessingState = "Provisional",
                SourceKind = "OutlookContact",
                DisplayName = "Alice Example",
                GivenName = "Alice",
                FamilyName = "Example",
                PrimaryCompany = "Example Corp",
                PrimaryTitle = "Founder",
                Category = null,
                StrengthScore = null,
                StrengthLabel = null,
                Summary = null,
                Notes = null,
                CreatedUtc = "2025-01-01T00:00:00Z",
                LastUpdatedUtc = "2025-01-01T00:00:00Z",
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-1",
                        ContactId = "contact-1",
                        Kind = "LinkedInProfileUrl",
                        Value = "https://www.linkedin.com/in/alice-example",
                        SourceKind = "LinkedInConnection",
                        IsPrimary = true,
                        Confidence = 1.0,
                        Evidence = "seed",
                        CreatedUtc = "2025-01-01T00:00:00Z",
                    },
                ],
            },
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
