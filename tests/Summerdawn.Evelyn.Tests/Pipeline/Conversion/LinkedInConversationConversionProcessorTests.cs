using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Pipeline.Conversion;

namespace Summerdawn.Evelyn.Tests.Pipeline.Conversion;

public sealed class LinkedInConversationConversionProcessorTests
{
    [Fact]
    public async Task ConvertAsync_WithSplitConversation_ReturnsLinkedInInteraction()
    {
        var contactManager = new StubContactManager(("https://www.linkedin.com/in/alice-example", "Alice Example", "contact-alice"),
            ("https://www.linkedin.com/in/bob-example", "Bob Example", "contact-bob"));
        var converter = new LinkedInConversationConversionProcessor(contactManager, CreateFilter());

        SplitLinkedInConversation[] conversations =
        [
            new(
                "conversation-1",
                1,
                SourceReferenceCodec.LinkedInConversation("conversation-1", DateTime.ParseAsUtc("2025-01-01T08:00:00Z"), DateTime.ParseAsUtc("2025-01-02T08:00:00Z")),
                DateTime.ParseAsUtc("2025-01-01T08:00:00Z"),
                DateTime.ParseAsUtc("2025-01-02T08:00:00Z"),
                [
                    ConvertTestData.CreateLinkedInMessage(
                        1, "conversation-1", "2025-01-01T08:00:00Z", "Founder intro", "Alice Example", "Bob Example",
                        "https://www.linkedin.com/in/alice-example", "[\"https://www.linkedin.com/in/bob-example\"]"),
                ]),
        ];

        var result = await converter.ConvertAsync(conversations);

        var interaction = Assert.Single(result);
        Assert.Equal(InteractionType.LinkedInConversation, interaction.Type);
        Assert.Equal("Continued LinkedIn conversation: Founder intro", interaction.Title);
        Assert.Equal(2, interaction.Participations.Count);
    }

    [Fact]
    public async Task ConvertAsync_WithAnonymousLinkedInMember_StoresIrrelevantInteractionWithoutCreatingParticipants()
    {
        var contactManager = new StubContactManager();
        var converter = new LinkedInConversationConversionProcessor(contactManager, CreateFilter());

        SplitLinkedInConversation[] conversations =
        [
            new(
                "conversation-1",
                0,
                SourceReferenceCodec.LinkedInConversation("conversation-1", DateTime.ParseAsUtc("2025-01-01T08:00:00Z"), DateTime.ParseAsUtc("2025-01-01T08:00:00Z")),
                DateTime.ParseAsUtc("2025-01-01T08:00:00Z"),
                DateTime.ParseAsUtc("2025-01-01T08:00:00Z"),
                [
                    ConvertTestData.CreateLinkedInMessage(
                        1,
                        "conversation-1",
                        "2025-01-01T08:00:00Z",
                        "Looking for a New Challenge?",
                        "LinkedIn Member",
                        "Björn Jarisch"),
                ]),
        ];

        var result = await converter.ConvertAsync(conversations);

        var interaction = Assert.Single(result);
        Assert.True(interaction.IsIrrelevant);
        Assert.False(interaction.NeedsEnrichment);
        Assert.Empty(interaction.Participations);
        Assert.Equal(0, contactManager.ParticipantCreateCallCount);
    }

    private static IInteractionFilter CreateFilter() => new InteractionFilter(
        new UserIdentityHelper(
            Options.Create(
                new UserIdentityHelperOptions
                {
                    User = new UserOptions
                    {
                        Names = ["Björn%"],
                    },
                })));

    private sealed class StubContactManager(params (string ProfileUrl, string DisplayName, string ContactId)[] knownContacts) : IContactManager
    {
        private readonly Dictionary<string, ContactIdentityEntity> knownContactsByProfileUrl = knownContacts
            .ToDictionary(
                tuple => tuple.ProfileUrl,
                tuple => new ContactIdentityEntity
                {
                    Id = $"identity-{tuple.ContactId}",
                    ContactId = tuple.ContactId,
                    DisplayName = tuple.DisplayName,
                    Type = ContactIdentityType.InteractionParticipant,
                    Value = tuple.ProfileUrl,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.LinkedInConversation,
                    SourceConfidence = 1.0,
                    SourceEvidence = $"Matched LinkedIn profile URL {tuple.ProfileUrl}.",
                },
                StringComparer.OrdinalIgnoreCase);

        public int ParticipantCreateCallCount { get; private set; }

        public Task<ContactIdentityEntity?> GetOrCreateInteractionParticipantIdentityAsync(string? participantValue, string? displayName, DataSourceKind sourceKind, DataSourceMethod sourceMethod, CancellationToken cancellationToken = default)
        {
            ParticipantCreateCallCount++;
            if (participantValue is not null && knownContactsByProfileUrl.TryGetValue(participantValue, out var identity))
            {
                return Task.FromResult<ContactIdentityEntity?>(identity);
            }

            return Task.FromResult<ContactIdentityEntity?>(null);
        }

        public Task<ContactIdentityEntity?> GetOrCreateInteractionMentionIdentityAsync(string interactionId, string? displayName, string? evidence, DataSourceKind sourceKind, DataSourceMethod sourceMethod, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }
    }
}
