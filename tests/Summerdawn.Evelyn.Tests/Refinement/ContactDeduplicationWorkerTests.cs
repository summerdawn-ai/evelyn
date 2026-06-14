using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Refinement;

namespace Summerdawn.Evelyn.Tests.Refinement;

public sealed class ContactDeduplicationWorkerTests
{
    [Fact]
    public async Task RunAsync_WithNoParticipations_DeletesCandidate()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateContact("candidate-1", "Alice Example", needsDeduplication: true));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(dbContext, new FakeContactDeduplicator(_ => throw new Xunit.Sdk.XunitException("Agent should not be called.")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("candidate-1");
        var contacts = await fixture.LoadContactsAsync();

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Deleted, result.Status);
        Assert.Empty(contacts);
    }

    [Fact]
    public async Task RunAsync_WithOnlyFilteredParticipations_DeletesCandidate()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("candidate-1", "Alice Example", needsDeduplication: true),
            CreateInteraction("interaction-1", needsEnrichment: false, isIrrelevant: true),
            CreateParticipation("participation-1", "candidate-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(dbContext, new FakeContactDeduplicator(_ => throw new Xunit.Sdk.XunitException("Agent should not be called.")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("candidate-1");
        var contacts = await fixture.LoadContactsAsync();

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Deleted, result.Status);
        Assert.Empty(contacts);
    }

    [Fact]
    public async Task RunAsync_WithUnenrichedParticipation_SkipsCandidate()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("candidate-1", "Alice Example", needsDeduplication: true),
            CreateInteraction("interaction-1", needsEnrichment: true),
            CreateParticipation("participation-1", "candidate-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(dbContext, new FakeContactDeduplicator(_ => throw new Xunit.Sdk.XunitException("Agent should not be called.")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("candidate-1");
        var contacts = await fixture.LoadContactsAsync();

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Skipped, result.Status);
        Assert.Single(contacts);
        Assert.True(contacts[0].NeedsDeduplication);
    }

    [Fact]
    public async Task RunAsync_WithPromoteDecision_ClearsNeedsDeduplicationAndSetsRollup()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("candidate-1", "A. Example", needsDeduplication: true),
            CreateInteraction("interaction-1", needsEnrichment: false, summary: "Met at the AI meetup."),
            CreateParticipation("participation-1", "candidate-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicator(_ => new ContactDeduplicationDecision(ContactDeduplicationAction.Promote, null, "Alice Example", "Alice", "Example", "Distinct person.")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("candidate-1");
        var contact = await fixture.LoadContactAsync("candidate-1");

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Promoted, result.Status);
        Assert.NotNull(contact);
        Assert.False(contact.NeedsDeduplication);
        Assert.True(contact.NeedsRollup);
        Assert.Equal("Alice Example", contact.DisplayName);
        Assert.Equal("Alice", contact.GivenName);
        Assert.Equal("Example", contact.FamilyName);
    }

    [Fact]
    public async Task RunAsync_WithPromoteDecisionAndUniqueLikelyFullNameMatch_MergesInstead()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("candidate-1", "Guillaume Amouroux", needsDeduplication: true, givenName: "Guillaume", familyName: "Amouroux", identities:
            [
                CreateIdentity("identity-candidate-email", "candidate-1", ContactIdentityType.EmailAddress, "guillaume-amouroux.esc@em-lyon.com"),
            ]),
            CreateContact("target-1", "AMOUROUX Guillaume MarkSolComExfSwi", needsDeduplication: false),
            CreateInteraction("interaction-1", needsEnrichment: false, summary: "Shared apartment expenses"),
            CreateParticipation("participation-1", "candidate-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicator(_ => new ContactDeduplicationDecision(ContactDeduplicationAction.Promote, null, "Guillaume Amouroux", "Guillaume", "Amouroux", "Looks distinct.")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("candidate-1");
        var contacts = await fixture.LoadContactsAsync();
        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Merged, result.Status);
        Assert.Equal("target-1", Assert.Single(contacts).Id);
        Assert.All(identities, identity => Assert.Equal("target-1", identity.ContactId));
    }

    [Fact]
    public async Task RunAsync_WithPromoteDecisionAndRenamedEmailMatch_MergesInstead()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("candidate-1", "Una Zwahlen", needsDeduplication: true, givenName: "Una", familyName: "Zwahlen", identities:
            [
                CreateIdentity("identity-candidate-email", "candidate-1", ContactIdentityType.EmailAddress, "una.zwahlen@mensa.ch"),
            ]),
            CreateContact("target-1", "Una Cvijic", needsDeduplication: false, givenName: "Una", familyName: "Cvijic", identities:
            [
                CreateIdentity("identity-target-email", "target-1", ContactIdentityType.EmailAddress, "una.zwahlen-cvijic@ubs.com"),
            ]),
            CreateInteraction("interaction-1", needsEnrichment: false, summary: "Shared meal planning"),
            CreateParticipation("participation-1", "candidate-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicator(_ => new ContactDeduplicationDecision(ContactDeduplicationAction.Promote, null, "Una Zwahlen", "Una", "Zwahlen", "Looks distinct.")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("candidate-1");
        var contacts = await fixture.LoadContactsAsync();
        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Merged, result.Status);
        Assert.Equal("target-1", Assert.Single(contacts).Id);
        Assert.Equal(2, identities.Count);
        Assert.All(identities, identity => Assert.Equal("target-1", identity.ContactId));
    }

    [Fact]
    public async Task RunAsync_WithDeleteDecisionAndCombinedNameEmailEvidence_PromotesPrimaryPerson()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("candidate-1", "Patrick & Claudia Harnischmacher", needsDeduplication: true, givenName: "Patrick", familyName: "& Claudia Harnischmacher",
                identities:
                [
                    CreateIdentity("identity-patrick-email", "candidate-1", ContactIdentityType.EmailAddress, "pharnischmacher@mdlz.com"),
                    CreateIdentity("identity-claudia-email", "candidate-1", ContactIdentityType.EmailAddress, "charnischmacher@mdlz.com"),
                ]),
            CreateInteraction("interaction-1", needsEnrichment: false, summary: "Kitchen discussion"),
            CreateParticipation("participation-1", "candidate-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicator(_ => new ContactDeduplicationDecision(ContactDeduplicationAction.Delete, null, null, null, null, "Looks like a group label.")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("candidate-1");
        var contact = await fixture.LoadContactAsync("candidate-1");
        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Promoted, result.Status);
        Assert.NotNull(contact);
        Assert.Equal("Patrick Harnischmacher", contact.DisplayName);
        Assert.Equal("Patrick", contact.GivenName);
        Assert.Equal("Harnischmacher", contact.FamilyName);
        Assert.False(contact.NeedsDeduplication);
        var identity = Assert.Single(identities);
        Assert.Equal("pharnischmacher@mdlz.com", identity.Value);
    }

    [Fact]
    public async Task RunAsync_WithMergeDecision_ReparentsGraphAndDeletesCandidate()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("candidate-1", "A. Example", needsDeduplication: true, identities:
            [
                CreateIdentity("identity-candidate-email", "candidate-1", ContactIdentityType.EmailAddress, "alice@example.com"),
                CreateIdentity("identity-candidate-linkedin", "candidate-1", ContactIdentityType.LinkedInProfileUrl, "https://linkedin.example/alice"),
            ], attributes:
            [
                CreateAttribute("attribute-candidate-topic", "candidate-1", AttributeType.Topic, "AI"),
            ], notes:
            [
                CreateNote("note-candidate", "candidate-1", "Met through meetup."),
            ]),
            CreateContact("target-1", "Alice Example", needsDeduplication: false, identities:
            [
                CreateIdentity("identity-target-outlook", "target-1", ContactIdentityType.OutlookContactId, "outlook-alice-1"),
            ], attributes:
            [
                CreateAttribute("attribute-target-topic", "target-1", AttributeType.Topic, "AI"),
            ], notes:
            [
                CreateNote("note-target", "target-1", "Known founder."),
            ]),
            CreateInteraction("interaction-1", needsEnrichment: false, summary: "Met at the AI meetup."),
            CreateInteraction("interaction-2", needsEnrichment: false, summary: "Followed up by email."),
            CreateParticipation("participation-candidate", "candidate-1", "interaction-1"),
            CreateParticipation("participation-target", "target-1", "interaction-1"),
            CreateParticipation("participation-candidate-2", "candidate-1", "interaction-2"));
        await using var dbContext = fixture.CreateDbContext();
        var logger = new CapturingLogger<ContactDeduplicationWorker>();
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicator(_ => new ContactDeduplicationDecision(ContactDeduplicationAction.Merge, "target-1", "Alice Example", "Alice", "Example", "Same person.")),
            logger);

        var result = await worker.RunAsync("candidate-1");
        var contacts = await fixture.LoadContactsAsync();
        var identities = await fixture.LoadContactIdentitiesAsync();
        var participations = await fixture.LoadParticipationsAsync();
        var attributes = await fixture.LoadContactAttributesAsync();
        var notes = await fixture.LoadContactNotesAsync();

        Assert.True(result.Status == ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Merged, logger.LastException?.ToString());
        Assert.Single(contacts);
        Assert.Equal("target-1", contacts[0].Id);
        Assert.True(contacts[0].NeedsDeduplication);
        Assert.True(contacts[0].NeedsRollup);
        Assert.Equal(3, identities.Count);
        Assert.All(identities, identity => Assert.Equal("target-1", identity.ContactId));
        Assert.Equal(2, participations.Count);
        Assert.All(participations, participation => Assert.Equal("target-1", participation.ContactId));
        Assert.Single(attributes);
        Assert.All(attributes, attribute => Assert.Equal("target-1", attribute.ContactId));
        Assert.Equal(2, notes.Count);
        Assert.All(notes, note => Assert.Equal("target-1", note.ContactId));
    }

    private static ContactEntity CreateContact(string id, string displayName, bool needsDeduplication, string? givenName = null, string? familyName = null,
        IReadOnlyList<ContactIdentityEntity>? identities = null, IReadOnlyList<ContactAttributeEntity>? attributes = null, IReadOnlyList<ContactNoteEntity>? notes = null) =>
        new()
        {
            Id = id,
            DisplayName = displayName,
            GivenName = givenName,
            FamilyName = familyName,
            PrimaryCompany = null,
            PrimaryTitle = null,
            StrengthScore = null,
            StrengthLabel = null,
            Summary = null,
            NeedsEnrichment = false,
            NeedsDeduplication = needsDeduplication,
            NeedsRollup = false,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            Identities = identities?.ToList() ?? [],
            Attributes = attributes?.ToList() ?? [],
            Notes = notes?.ToList() ?? [],
        };

    private static ContactIdentityEntity CreateIdentity(string id, string contactId, ContactIdentityType type, string value) =>
        new()
        {
            Id = id,
            ContactId = contactId,
            Type = type,
            Value = value,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
            IsPrimary = true,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private static ContactAttributeEntity CreateAttribute(string id, string contactId, AttributeType type, string value) =>
        new()
        {
            Id = id,
            ContactId = contactId,
            Type = type,
            Value = value,
            Relation = "about",
            ObservedUtc = null,
            Stability = AttributeStability.Durable,
            SourceKind = DataSourceKind.ContactEnrichment,
            SourceMethod = DataSourceMethod.Llm,
            SourceEvidence = "seed",
            SourceConfidence = 0.9,
        };

    private static ContactNoteEntity CreateNote(string id, string contactId, string text) =>
        new()
        {
            Id = id,
            ContactId = contactId,
            Type = NoteType.ImportedNote,
            SourceKind = DataSourceKind.OutlookContact,
            SourceMethod = DataSourceMethod.Deterministic,
            Text = text,
            ObservedUtc = null,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private static InteractionEntity CreateInteraction(string id, bool needsEnrichment, string? summary = null, bool isIrrelevant = false) =>
        new()
        {
            Id = id,
            Type = InteractionType.EmailConversation,
            Title = null,
            Description = null,
            Summary = summary,
            IsConfidential = false,
            IsIrrelevant = isIrrelevant,
            StartedAtUtc = "2024-01-01T00:00:00Z",
            EndedAtUtc = "2024-01-01T00:00:00Z",
            NeedsEnrichment = needsEnrichment,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            SourceReference = $"seed:{id}",
        };

    private static ParticipationEntity CreateParticipation(string id, string contactId, string interactionId) =>
        new()
        {
            Id = id,
            ContactId = contactId,
            InteractionId = interactionId,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private sealed class FakeContactDeduplicator(Func<ContactDeduplicationContext, ContactDeduplicationDecision> handler) : IContactDeduplicator
    {
        public Task<ContactDeduplicationDecision> DeduplicateAsync(ContactDeduplicationContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(handler(context));
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public Exception? LastException { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (exception is not null)
            {
                LastException = exception;
            }
        }
    }

    private sealed class DerivedDatabaseFixture : IAsyncDisposable
    {
        private readonly string directoryPath;
        private readonly string databasePath;

        private DerivedDatabaseFixture(string directoryPath, string databasePath)
        {
            this.directoryPath = directoryPath;
            this.databasePath = databasePath;
        }

        public EvelynDerivedDbContext CreateDbContext()
        {
            var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
            optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
            return new EvelynDerivedDbContext(optionsBuilder.Options);
        }

        public async Task SeedAsync(params object[] entities)
        {
            await using var dbContext = CreateDbContext();
            await dbContext.AddRangeAsync(entities);
            await dbContext.SaveChangesAsync();
        }

        public async Task<ContactEntity?> LoadContactAsync(string contactId)
        {
            await using var dbContext = CreateDbContext();
            return await dbContext.Contacts
                .AsNoTracking()
                .SingleOrDefaultAsync(contact => contact.Id == contactId);
        }

        public async Task<List<ContactEntity>> LoadContactsAsync()
        {
            await using var dbContext = CreateDbContext();
            return await dbContext.Contacts
                .AsNoTracking()
                .OrderBy(contact => contact.Id)
                .ToListAsync();
        }

        public async Task<List<ContactIdentityEntity>> LoadContactIdentitiesAsync()
        {
            await using var dbContext = CreateDbContext();
            return await dbContext.ContactIdentities
                .AsNoTracking()
                .OrderBy(identity => identity.Id)
                .ToListAsync();
        }

        public async Task<List<ContactAttributeEntity>> LoadContactAttributesAsync()
        {
            await using var dbContext = CreateDbContext();
            return await dbContext.ContactAttributes
                .AsNoTracking()
                .OrderBy(attribute => attribute.Id)
                .ToListAsync();
        }

        public async Task<List<ContactNoteEntity>> LoadContactNotesAsync()
        {
            await using var dbContext = CreateDbContext();
            return await dbContext.ContactNotes
                .AsNoTracking()
                .OrderBy(note => note.Id)
                .ToListAsync();
        }

        public async Task<List<ParticipationEntity>> LoadParticipationsAsync()
        {
            await using var dbContext = CreateDbContext();
            return await dbContext.Participations
                .AsNoTracking()
                .OrderBy(participation => participation.Id)
                .ToListAsync();
        }

        public static async Task<DerivedDatabaseFixture> CreateAsync()
        {
            string directoryPath = Path.Combine(Path.GetTempPath(), $"evelyn-tests-{Guid.NewGuid():N}");
            string databasePath = Path.Combine(directoryPath, "derived.db");
            var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
            optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
            await using var dbContext = new EvelynDerivedDbContext(optionsBuilder.Options);
            await dbContext.CreateAsync();
            await dbContext.MigrateAsync();
            return new DerivedDatabaseFixture(directoryPath, databasePath);
        }

        public ValueTask DisposeAsync()
        {
            if (Directory.Exists(directoryPath))
            {
                Directory.Delete(directoryPath, recursive: true);
            }

            return ValueTask.CompletedTask;
        }
    }
}
