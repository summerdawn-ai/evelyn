using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.Tests.Pipeline.Refinement;

public sealed class ContactEnrichmentWorkerTests
{
    [Fact]
    public async Task RunAsync_WhenProcessorThrows_ReturnsErrorAndPreservesState()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1", "Alice Example", summary: "Old summary", needsEnrichment: true),
            CreateIdentity("identity-microsoft", "contact-1", ContactIdentityType.MicrosoftContactId, "microsoft-1", DataSourceKind.MicrosoftContact),
            CreateAttribute("attribute-1", "contact-1", AttributeType.Topic, "AI", "interested-in", AttributeStability.Durable, DataSourceKind.ContactEnrichment),
            CreateNote("note-1", "contact-1", NoteType.ProfileExcerpt, "Old excerpt.", DataSourceKind.ContactEnrichment));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactEnrichmentWorker(
            dbContext,
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                Contacts = [new MicrosoftContactRecord("microsoft-1", "Alice Example", "Alice", "Example", null, null, null, null, null, null, null, null, null, null, null)],
            },
            new ThrowingContactEnrichmentProcessor(), NullLogger<ContactEnrichmentWorker>.Instance);

        var result = await worker.RunAsync("contact-1");
        var contact = await fixture.LoadContactAsync("contact-1");

        Assert.Equal(ContactEnrichmentWorker.ContactWorkStatus.Error, result.Status);
        Assert.True(contact!.NeedsEnrichment);
        Assert.Equal("Old summary", contact.Summary);
        Assert.Equal("attribute-1", Assert.Single(contact.Attributes).Id);
        Assert.Equal("note-1", Assert.Single(contact.Notes).Id);
    }

    [Fact]
    public async Task RunAsync_WithDesiredState_SyncsOnlyContactEnrichmentRows()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1", "Alice Example (Recruiter)", summary: "Old summary", needsEnrichment: true),
            CreateIdentity("identity-microsoft", "contact-1", ContactIdentityType.MicrosoftContactId, "microsoft-1", DataSourceKind.MicrosoftContact),
            CreateIdentity("identity-linkedin", "contact-1", ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example", DataSourceKind.LinkedInConnection),
            CreateAttribute("attribute-keep", "contact-1", AttributeType.Topic, "AI", "interested-in", AttributeStability.Durable, DataSourceKind.ContactEnrichment),
            CreateAttribute("attribute-stale", "contact-1", AttributeType.Topic, "Old topic", "about", AttributeStability.Durable, DataSourceKind.ContactEnrichment),
            CreateAttribute("attribute-other", "contact-1", AttributeType.Organization, "Example Ventures", "works-at", AttributeStability.Durable, DataSourceKind.MicrosoftContact),
            CreateNote("note-keep", "contact-1", NoteType.ProfileExcerpt, "Public profile highlights AI recruiting work.", DataSourceKind.ContactEnrichment),
            CreateNote("note-stale", "contact-1", NoteType.ProfileExcerpt, "Old excerpt.", DataSourceKind.ContactEnrichment),
            CreateNote("note-other", "contact-1", NoteType.ImportedNote, "Met at the local meetup.", DataSourceKind.MicrosoftContact));
        await using var dbContext = fixture.CreateDbContext();

        var worker = new ContactEnrichmentWorker(
            dbContext,
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                Contacts =
                [
                    new MicrosoftContactRecord("microsoft-1", "Alice Example", "Alice", "Example", "Example Ventures", "Recruiter", "Met at the AI meetup.", null, null, null, null, null, null, null, null),
                ],
                LinkedInConnections =
                [
                    new LinkedInConnectionRecord("https://www.linkedin.com/in/alice-example", "Alice", "Example", "Alice Example", "Example Corp", "AI Recruiter", DateOnly.Parse("2024-03-04"), null),
                ],
            },
            new FakeContactEnrichmentProcessor(
                new ContactEnrichmentResult(
                    new ContactEnrichmentContactDetails("Alice Example", "Alice", "Example", "Example Corp", "AI Recruiter"),
                    "Recruiter focused on AI hiring and developer communities.",
                    [
                        new ContactEnrichmentAttribute(AttributeType.Topic, "AI", "interested-in", AttributeStability.Durable),
                        new ContactEnrichmentAttribute(AttributeType.Location, "Zurich", "based-in", AttributeStability.Durable)
                        {
                            Evidence = "Public profile lists Zurich.",
                            Confidence = 0.97,
                        },
                    ],
                    [
                        new ContactEnrichmentNote(NoteType.ProfileExcerpt, "Public profile highlights AI recruiting work.")
                        {
                            Evidence = "June 2026 public bio describes hiring work.",
                            Confidence = 0.94,
                        },
                    ])),
            NullLogger<ContactEnrichmentWorker>.Instance);

        var result = await worker.RunAsync("contact-1");
        var contact = await fixture.LoadContactAsync("contact-1");

        Assert.Equal(ContactEnrichmentWorker.ContactWorkStatus.Enriched, result.Status);
        Assert.Equal("Alice Example", contact!.DisplayName);
        Assert.Equal("Alice", contact.GivenName);
        Assert.Equal("Example", contact.FamilyName);
        Assert.Equal("Example Corp", contact.PrimaryCompany);
        Assert.Equal("AI Recruiter", contact.PrimaryTitle);
        Assert.Equal("Recruiter focused on AI hiring and developer communities.", contact.Summary);
        Assert.False(contact.NeedsEnrichment);

        Assert.Equal(3, contact.Attributes.Count);
        var keptAttribute = Assert.Single(contact.Attributes, attribute => attribute.SourceKind == DataSourceKind.ContactEnrichment && attribute.Value == "AI");
        Assert.Equal("attribute-keep", keptAttribute.Id);
        Assert.Equal("seed", keptAttribute.SourceEvidence);
        Assert.Equal(0.9, keptAttribute.SourceConfidence);
        var createdAttribute = Assert.Single(contact.Attributes, attribute => attribute.SourceKind == DataSourceKind.ContactEnrichment && attribute.Value == "Zurich");
        Assert.Equal("Public profile lists Zurich.", createdAttribute.SourceEvidence);
        Assert.Equal(0.97, createdAttribute.SourceConfidence);
        Assert.Single(contact.Attributes, attribute => attribute.SourceKind == DataSourceKind.MicrosoftContact && attribute.Value == "Example Ventures");

        Assert.Equal(2, contact.Notes.Count);
        var keptNote = Assert.Single(contact.Notes, note => note.SourceKind == DataSourceKind.ContactEnrichment);
        Assert.Equal("note-keep", keptNote.Id);
        Assert.Equal("June 2026 public bio describes hiring work.", keptNote.SourceEvidence);
        Assert.Equal(0.94, keptNote.SourceConfidence);
        Assert.Equal("Public profile highlights AI recruiting work.", keptNote.Text);
        Assert.Single(contact.Notes, note => note.SourceKind == DataSourceKind.MicrosoftContact && note.Text == "Met at the local meetup.");
    }

    [Fact]
    public async Task RunAsync_WithLinkedInIdentityAndNoRawRecord_StillRunsEnrichment()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1", "Alice Example", summary: null, needsEnrichment: true),
            CreateIdentity("identity-linkedin", "contact-1", ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example", DataSourceKind.LinkedInConnection));
        await using var dbContext = fixture.CreateDbContext();
        var processor = new FakeContactEnrichmentProcessor(
            new ContactEnrichmentResult(new ContactEnrichmentContactDetails(null, null, null, null, null), null, [], []));
        var worker = new ContactEnrichmentWorker(dbContext, new ConversionWorkerTestSupport.FakeRawRepository(), processor, NullLogger<ContactEnrichmentWorker>.Instance);

        var result = await worker.RunAsync("contact-1");

        Assert.Equal(ContactEnrichmentWorker.ContactWorkStatus.Enriched, result.Status);
        Assert.NotNull(processor.LastContext);
        Assert.Null(processor.LastContext.RawLinkedInConnection);
        Assert.Equal("https://www.linkedin.com/in/alice-example",
            Assert.Single(processor.LastContext.Contact.Identities).Value);
    }

    [Fact]
    public async Task RunAsync_WithEmptyDesiredState_ClearsContactEnrichmentRowsWithoutTouchingDisplayName()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        var manual = CreateAttribute("manual", "contact-1", AttributeType.Topic, "AI", "interested-in", AttributeStability.Durable, DataSourceKind.ContactEnrichment);
        manual.SourceMethod = DataSourceMethod.Manual;
        var curated = CreateNote("curated", "contact-1", NoteType.ProfileExcerpt, "Old excerpt.", DataSourceKind.ContactEnrichment);
        curated.SourceMethod = DataSourceMethod.Manual;
        await fixture.SeedAsync(
            manual, curated,
            CreateContact("contact-1", "Alice Example", summary: "Old summary", needsEnrichment: true),
            CreateIdentity("identity-microsoft", "contact-1", ContactIdentityType.MicrosoftContactId, "microsoft-1", DataSourceKind.MicrosoftContact),
            CreateAttribute("attribute-1", "contact-1", AttributeType.Topic, "AI", "interested-in", AttributeStability.Durable, DataSourceKind.ContactEnrichment),
            CreateNote("note-1", "contact-1", NoteType.ProfileExcerpt, "Old excerpt.", DataSourceKind.ContactEnrichment));
        await using var dbContext = fixture.CreateDbContext();

        var worker = new ContactEnrichmentWorker(
            dbContext,
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                Contacts =
                [
                    new MicrosoftContactRecord("microsoft-1", "Alice Example", "Alice", "Example", null, null, null, null, null, null, null, null, null, null, null),
                ],
            },
            new FakeContactEnrichmentProcessor(new ContactEnrichmentResult(new ContactEnrichmentContactDetails(null, null, null, null, null), null, [], [])),
            NullLogger<ContactEnrichmentWorker>.Instance);

        var result = await worker.RunAsync("contact-1");
        var contact = await fixture.LoadContactAsync("contact-1");

        Assert.Equal(ContactEnrichmentWorker.ContactWorkStatus.Enriched, result.Status);
        Assert.Equal("Alice Example", contact!.DisplayName);
        Assert.Null(contact.Summary);
        Assert.False(contact.NeedsEnrichment);
        Assert.Equal(manual.Id, Assert.Single(contact.Attributes).Id);
        Assert.Equal(curated.Id, Assert.Single(contact.Notes).Id);
    }

    private static ContactEntity CreateContact(string id, string displayName, string? summary, bool needsEnrichment) =>
        new()
        {
            Id = id,
            DisplayName = displayName,
            Summary = summary,
            NeedsEnrichment = needsEnrichment,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.MicrosoftContact,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private static ContactIdentityEntity CreateIdentity(string id, string contactId, ContactIdentityType type, string value, DataSourceKind sourceKind) =>
        new()
        {
            Id = id,
            ContactId = contactId,
            DisplayName = "Alice Example",
            Type = type,
            Value = value,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = sourceKind,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private static ContactAttributeEntity CreateAttribute(string id, string contactId, AttributeType type, string value, string? relation, AttributeStability stability,
        DataSourceKind sourceKind) =>
        new()
        {
            Id = id,
            ContactId = contactId,
            Type = type,
            Value = value,
            Relation = relation,
            Stability = stability,
            SourceMethod = sourceKind == DataSourceKind.ContactEnrichment ? DataSourceMethod.Llm : DataSourceMethod.Deterministic,
            SourceKind = sourceKind,
            SourceConfidence = 0.9,
            SourceEvidence = "seed",
        };

    private static ContactNoteEntity CreateNote(string id, string contactId, NoteType type, string text, DataSourceKind sourceKind) =>
        new()
        {
            Id = id,
            ContactId = contactId,
            Type = type,
            Text = text,
            SourceMethod = sourceKind == DataSourceKind.ContactEnrichment ? DataSourceMethod.Llm : DataSourceMethod.Deterministic,
            SourceKind = sourceKind,
            SourceConfidence = 0.9,
            SourceEvidence = "seed",
        };

    private sealed class FakeContactEnrichmentProcessor(ContactEnrichmentResult result) : IContactEnrichmentProcessor
    {
        public ContactEnrichmentContext? LastContext { get; private set; }

        public Task<ContactEnrichmentResult> EnrichAsync(ContactEnrichmentContext context, CancellationToken cancellationToken = default)
        {
            LastContext = context;
            return Task.FromResult(result);
        }
    }

    private sealed class ThrowingContactEnrichmentProcessor : IContactEnrichmentProcessor
    {
        public Task<ContactEnrichmentResult> EnrichAsync(ContactEnrichmentContext context, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Contact enrichment returned an invalid payload.");
    }

}
