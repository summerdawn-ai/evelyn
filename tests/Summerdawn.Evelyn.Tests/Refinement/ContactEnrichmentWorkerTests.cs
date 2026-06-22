using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Refinement;

namespace Summerdawn.Evelyn.Tests.Refinement;

public sealed class ContactEnrichmentWorkerTests
{
    [Fact]
    public async Task RunAsync_WithDesiredState_SyncsOnlyContactEnrichmentRows()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1", "Alice Example (Recruiter)", summary: "Old summary", needsEnrichment: true),
            CreateIdentity("identity-outlook", "contact-1", ContactIdentityType.OutlookContactId, "outlook-1", DataSourceKind.OutlookContact),
            CreateIdentity("identity-linkedin", "contact-1", ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example", DataSourceKind.LinkedInConnection),
            CreateAttribute("attribute-keep", "contact-1", AttributeType.Topic, "AI", "interested-in", AttributeStability.Durable, DataSourceKind.ContactEnrichment),
            CreateAttribute("attribute-stale", "contact-1", AttributeType.Topic, "Old topic", "about", AttributeStability.Durable, DataSourceKind.ContactEnrichment),
            CreateAttribute("attribute-other", "contact-1", AttributeType.Organization, "Example Ventures", "works-at", AttributeStability.Durable, DataSourceKind.OutlookContact),
            CreateNote("note-keep", "contact-1", NoteType.ProfileExcerpt, "Public profile highlights AI recruiting work.", DataSourceKind.ContactEnrichment),
            CreateNote("note-stale", "contact-1", NoteType.ProfileExcerpt, "Old excerpt.", DataSourceKind.ContactEnrichment),
            CreateNote("note-other", "contact-1", NoteType.ImportedNote, "Met at the local meetup.", DataSourceKind.OutlookContact));
        await using var dbContext = fixture.CreateDbContext();

        var worker = new ContactEnrichmentWorker(
            dbContext,
            new FakeRawRepository(
                new ContactRecord("outlook-1", "Alice Example", "Alice", "Example", "Example Ventures", "Recruiter", "Met at the AI meetup.", null, null, null, null, null, null, null, null),
                new LinkedInConnectionRecord("https://www.linkedin.com/in/alice-example", "Alice", "Example", "Alice Example", "Example Corp", "AI Recruiter", "2024-03-04", null)),
            new FakeLinkedInProfileClient(null),
            new FakeContactEnrichmentProcessor(
                new ContactEnrichmentResult(
                    new ContactEnrichmentContactDetails("Alice Example", "Alice", "Example", "Example Corp", "AI Recruiter"),
                    "Recruiter focused on AI hiring and developer communities.",
                    [
                        new ContactEnrichmentAttribute(AttributeType.Topic, "AI", "interested-in", AttributeStability.Durable),
                        new ContactEnrichmentAttribute(AttributeType.Location, "Zurich", "based-in", AttributeStability.Durable),
                    ],
                    [
                        new ContactEnrichmentNote(NoteType.ProfileExcerpt, "Public profile highlights AI recruiting work."),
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
        Assert.Single(contact.Attributes, attribute => attribute.SourceKind == DataSourceKind.ContactEnrichment && attribute.Value == "Zurich");
        Assert.Single(contact.Attributes, attribute => attribute.SourceKind == DataSourceKind.OutlookContact && attribute.Value == "Example Ventures");

        Assert.Equal(2, contact.Notes.Count);
        var keptNote = Assert.Single(contact.Notes, note => note.SourceKind == DataSourceKind.ContactEnrichment);
        Assert.Equal("note-keep", keptNote.Id);
        Assert.Equal("Public profile highlights AI recruiting work.", keptNote.Text);
        Assert.Single(contact.Notes, note => note.SourceKind == DataSourceKind.OutlookContact && note.Text == "Met at the local meetup.");
    }

    [Fact]
    public async Task RunAsync_WithEmptyDesiredState_ClearsContactEnrichmentRowsWithoutTouchingDisplayName()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1", "Alice Example", summary: "Old summary", needsEnrichment: true),
            CreateIdentity("identity-outlook", "contact-1", ContactIdentityType.OutlookContactId, "outlook-1", DataSourceKind.OutlookContact),
            CreateAttribute("attribute-1", "contact-1", AttributeType.Topic, "AI", "interested-in", AttributeStability.Durable, DataSourceKind.ContactEnrichment),
            CreateNote("note-1", "contact-1", NoteType.ProfileExcerpt, "Old excerpt.", DataSourceKind.ContactEnrichment));
        await using var dbContext = fixture.CreateDbContext();

        var worker = new ContactEnrichmentWorker(
            dbContext,
            new FakeRawRepository(new ContactRecord("outlook-1", "Alice Example", "Alice", "Example", null, null, null, null, null, null, null, null, null, null, null), null),
            new FakeLinkedInProfileClient(null),
            new FakeContactEnrichmentProcessor(new ContactEnrichmentResult(new ContactEnrichmentContactDetails(null, null, null, null, null), null, [], [])),
            NullLogger<ContactEnrichmentWorker>.Instance);

        var result = await worker.RunAsync("contact-1");
        var contact = await fixture.LoadContactAsync("contact-1");

        Assert.Equal(ContactEnrichmentWorker.ContactWorkStatus.Enriched, result.Status);
        Assert.Equal("Alice Example", contact!.DisplayName);
        Assert.Null(contact.Summary);
        Assert.False(contact.NeedsEnrichment);
        Assert.Empty(contact.Attributes);
        Assert.Empty(contact.Notes);
    }

    private static ContactEntity CreateContact(string id, string displayName, string? summary, bool needsEnrichment) =>
        new()
        {
            Id = id,
            DisplayName = displayName,
            Summary = summary,
            NeedsEnrichment = needsEnrichment,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.OutlookContact,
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

    private sealed class FakeRawRepository(ContactRecord? contact, LinkedInConnectionRecord? linkedInConnection) : IEvelynRawRepository
    {
        public SqliteConnection OpenConnection() => throw new NotSupportedException();

        public Task CreateAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task MigrateAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ContactRecord>> LoadContactsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<LinkedInConnectionRecord>> LoadLinkedInConnectionsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<EmailMessageRecord>> LoadEmailMessagesAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<CalendarEventRecord>> LoadCalendarEventsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<EmailMessageRecord>> LoadEmailMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<CalendarEventRecord?> LoadCalendarEventAsync(string eventId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ContactRecord?> LoadContactAsync(string contactId, CancellationToken cancellationToken = default) => Task.FromResult(contact);

        public Task<LinkedInConnectionRecord?> LoadLinkedInConnectionAsync(string profileUrl, CancellationToken cancellationToken = default) =>
            Task.FromResult(linkedInConnection);
    }

    private sealed class FakeLinkedInProfileClient(LinkedInProfileClientResult? result) : ILinkedInProfileClient
    {
        public Task<LinkedInProfileClientResult?> GetProfileAsync(string profileUrl, CancellationToken cancellationToken = default) => Task.FromResult(result);
    }

    private sealed class FakeContactEnrichmentProcessor(ContactEnrichmentResult result) : IContactEnrichmentProcessor
    {
        public Task<ContactEnrichmentResult> EnrichAsync(ContactEnrichmentContext context, CancellationToken cancellationToken = default) => Task.FromResult(result);
    }

    private sealed class DerivedDatabaseFixture(string databasePath) : IAsyncDisposable
    {
        public EvelynDerivedDbContext CreateDbContext()
        {
            var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
            optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
            return new EvelynDerivedDbContext(optionsBuilder.Options);
        }

        public async Task SeedAsync(params object[] entities)
        {
            await using var dbContext = CreateDbContext();
            dbContext.AddRange(entities);
            await dbContext.SaveChangesAsync();
        }

        public async Task<ContactEntity?> LoadContactAsync(string contactId)
        {
            await using var dbContext = CreateDbContext();
            return await dbContext.Contacts
                .Include(contact => contact.Identities)
                .Include(contact => contact.Attributes)
                .Include(contact => contact.Notes)
                .SingleOrDefaultAsync(contact => contact.Id == contactId);
        }

        public async ValueTask DisposeAsync()
        {
            if (File.Exists(databasePath))
            {
                File.Delete(databasePath);
            }

            await ValueTask.CompletedTask;
        }

        public static async Task<DerivedDatabaseFixture> CreateAsync()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"evelyn-contact-enrichment-tests-{Guid.NewGuid():N}.db");
            var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
            optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
            await using var dbContext = new EvelynDerivedDbContext(optionsBuilder.Options);
            await dbContext.CreateAsync();
            return new DerivedDatabaseFixture(databasePath);
        }
    }
}
