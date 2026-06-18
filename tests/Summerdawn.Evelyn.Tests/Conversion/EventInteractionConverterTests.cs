using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Conversion;

public sealed class EventInteractionConverterTests
{
    [Fact]
    public async Task ConvertAsync_WithOrganizerAndAttendee_ReturnsCalendarInteraction()
    {
        var contactManager = new StubContactManager(("alice@example.com", "Alice Example", "contact-alice"), ("bob@example.com", "Bob Example", "contact-bob"));
        var converter = new EventInteractionConverter(contactManager);

        var events = new[]
        {
            ConvertTestData.CreateEvent(
                "event-1",
                "Lunch with Bob",
                "Alice Example",
                "alice@example.com",
                "2025-02-01T12:00:00Z",
                "2025-02-01T13:00:00Z",
                ConvertTestData.CreateAttendee("Bob Example", "bob@example.com", 0)),
        };

        var result = await converter.ConvertAsync(events);

        var interaction = Assert.Single(result);
        Assert.Equal(InteractionType.CalendarEvent, interaction.Type);
        Assert.Equal("Lunch with Bob", interaction.Title);
        Assert.Equal(2, interaction.Participations.Count);
    }

    private sealed class StubContactManager(params (string EmailAddress, string DisplayName, string ContactId)[] knownContacts) : IContactManager
    {
        private readonly Dictionary<string, ContactIdentityEntity> knownContactsByEmail = knownContacts
            .ToDictionary(
                tuple => tuple.EmailAddress,
                tuple => new ContactIdentityEntity
                {
                    Id = $"identity-{tuple.ContactId}",
                    ContactId = tuple.ContactId,
                    DisplayName = tuple.DisplayName,
                    Type = ContactIdentityType.InteractionParticipant,
                    Value = tuple.EmailAddress,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.CalendarEvent,
                    SourceConfidence = 0.95,
                    SourceEvidence = $"Matched email address {tuple.EmailAddress}.",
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
            if (participantValue is not null && knownContactsByEmail.TryGetValue(participantValue, out var identity))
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
