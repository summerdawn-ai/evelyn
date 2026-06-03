using Summerdawn.Evelyn.Convert;

namespace Summerdawn.Evelyn.Tests.Convert;

public sealed class EventInteractionConverterTests
{
    [Fact]
    public async Task ConvertAsync_WithOrganizerAndAttendee_ReturnsCalendarInteraction()
    {
        var contactManager = new StubContactManager(
            ("alice@example.com", "Alice Example", "contact-alice"),
            ("bob@example.com", "Bob Example", "contact-bob"));
        var converter = new EventInteractionConverter(contactManager);

        var events = new[]
        {
            ConvertTestData.CreateEvent(
                "event-1",
                "Lunch with Bob",
                "Alice Example",
                "alice@example.com",
                "2025-02-01T12:00:00Z",
                "2025-02-01T13:00:00Z"),
        };

        var attendees = new[]
        {
            ConvertTestData.CreateAttendee("event-1", "Bob Example", "bob@example.com", 0),
        };

        var result = await converter.ConvertAsync(events, attendees);

        var interaction = Assert.Single(result);
        Assert.Equal("CalendarEvent", interaction.Type);
        Assert.Equal("Lunch with Bob", interaction.Title);
        Assert.Equal(2, interaction.Participations.Count);
    }

    private sealed class StubContactManager(params (string EmailAddress, string DisplayName, string ContactId)[] knownContacts) : IContactManager
    {
        private readonly Dictionary<string, ContactResolutionResult> knownContactsByEmail = knownContacts
            .ToDictionary(
                tuple => tuple.EmailAddress,
                tuple => new ContactResolutionResult(
                    ConvertTestData.CreateContact(tuple.ContactId, tuple.DisplayName, ("EmailAddress", tuple.EmailAddress)),
                    0.95,
                    $"Matched email address {tuple.EmailAddress}.",
                    false),
                StringComparer.OrdinalIgnoreCase);

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<ContactLookupIndex> GetLookupIndexAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ContactLookupIndex.Create(knownContactsByEmail.Values.Select(item => item.Contact).ToArray()));

        public Task<ContactResolutionResult?> ResolveOrCreateAsync(
            string? emailAddress,
            string? displayName,
            string? linkedInProfileUrl = null,
            bool allowCreate = true,
            CancellationToken cancellationToken = default)
        {
            if (emailAddress is not null &&
                knownContactsByEmail.TryGetValue(emailAddress, out var resolution))
            {
                return Task.FromResult<ContactResolutionResult?>(resolution);
            }

            return Task.FromResult<ContactResolutionResult?>(null);
        }
    }
}
