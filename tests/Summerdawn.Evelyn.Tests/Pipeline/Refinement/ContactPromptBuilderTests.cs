using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.Tests.Pipeline.Refinement;

public sealed class ContactPromptBuilderTests
{
    private readonly ContactPromptBuilder builder = new(Options.Create(new ContactPromptBuilderOptions()));

    [Fact]
    public void BuildEnrichmentPrompt_MissingSources_RetainsCompleteOwnedStateAndSeparatesSupportingNotes()
    {
        string excerpt = new string('x', 510) + "Public profile.";
        string userNote = new string('y', 510) + "Loves sitcoms.";
        var contact = new ContactEntity
        {
            Id = "contact",
            DisplayName = "Alice Example",
            Summary = "Engineer in Zürich.\n\nBuilds developer tools.",
            SourceKind = DataSourceKind.MicrosoftContact,
            SourceMethod = DataSourceMethod.Deterministic,
            Notes =
            [
                new ContactNoteEntity
                {
                    Id = "excerpt", ContactId = "contact", Type = NoteType.ProfileExcerpt, Text = excerpt,
                    SourceKind = DataSourceKind.ContactEnrichment, SourceMethod = DataSourceMethod.Llm,
                    SourceEvidence = "Public bio from 2025.", SourceConfidence = 0.87,
                },
                new ContactNoteEntity
                {
                    Id = "user", ContactId = "contact", Type = NoteType.UserNote, Text = userNote,
                    SourceKind = DataSourceKind.User, SourceMethod = DataSourceMethod.Deterministic,
                },
            ],
        };

        string prompt = builder.BuildEnrichmentPrompt(new ContactEnrichmentContext(contact, null, null));

        string[] sections = prompt.Split("## Saved Contact Profile");
        Assert.Contains(userNote, sections[0]);
        Assert.DoesNotContain(excerpt, sections[0]);
        var saved = ContactResponseParser.TryParseEnrichmentResponse(sections[1]);
        Assert.NotNull(saved);
        Assert.Equal(contact.DisplayName, saved.Contact.DisplayName);
        Assert.Equal(contact.Summary, saved.Summary);
        Assert.Equal(excerpt, Assert.Single(saved.Notes).Text);
        Assert.Equal("Public bio from 2025.", saved.Notes[0].Evidence);
        Assert.Equal(0.87, saved.Notes[0].Confidence);
    }

    [Fact]
    public void BuildPrompts_ConflictingEvidence_SeparatesReadOnlyContextFromEachAgentsSavedAttributes()
    {
        var profile = Attribute("Old Co", DataSourceKind.ContactEnrichment);
        var announcement = Attribute("New Co", DataSourceKind.ContactRollup);
        profile.Type = announcement.Type = AttributeType.Organization;
        profile.Relation = announcement.Relation = "works-at";
        profile.SourceEvidence = "2021 address book lists employer.";
        profile.SourceConfidence = 0.99;
        announcement.SourceEvidence = "May 2026 email announces job change.";
        announcement.SourceConfidence = 0.92;
        var manual = Attribute("cycling", DataSourceKind.User);
        manual.SourceMethod = DataSourceMethod.Manual;
        var contact = new ContactEntity
        {
            Id = "contact",
            SourceKind = DataSourceKind.MicrosoftContact,
            SourceMethod = DataSourceMethod.Deterministic,
            History = "Discussed work.",
            Relationship = ContactRelationship.Professional,
            RelationshipStrength = RelationshipStrength.Weak,
            Attributes = [profile, announcement, manual],
        };

        string[] enrichment = builder.BuildEnrichmentPrompt(new ContactEnrichmentContext(contact, null, null)).Split("## Saved Contact Profile");
        string[] rollup = builder.BuildRollupPrompt(new ContactRollupContext(contact, [], DateTime.UtcNow)).Split("## Saved Contact Rollup");

        Assert.Contains("cycling", enrichment[0]);
        Assert.Contains("cycling", rollup[0]);
        Assert.Contains(announcement.SourceEvidence, enrichment[0]);
        Assert.Contains(profile.SourceEvidence, rollup[0]);
        var savedProfile = Assert.Single(ContactResponseParser.TryParseEnrichmentResponse(enrichment[1])!.Attributes);
        var savedRollup = Assert.Single(ContactResponseParser.TryParseRollupResponse(rollup[1])!.Attributes);
        Assert.Equal(profile.SourceEvidence, savedProfile.Evidence);
        Assert.Equal(profile.SourceConfidence, savedProfile.Confidence);
        Assert.Equal(announcement.SourceEvidence, savedRollup.Evidence);
        Assert.Equal(announcement.SourceConfidence, savedRollup.Confidence);
    }

    [Fact]
    public void BuildEnrichmentPrompt_WithNotesAndLinkedInIdentity_IncludesSourcesWithoutProfilePayload()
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
                "[\"Recruiter\",\"Technology\"]",
                null,
                DateTime.ParseAsUtc("2024-01-02T00:00:00Z"),
                DateTime.ParseAsUtc("2025-02-03T00:00:00Z")),
            new LinkedInConnectionRecord(
                "https://www.linkedin.com/in/alice-example", "Alice", "Example", "Alice Example", "Example Corp",
                "Founder", DateOnly.Parse("2024-03-04"), "alice@linkedin.example"));

        string prompt = builder.BuildEnrichmentPrompt(context);

        Assert.Contains("Met through the local AI meetup. Interested in applied ML tooling.", prompt);
        Assert.Contains("https://www.linkedin.com/in/alice-example", prompt);
        Assert.DoesNotContain("Public LinkedIn profile", prompt);
        Assert.DoesNotContain("Founder at Example Corp", prompt);
        Assert.Contains("Topic", prompt);
        Assert.Contains("interested-in", prompt);
        Assert.Contains("Applied ML", prompt);
        Assert.Contains("Durable", prompt);
        Assert.DoesNotContain("InteractionParticipant", prompt);
        Assert.DoesNotContain("Alice Example (old participant label)", prompt);
        Assert.Contains("ProfileExcerpt", prompt);
        Assert.Contains("Public profile says Alice builds developer tools.", prompt);
        Assert.Contains("Recruiter", prompt);
        Assert.Contains("Technology", prompt);
        Assert.Contains("2024-01-02", prompt);
        Assert.Contains("2025-02-03", prompt);
        Assert.Contains("2024-03-04", prompt);
        Assert.Contains("alice@linkedin.example", prompt);
    }

    [Fact]
    public void BuildEnrichmentPrompt_WithoutSources_DistinguishesEmptyCollectionsFromUnavailableRecords()
    {
        var contact = new ContactEntity
        {
            Id = "contact-1",
            DisplayName = "Alice Example",
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.MicrosoftContact,
        };

        string prompt = builder.BuildEnrichmentPrompt(new ContactEnrichmentContext(contact, null, null));

        Assert.Matches(@"(?i)notes from other sources\W+none\b", prompt);
        Assert.Matches(@"(?i)microsoft contact\W+unavailable\b", prompt);
        Assert.Matches(@"(?i)linkedin connection\W+unavailable\b", prompt);
    }

    [Theory]
    [InlineData(13, null, 6, 7, 13)]
    [InlineData(10, 5, 6, 7, 10)]
    [InlineData(13, 5, 6, 0, 13)]
    [InlineData(13, 5, 6, 7, 10)]
    [InlineData(13, 6, 7, 7, 13)]
    [InlineData(13, 7, 8, 7, 10)]
    [InlineData(13, 5, 6, 3, 13)]
    public void BuildRollupPrompt_ReviewPeriod_SelectsMatchingHistoryAndCounts(int count, int? lastDay, int reviewDay, int interval, int shown)
    {
        var builder = new ContactPromptBuilder(Options.Create(new ContactPromptBuilderOptions { FullRollupIntervalDays = interval }));
        var contact = new ContactEntity
        {
            Id = "contact",
            SourceKind = DataSourceKind.MicrosoftContact,
            SourceMethod = DataSourceMethod.Deterministic,
            History = "Met at a workshop.",
            Relationship = ContactRelationship.Professional,
            RelationshipStrength = RelationshipStrength.Medium,
            Attributes = [Attribute("maps", DataSourceKind.ContactRollup), Attribute("art", DataSourceKind.ContactEnrichment)],
        };
        var created = DateTime.SpecifyKind(contact.CreatedUtc, DateTimeKind.Utc);
        contact.LastRollupUtc = lastDay is { } day ? created.AddDays(day) : null;
        var interactions = Enumerable.Range(1, count).Select(index => new InteractionEntity
        {
            Id = $"email-{index}",
            Title = $"Update {index:D2}",
            Type = InteractionType.EmailConversation,
            SourceKind = DataSourceKind.EmailConversation,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceReference = $"email:{index}",
            Attributes =
            [
                new InteractionAttributeEntity
                {
                    Id = $"topic-{index}",
                    InteractionId = $"email-{index}",
                    Type = AttributeType.Topic,
                    Value = "design",
                    Stability = AttributeStability.Durable,
                    SourceKind = DataSourceKind.EmailConversation,
                    SourceMethod = DataSourceMethod.Llm,
                },
            ],
        }).ToArray();

        string prompt = builder.BuildRollupPrompt(new ContactRollupContext(contact, interactions, created.AddDays(reviewDay)));

        Assert.Contains(count == shown ? "History: Full" : "History: Partial", prompt);
        Assert.Contains($"Value: design; Count: {shown}", prompt);
        Assert.Contains($"Update {count:D2}", prompt);
        Assert.Contains($"Update {count - shown + 1:D2}", prompt);
        if (shown < count)
        {
            Assert.DoesNotContain($"Update {count - shown:D2}", prompt);
        }

        var saved = ContactResponseParser.TryParseRollupResponse(prompt.Split("## Saved Contact Rollup")[1]);
        Assert.NotNull(saved);
        Assert.Equal(contact.History, saved.History);
        Assert.Equal("maps", Assert.Single(saved.Attributes).Value);
    }

    private static ContactAttributeEntity Attribute(string value, DataSourceKind source) =>
        new()
        {
            Id = value,
            ContactId = "contact",
            Type = AttributeType.Topic,
            Value = value,
            Stability = AttributeStability.Durable,
            SourceKind = source,
            SourceMethod = DataSourceMethod.Llm,
        };
}
