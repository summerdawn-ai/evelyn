using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.Tests.Pipeline.Refinement;

public sealed class ContactDeduplicationWorkerTests
{
    [Fact]
    public async Task RunAsync_WithNoVisibleParticipations_AndIdentityEligibleForDeletion_DeletesWithoutCallingAgent()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateIdentity("identity-1"), CreateInteraction("interaction-1", needsEnrichment: false, isIrrelevant: true),
            CreateParticipation("participation-1", "identity-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        bool agentCalled = false;
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicationProcessor(_ =>
            {
                agentCalled = true;
                return new ContactDeduplicationDecision(ContactDeduplicationAction.Delete, null, "No meaningful evidence");
            }),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("identity-1");
        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.False(agentCalled);
        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Deleted, result.Status);
        Assert.Empty(identities);
    }

    [Fact]
    public async Task RunAsync_WithNoVisibleParticipations_ForLinkedInProfile_StillUsesAgentDecision()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateIdentity("identity-1", displayName: "Alice Example", value: "https://www.linkedin.com/in/alice-example",
                type: ContactIdentityType.LinkedInProfileUrl),
            CreateInteraction("interaction-1", needsEnrichment: false, isIrrelevant: true),
            CreateParticipation("participation-1", "identity-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        bool agentCalled = false;
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicationProcessor(_ =>
            {
                agentCalled = true;
                return new ContactDeduplicationDecision(ContactDeduplicationAction.Promote, null, "Distinct participant worth keeping");
            }),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("identity-1");
        var identity = await fixture.LoadContactIdentityAsync("identity-1");
        var contacts = await fixture.LoadContactsAsync();

        Assert.True(agentCalled);
        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Promoted, result.Status);
        Assert.Equal(identity!.ContactId, contacts.Single().Id);
    }

    [Fact]
    public async Task RunAsync_WithUnenrichedParticipation_SkipsIdentity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateIdentity("identity-1"), CreateInteraction("interaction-1", needsEnrichment: true),
            CreateParticipation("participation-1", "identity-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicationProcessor(_ => throw new Xunit.Sdk.XunitException("Agent should not be called.")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("identity-1");
        var identity = await fixture.LoadContactIdentityAsync("identity-1");

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Skipped, result.Status);
        Assert.NotNull(identity);
        Assert.Null(identity.ContactId);
    }

    [Theory]
    [InlineData(ContactIdentityType.MicrosoftContactId, false, true)]
    [InlineData(ContactIdentityType.LinkedInProfileUrl, false, true)]
    [InlineData(ContactIdentityType.InteractionParticipant, false, false)]
    [InlineData(ContactIdentityType.InteractionMention, false, false)]
    [InlineData(ContactIdentityType.InteractionMention, true, true)]
    public async Task RunAsync_WithAttachDecision_QueuesEnrichmentOnlyForProfileIdentities(ContactIdentityType type, bool pending, bool expected)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        var target = CreateContact("contact-1", "Alice Example", lastRollupUtc: new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        target.NeedsEnrichment = pending;
        await fixture.SeedAsync(
            CreateIdentity("identity-1", value: "alice", type: type),
            target,
            CreateInteraction("interaction-1", needsEnrichment: false, summary: "Met at the AI meetup."),
            CreateParticipation("participation-1", "identity-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicationProcessor(_ => new ContactDeduplicationDecision(ContactDeduplicationAction.Attach, "contact-1", "Same person as existing contact")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("identity-1");
        var identity = await fixture.LoadContactIdentityAsync("identity-1");
        var contact = await fixture.LoadContactAsync("contact-1");

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Attached, result.Status);
        Assert.Equal("contact-1", identity!.ContactId);
        Assert.NotNull(contact);
        Assert.Equal("Alice Example", contact.DisplayName);
        Assert.Equal(expected, contact.NeedsEnrichment);
        Assert.Equal(new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), contact.LastRollupUtc);
        Assert.Null(contact.GivenName);
        Assert.Null(contact.FamilyName);
        Assert.Contains("Same person as existing contact", identity.SourceEvidence);
    }

    [Fact]
    public async Task RunAsync_WithPromoteDecision_CreatesNewContactAndAttachesIdentity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateIdentity("identity-1", displayName: "Charles Bennett", sourceKind: DataSourceKind.CalendarEvent, sourceMethod: DataSourceMethod.Llm),
            CreateInteraction("interaction-1", needsEnrichment: false, summary: "Dinner with Charles."),
            CreateParticipation("participation-1", "identity-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicationProcessor(_ => new ContactDeduplicationDecision(ContactDeduplicationAction.Promote, null, "Distinct person worth keeping")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("identity-1");
        var identity = await fixture.LoadContactIdentityAsync("identity-1");
        var contacts = await fixture.LoadContactsAsync();

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Promoted, result.Status);
        var contact = Assert.Single(contacts);
        Assert.Equal(contact.Id, identity!.ContactId);
        Assert.Equal("Charles Bennett", contact.DisplayName);
        Assert.True(contact.NeedsEnrichment);
        Assert.Null(contact.LastRollupUtc);
        Assert.Equal(DataSourceMethod.Llm, contact.SourceMethod);
        Assert.Contains("Distinct person worth keeping", contact.SourceEvidence);
    }

    [Fact]
    public async Task RunAsync_WithSkipDecision_LeavesIdentityUnresolved()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateIdentity("identity-1", displayName: "Charles", sourceKind: DataSourceKind.CalendarEvent, sourceMethod: DataSourceMethod.Llm),
            CreateInteraction("interaction-1", needsEnrichment: false, summary: "Lunch with Charles."),
            CreateParticipation("participation-1", "identity-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicationProcessor(_ => new ContactDeduplicationDecision(ContactDeduplicationAction.Skip, null, "Only a first-name mention")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("identity-1");
        var identity = await fixture.LoadContactIdentityAsync("identity-1");
        var contacts = await fixture.LoadContactsAsync();

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Skipped, result.Status);
        Assert.Null(identity!.ContactId);
        Assert.Empty(contacts);
    }

    [Fact]
    public async Task RunAsync_WithDeleteDecision_ForLinkedInProfileUrl_PromotesInstead()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateIdentity("identity-1", displayName: "Ahmed Abdelsadek", value: "https://www.linkedin.com/in/ahmed-abdelsadek", type: ContactIdentityType.LinkedInProfileUrl),
            CreateInteraction("interaction-1", needsEnrichment: false, summary: "Met Ahmed at a cloud meetup."),
            CreateParticipation("participation-1", "identity-1", "interaction-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicationProcessor(_ => new ContactDeduplicationDecision(ContactDeduplicationAction.Delete, null, "Protected LinkedIn profile")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("identity-1");
        var identity = await fixture.LoadContactIdentityAsync("identity-1");
        var contacts = await fixture.LoadContactsAsync();

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Promoted, result.Status);
        Assert.Equal(identity!.ContactId, contacts.Single().Id);
    }

    [Fact]
    public async Task RunAsync_WhenIdentityAlreadyAttached_Skips()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateContact("contact-1", "Alice Example"), CreateIdentity("identity-1", contactId: "contact-1"));
        await using var dbContext = fixture.CreateDbContext();
        var worker = new ContactDeduplicationWorker(
            dbContext,
            new FakeContactDeduplicationProcessor(_ => throw new Xunit.Sdk.XunitException("Agent should not be called.")),
            NullLogger<ContactDeduplicationWorker>.Instance);

        var result = await worker.RunAsync("identity-1");

        Assert.Equal(ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Skipped, result.Status);
        Assert.Equal("contact-1", result.ContactId);
    }

    private static ContactEntity CreateContact(string id, string displayName, DateTime? lastRollupUtc = null) =>
        new()
        {
            Id = id,
            DisplayName = displayName,
            LastRollupUtc = lastRollupUtc,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.MicrosoftContact,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private static ContactIdentityEntity CreateIdentity(string id, string? contactId = null, string? displayName = "Alice Example", string? value = null,
        ContactIdentityType type = ContactIdentityType.InteractionMention, DataSourceKind sourceKind = DataSourceKind.LinkedInConversation,
        DataSourceMethod sourceMethod = DataSourceMethod.Deterministic) =>
        new()
        {
            Id = id,
            ContactId = contactId,
            DisplayName = displayName,
            Type = type,
            Value = value,
            SourceMethod = sourceMethod,
            SourceKind = sourceKind,
            SourceConfidence = 0.6,
            SourceEvidence = "seed",
        };

    private static InteractionEntity CreateInteraction(string id, bool needsEnrichment, string? summary = null, bool isIrrelevant = false) =>
        new()
        {
            Id = id,
            Type = InteractionType.EmailConversation,
            Summary = summary,
            IsIrrelevant = isIrrelevant,
            StartedAtUtc = DateTime.ParseAsUtc("2024-01-01T00:00:00Z"),
            EndedAtUtc = DateTime.ParseAsUtc("2024-01-01T00:00:00Z"),
            NeedsEnrichment = needsEnrichment,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            SourceReference = $"seed:{id}",
        };

    private static ParticipationEntity CreateParticipation(string id, string contactIdentityId, string interactionId) =>
        new()
        {
            Id = id,
            ContactIdentityId = contactIdentityId,
            InteractionId = interactionId,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private sealed class FakeContactDeduplicationProcessor(Func<ContactDeduplicationContext, ContactDeduplicationDecision> handler) : IContactDeduplicationProcessor
    {
        public Task<ContactDeduplicationDecision> DeduplicateAsync(ContactDeduplicationContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(handler(context));
    }

}
