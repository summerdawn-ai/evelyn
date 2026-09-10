using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Pipeline.Conversion;

namespace Summerdawn.Evelyn.Tests.Pipeline.Conversion;


public sealed class MicrosoftEventConversionProcessorTests
{
    [Fact]
    public async Task ConvertAsync_WithOrganizerAndAttendee_ReturnsCalendarInteraction()
    {
        var contactManager = new StubContactManager(("alice@example.com", "Alice Example", "contact-alice"), ("bob@example.com", "Bob Example", "contact-bob"));
        var converter = new MicrosoftEventConversionProcessor(contactManager, CreateFilter());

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

    [Fact]
    public async Task ConvertAsync_WithUnresolvedParticipants_StillReturnsCalendarInteraction()
    {
        var contactManager = new StubContactManager();
        var converter = new MicrosoftEventConversionProcessor(contactManager, CreateFilter());

        var events = new[]
        {
            ConvertTestData.CreateEvent(
                "event-1",
                "GenAI Zürich 2026",
                "Unknown Organizer",
                "unknown@example.com",
                "2025-02-01T12:00:00Z",
                "2025-02-01T13:00:00Z"),
        };

        var result = await converter.ConvertAsync(events);

        var interaction = Assert.Single(result);
        Assert.Equal(InteractionType.CalendarEvent, interaction.Type);
        Assert.Equal("GenAI Zürich 2026", interaction.Title);
        Assert.Empty(interaction.Participations);
    }

    private static IInteractionFilter CreateFilter() => new InteractionFilter(
        new UserIdentityHelper(
            Options.Create(
                new UserIdentityHelperOptions
                {
                    User = new UserOptions
                    {
                        Names = ["Björn%"],
                        EmailAddresses = ["maverick@elemental.ch"],
                    },
                })));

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
