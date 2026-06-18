using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Conversion;

public sealed class LinkedInInteractionConverterTests
{
    [Fact]
    public async Task ConvertAsync_WithSplitConversation_ReturnsLinkedInInteraction()
    {
        var contactManager = new StubContactManager(("https://www.linkedin.com/in/alice-example", "Alice Example", "contact-alice"),
            ("https://www.linkedin.com/in/bob-example", "Bob Example", "contact-bob"));
        var converter = new LinkedInInteractionConverter(contactManager);

        SplitLinkedInConversation[] conversations =
        [
            new(
                "conversation-1",
                1,
                "ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-02T08:00:00Z",
                "2025-01-01T08:00:00Z",
                "2025-01-02T08:00:00Z",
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

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<ContactLookupIndex> GetLookupIndexAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ContactLookupIndex.Create(Array.Empty<ContactEntity>()));

        public Task<ContactResolutionResult?> ResolveOrCreateAsync(string? emailAddress, string? displayName, string? linkedInProfileUrl, DataSourceKind sourceKind,
            DataSourceMethod sourceMethod, bool allowCreate = true, CancellationToken cancellationToken = default)
            => Task.FromResult<ContactResolutionResult?>(null);

        public Task<ContactIdentityEntity?> GetOrCreateInteractionParticipantIdentityAsync(string? participantValue, string? displayName, DataSourceKind sourceKind, DataSourceMethod sourceMethod, CancellationToken cancellationToken = default)
        {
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
