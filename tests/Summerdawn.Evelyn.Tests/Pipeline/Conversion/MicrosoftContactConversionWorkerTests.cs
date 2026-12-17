using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Conversion;

namespace Summerdawn.Evelyn.Tests.Pipeline.Conversion;


public sealed class MicrosoftContactConversionWorkerTests
{
    [Fact]
    public async Task RunAsync_WithChangedSourceVersion_RefreshesMicrosoftDataAndPreservesContactProfile()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        var existingContact = new ContactEntity
        {
            Id = "contact-1",
            DisplayName = "Alice Example",
            GivenName = "Alicia",
            FamilyName = "Example",
            PrimaryCompany = "Example Ventures",
            PrimaryTitle = "Founder",
            Summary = "Keep this summary.",
            History = "Keep this history.",
            Relationship = ContactRelationship.Personal,
            RelationshipStrength = RelationshipStrength.Strong,
            NeedsEnrichment = false,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.MicrosoftContact,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            SourceReference = SourceReferenceCodec.Contact("microsoft-1"),
            SourceVersion = "old-change-key",
            Identities =
            [
                new ContactIdentityEntity
                {
                    Id = "identity-microsoft",
                    ContactId = "contact-1",
                    DisplayName = "Alice Example",
                    Type = ContactIdentityType.MicrosoftContactId,
                    Value = "microsoft-1",
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.MicrosoftContact,
                    SourceConfidence = 1.0,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.MicrosoftContactIdentity("microsoft-1"),
                    SourceVersion = "old-change-key",
                },
                new ContactIdentityEntity
                {
                    Id = "identity-email-old",
                    ContactId = "contact-1",
                    DisplayName = "Alice Example",
                    Type = ContactIdentityType.EmailAddress,
                    Value = "old@example.com",
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.MicrosoftContact,
                    SourceConfidence = 0.95,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.MicrosoftEmailIdentity("microsoft-1", "old@example.com"),
                    SourceVersion = "old-change-key",
                },
            ],
            Notes =
            [
                new ContactNoteEntity
                {
                    Id = "note-old",
                    ContactId = "contact-1",
                    Type = NoteType.ImportedNote,
                    Text = "Old note",
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.MicrosoftContact,
                },
            ],
        };

        await seedContext.Contacts.AddAsync(existingContact);
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        var worker = new MicrosoftContactConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                Contacts =
                [
                    new MicrosoftContactRecord("microsoft-1", "Alice Updated", "Alice", "Updated", "Updated Co", "Director", "New imported note", null, null, null,
                        """[{"name":"Alice Updated","address":"new@example.com"}]""", null, "new-change-key", DateTime.ParseAsUtc("2024-01-01T00:00:00Z"), DateTime.ParseAsUtc("2025-02-01T00:00:00Z")),
                ],
            },
            workerContext,
            new MicrosoftContactConversionProcessor(),
            NullLogger<MicrosoftContactConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 0, 1, 0, 1), result);

        await using var verifyContext = fixture.CreateDbContext();
        var persisted = await verifyContext.Contacts
            .Include(contact => contact.Identities)
            .Include(contact => contact.Notes)
            .SingleAsync();
        Assert.Equal("Alice Example", persisted.DisplayName);
        Assert.Equal("Alicia", persisted.GivenName);
        Assert.Equal("Example", persisted.FamilyName);
        Assert.Equal("Example Ventures", persisted.PrimaryCompany);
        Assert.Equal("Founder", persisted.PrimaryTitle);
        Assert.Equal("Keep this summary.", persisted.Summary);
        Assert.Equal("Keep this history.", persisted.History);
        Assert.Equal("Alice Updated", Assert.Single(persisted.Identities, identity => identity.Type == ContactIdentityType.MicrosoftContactId).DisplayName);
        Assert.True(persisted.NeedsEnrichment);
        Assert.Equal("new-change-key", persisted.SourceVersion);
        Assert.Single(persisted.Notes);
        Assert.Equal("New imported note", persisted.Notes.Single().Text);
        Assert.Equal("new@example.com", Assert.Single(persisted.Identities, identity => identity.Type == ContactIdentityType.EmailAddress).Value);
    }

    [Fact]
    public async Task RunAsync_WithoutIncomingChangeKey_UpdatesAndClearsStoredSourceVersion()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        var existingContact = new ContactEntity
        {
            Id = "contact-1",
            DisplayName = "Alice Example",
            PrimaryCompany = "Example Ventures",
            PrimaryTitle = "Founder",
            Summary = "Keep this summary.",
            NeedsEnrichment = false,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.MicrosoftContact,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            SourceReference = SourceReferenceCodec.Contact("microsoft-1"),
            SourceVersion = "old-change-key",
            Identities =
            [
                new ContactIdentityEntity
                {
                    Id = "identity-microsoft",
                    ContactId = "contact-1",
                    DisplayName = "Alice Example",
                    Type = ContactIdentityType.MicrosoftContactId,
                    Value = "microsoft-1",
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.MicrosoftContact,
                    SourceConfidence = 1.0,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.MicrosoftContactIdentity("microsoft-1"),
                    SourceVersion = "old-change-key",
                },
            ],
        };

        await seedContext.Contacts.AddAsync(existingContact);
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        var worker = new MicrosoftContactConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                Contacts =
                [
                    new MicrosoftContactRecord("microsoft-1", "Alice Updated", "Alice", "Updated", null, null, null, null, null, null,
                        """[{"name":"Alice Updated","address":"alice.updated@example.com"}]""", null, null, DateTime.ParseAsUtc("2024-01-01T00:00:00Z"), DateTime.ParseAsUtc("2025-02-01T00:00:00Z")),
                ],
            },
            workerContext,
            new MicrosoftContactConversionProcessor(),
            NullLogger<MicrosoftContactConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 0, 1, 0, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        var persisted = await verifyContext.Contacts
            .Include(contact => contact.Identities)
            .SingleAsync();
        Assert.Equal("Alice Example", persisted.DisplayName);
        Assert.Equal("Example Ventures", persisted.PrimaryCompany);
        Assert.Equal("Founder", persisted.PrimaryTitle);
        Assert.Equal("Keep this summary.", persisted.Summary);
        Assert.True(persisted.NeedsEnrichment);
        Assert.Null(persisted.GivenName);
        Assert.Null(persisted.FamilyName);
        Assert.Null(persisted.SourceVersion);
        Assert.All(persisted.Identities, identity => Assert.Null(identity.SourceVersion));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_WithMatchingPromotedInteractionContact_MergesIntoTouchedMicrosoftContact(bool updateExistingMicrosoftContact)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();

        if (updateExistingMicrosoftContact)
        {
            await seedContext.Contacts.AddAsync(
                new ContactEntity
                {
                    Id = "contact-microsoft",
                    DisplayName = "Alice Microsoft",
                    Summary = "Keep this summary.",
                    NeedsEnrichment = false,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.MicrosoftContact,
                    SourceConfidence = 1.0,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.Contact("microsoft-1"),
                    SourceVersion = "old-change-key",
                    Identities =
                    [
                        new ContactIdentityEntity
                        {
                            Id = "identity-microsoft",
                            ContactId = "contact-microsoft",
                            DisplayName = "Alice Microsoft",
                            Type = ContactIdentityType.MicrosoftContactId,
                            Value = "microsoft-1",
                            SourceMethod = DataSourceMethod.Deterministic,
                            SourceKind = DataSourceKind.MicrosoftContact,
                            SourceConfidence = 1.0,
                            SourceEvidence = "seed",
                            SourceReference = SourceReferenceCodec.MicrosoftContactIdentity("microsoft-1"),
                            SourceVersion = "old-change-key",
                        },
                        new ContactIdentityEntity
                        {
                            Id = "identity-microsoft-email-old",
                            ContactId = "contact-microsoft",
                            DisplayName = "Alice Microsoft",
                            Type = ContactIdentityType.EmailAddress,
                            Value = "old@example.com",
                            SourceMethod = DataSourceMethod.Deterministic,
                            SourceKind = DataSourceKind.MicrosoftContact,
                            SourceConfidence = 0.95,
                            SourceEvidence = "seed",
                            SourceReference = SourceReferenceCodec.MicrosoftEmailIdentity("microsoft-1", "old@example.com"),
                            SourceVersion = "old-change-key",
                        },
                    ],
                });
        }

        await seedContext.Contacts.AddAsync(
            new ContactEntity
            {
                Id = "contact-promoted",
                DisplayName = "Alice Promoted",
                History = "Should be discarded.",
                NeedsEnrichment = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.EmailConversation,
                SourceConfidence = 0.85,
                SourceEvidence = "seed promoted contact",
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-promoted-participant",
                        ContactId = "contact-promoted",
                        DisplayName = "Alice From Mail",
                        Type = ContactIdentityType.InteractionParticipant,
                        Value = "alice@example.com",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.EmailConversation,
                        SourceConfidence = 0.85,
                        SourceEvidence = "seed participant",
                    },
                    new ContactIdentityEntity
                    {
                        Id = "identity-promoted-linkedin",
                        ContactId = "contact-promoted",
                        DisplayName = "Alice Example",
                        Type = ContactIdentityType.LinkedInProfileUrl,
                        Value = "https://www.linkedin.com/in/alice-example/",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.LinkedInConnection,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed linkedin",
                    },
                ],
                Notes =
                [
                    new ContactNoteEntity
                    {
                        Id = "note-promoted",
                        ContactId = "contact-promoted",
                        Type = NoteType.ImportedNote,
                        Text = "Discard me",
                        SourceMethod = DataSourceMethod.Manual,
                        SourceKind = DataSourceKind.MicrosoftContact,
                    },
                ],
                Attributes =
                [
                    new ContactAttributeEntity
                    {
                        Id = "attribute-promoted",
                        ContactId = "contact-promoted",
                        Type = AttributeType.Location,
                        Value = "Berlin",
                        Stability = AttributeStability.Durable,
                        SourceMethod = DataSourceMethod.Manual,
                        SourceKind = DataSourceKind.MicrosoftContact,
                    },
                ],
            });
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        var worker = new MicrosoftContactConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                Contacts =
                [
                    updateExistingMicrosoftContact
                        ? new MicrosoftContactRecord("microsoft-1", "Alice Updated", "Alice", "Updated", null, null, null, null, null, null,
                            """[{"name":"Alice Updated","address":"old@example.com"},{"name":"Alice Updated","address":"alice@example.com"}]""", null, "new-change-key", DateTime.ParseAsUtc("2024-01-01T00:00:00Z"), DateTime.ParseAsUtc("2025-02-01T00:00:00Z"))
                        : new MicrosoftContactRecord("microsoft-1", "Alice Example", "Alice", "Example", null, null, null, null, null, null,
                            """[{"name":"Alice Example","address":"alice@example.com"}]""", null, "new-change-key", DateTime.ParseAsUtc("2024-01-01T00:00:00Z"), DateTime.ParseAsUtc("2025-02-01T00:00:00Z")),
                ],
            },
            workerContext,
            new MicrosoftContactConversionProcessor(),
            NullLogger<MicrosoftContactConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal(updateExistingMicrosoftContact ? (1, 0, 1, 0, 0) : (1, 1, 0, 0, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        var contacts = await verifyContext.Contacts
            .Include(contact => contact.Identities)
            .Include(contact => contact.Notes)
            .Include(contact => contact.Attributes)
            .OrderBy(contact => contact.Id)
            .ToListAsync();
        var survivor = Assert.Single(contacts);
        if (updateExistingMicrosoftContact)
        {
            Assert.Equal("contact-microsoft", survivor.Id);
        }

        Assert.Contains("Absorbed non-Microsoft contact 'contact-promoted'", survivor.SourceEvidence);
        Assert.Equal(updateExistingMicrosoftContact ? "Keep this summary." : null, survivor.Summary);
        Assert.Contains(survivor.Identities, identity => identity.Type == ContactIdentityType.MicrosoftContactId && identity.Value == "microsoft-1");
        Assert.Contains(survivor.Identities, identity => identity.Type == ContactIdentityType.EmailAddress && identity.Value == "alice@example.com");
        Assert.Contains(survivor.Identities, identity => identity.Id == "identity-promoted-participant" && identity.ContactId == survivor.Id);
        Assert.Contains(survivor.Identities, identity => identity.Id == "identity-promoted-linkedin" && identity.ContactId == survivor.Id);
        Assert.Empty(survivor.Notes);
        Assert.Empty(survivor.Attributes);
    }

    [Fact]
    public async Task RunAsync_WithMatchingUnresolvedInteractionParticipant_AttachesIdentityToCreatedMicrosoftContact()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await seedContext.ContactIdentities.AddAsync(
            new ContactIdentityEntity
            {
                Id = "identity-unresolved-participant",
                DisplayName = "Alice From Mail",
                Type = ContactIdentityType.InteractionParticipant,
                Value = "alice@example.com",
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.EmailConversation,
                SourceConfidence = 0.85,
                SourceEvidence = "seed participant",
            });
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        var worker = new MicrosoftContactConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                Contacts =
                [
                    new MicrosoftContactRecord("microsoft-1", "Alice Example", "Alice", "Example", null, null, null, null, null, null,
                        """[{"name":"Alice Example","address":"alice@example.com"}]""", null, "new-change-key", DateTime.ParseAsUtc("2024-01-01T00:00:00Z"), DateTime.ParseAsUtc("2025-02-01T00:00:00Z")),
                ],
            },
            workerContext,
            new MicrosoftContactConversionProcessor(),
            NullLogger<MicrosoftContactConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 1, 0, 0, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        var survivor = Assert.Single(await verifyContext.Contacts.Include(contact => contact.Identities).ToListAsync());
        Assert.Contains(survivor.Identities, identity => identity.Id == "identity-unresolved-participant" && identity.ContactId == survivor.Id);
    }

    [Fact]
    public async Task RunAsync_WithMatchingParticipantOnAnotherMicrosoftContact_SkipsMerge()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await seedContext.Contacts.AddAsync(
            new ContactEntity
            {
                Id = "contact-microsoft-existing",
                DisplayName = "Existing Microsoft Contact",
                NeedsEnrichment = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.MicrosoftContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                SourceReference = SourceReferenceCodec.Contact("microsoft-existing"),
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-microsoft-existing",
                        ContactId = "contact-microsoft-existing",
                        DisplayName = "Existing Microsoft Contact",
                        Type = ContactIdentityType.MicrosoftContactId,
                        Value = "microsoft-existing",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.MicrosoftContact,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                        SourceReference = SourceReferenceCodec.MicrosoftContactIdentity("microsoft-existing"),
                    },
                    new ContactIdentityEntity
                    {
                        Id = "identity-participant-existing",
                        ContactId = "contact-microsoft-existing",
                        DisplayName = "Shared Mailbox",
                        Type = ContactIdentityType.InteractionParticipant,
                        Value = "shared@example.com",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.EmailConversation,
                        SourceConfidence = 0.85,
                        SourceEvidence = "seed participant",
                    },
                ],
            });
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        var worker = new MicrosoftContactConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                Contacts =
                [
                    new MicrosoftContactRecord("microsoft-1", "New Microsoft Contact", "New", "Contact", null, null, null, null, null, null,
                        "[\"shared@example.com\"]", null, "new-change-key", DateTime.ParseAsUtc("2024-01-01T00:00:00Z"), DateTime.ParseAsUtc("2025-02-01T00:00:00Z")),
                ],
            },
            workerContext,
            new MicrosoftContactConversionProcessor(),
            NullLogger<MicrosoftContactConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 1, 0, 0, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        var contacts = await verifyContext.Contacts
            .Include(contact => contact.Identities)
            .OrderBy(contact => contact.Id)
            .ToListAsync();
        Assert.Equal(2, contacts.Count);
        Assert.Contains(contacts, contact => contact.Id == "contact-microsoft-existing");
        var newContact = contacts.Single(contact => contact.Id != "contact-microsoft-existing");
        Assert.DoesNotContain(newContact.Identities, identity => identity.Id == "identity-participant-existing");
    }
}
