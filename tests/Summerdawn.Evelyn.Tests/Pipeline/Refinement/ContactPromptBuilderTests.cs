using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.Tests.Pipeline.Refinement;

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
                DisplayName = "Alice Example",
                GivenName = "Alice",
                FamilyName = "Example",
                PrimaryCompany = "Example Corp",
                PrimaryTitle = "Founder",
                NeedsEnrichment = true,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.MicrosoftContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Attributes =
                [
                    new ContactAttributeEntity
                    {
                        Id = "attribute-1",
                        ContactId = "contact-1",
                        Type = AttributeType.Topic,
                        Value = "Applied ML",
                        Relation = "interested-in",
                        Stability = AttributeStability.Durable,
                        SourceMethod = DataSourceMethod.Llm,
                        SourceKind = DataSourceKind.ContactEnrichment,
                        SourceConfidence = 0.9,
                        SourceEvidence = "seed",
                    },
                ],
                Notes =
                [
                    new ContactNoteEntity
                    {
                        Id = "note-1",
                        ContactId = "contact-1",
                        Type = NoteType.ProfileExcerpt,
                        Text = "Public profile says Alice builds developer tools.",
                        SourceMethod = DataSourceMethod.Llm,
                        SourceKind = DataSourceKind.ContactEnrichment,
                        SourceConfidence = 0.9,
                        SourceEvidence = "seed",
                    },
                ],
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-1",
                        ContactId = "contact-1",
                        Type = ContactIdentityType.LinkedInProfileUrl,
                        Value = "https://www.linkedin.com/in/alice-example",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.LinkedInConnection,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                    new ContactIdentityEntity
                    {
                        Id = "identity-2",
                        ContactId = "contact-1",
                        Type = ContactIdentityType.EmailAddress,
                        Value = "alice@example.com",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.MicrosoftContact,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                    new ContactIdentityEntity
                    {
                        Id = "identity-3",
                        ContactId = "contact-1",
                        Type = ContactIdentityType.InteractionParticipant,
                        Value = "alice@example.com",
                        DisplayName = "Alice Example (old participant label)",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.EmailConversation,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            },
            new MicrosoftContactRecord(
                "microsoft-1", "Alice Example", "Alice", "Example", "Example Corp", "Founder",
                "Met through the local AI meetup. Interested in applied ML tooling.",
                null,
                null,
                null,
                null,
                "[\"Recruiter\",\"AI\"]",
                null,
                DateTime.ParseAsUtc("2024-01-02T00:00:00Z"),
                DateTime.ParseAsUtc("2025-02-03T00:00:00Z")),
            new LinkedInConnectionRecord(
                "https://www.linkedin.com/in/alice-example", "Alice", "Example", "Alice Example", "Example Corp",
                "Founder", DateOnly.Parse("2024-03-04"), "alice@linkedin.example"),
            new LinkedInProfile(
                "https://www.linkedin.com/in/alice-example",
                "Founder at Example Corp",
                "Building developer tools for applied AI teams.",
                "Zurich, Switzerland",
                "Software",
                [
                    new LinkedInPosition("Example Corp", "Founder", "Building AI tooling for software teams.", "Zurich", "2022-01", null),
                ]));

        string prompt = builder.BuildEnrichmentPrompt(context);

        Assert.Contains("Personal notes: Met through the local AI meetup. Interested in applied ML tooling.", prompt);
        Assert.Contains("Headline: Founder at Example Corp", prompt);
        Assert.Contains("Employment history:", prompt);
        Assert.Contains("2022-01 - present", prompt);
        Assert.Contains("Building AI tooling for software teams.", prompt);
        Assert.Contains("Current attributes", prompt);
        Assert.Contains("[ContactEnrichment] Topic / interested-in / Applied ML / Durable", prompt);
        Assert.Contains("Source-backed identities", prompt);
        Assert.DoesNotContain("InteractionParticipant", prompt);
        Assert.DoesNotContain("Email identities:", prompt);
        Assert.Contains("Current notes", prompt);
        Assert.Contains("ProfileExcerpt", prompt);
        Assert.Contains("Categories: Recruiter, AI", prompt);
        Assert.Contains("Created at UTC: 2024-01-02T00:00:00.0000000Z", prompt);
        Assert.Contains("Last modified at UTC: 2025-02-03T00:00:00.0000000Z", prompt);
        Assert.Contains("Connected on: 2024-03-04", prompt);
        Assert.Contains("Email address: alice@linkedin.example", prompt);
    }
}
