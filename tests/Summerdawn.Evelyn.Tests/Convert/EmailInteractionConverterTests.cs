using Summerdawn.Evelyn.Convert;

namespace Summerdawn.Evelyn.Tests.Convert;

public sealed class EmailInteractionConverterTests
{
    [Fact]
    public async Task ConvertAsync_WithResolvedParticipants_ReturnsInteractionWithParticipations()
    {
        var contactManager = new StubContactManager(
            ("alice@example.com", "Alice Example", "contact-alice"),
            ("bob@example.com", "Bob Example", "contact-bob"));
        var converter = new EmailInteractionConverter(contactManager);

        SplitEmailConversation[] conversations =
        [
            new(
                "conversation-1",
                0,
                "EmailConversation:ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-02T09:00:00Z",
                "2025-01-01T08:00:00Z",
                "2025-01-02T09:00:00Z",
                [
                    ConvertTestData.CreateMessage(
                        "message-1", "conversation-1", "Re: Coffee next week", "2025-01-01T08:00:00Z"),
                    ConvertTestData.CreateMessage(
                        "message-2", "conversation-1", "Coffee next week", "2025-01-02T09:00:00Z"),
                ]),
        ];

        var participants = new[]
        {
            ConvertTestData.CreateParticipant("message-1", "to", "Alice Example", "alice@example.com", 1),
            ConvertTestData.CreateParticipant("message-2", "to", "Bob Example", "bob@example.com", 1),
            ConvertTestData.CreateParticipant("message-1", "from", "Bjorn Jarisch", "maverick@elemental.ch", 0),
        };

        var result = await converter.ConvertAsync(conversations, participants);

        var interaction = Assert.Single(result);
        Assert.Equal("EmailConversation", interaction.Type);
        Assert.Equal("Coffee next week", interaction.Title);
        Assert.Equal(2, interaction.Participations.Count);
        Assert.Equal(
            ["contact-alice", "contact-bob"],
            interaction.Participations.Select(participation => participation.ContactId).OrderBy(id => id).ToArray());
    }

    [Fact]
    public async Task ConvertAsync_WithMoreThanFiveExternalPeople_ReturnsNoInteractions()
    {
        var contactManager = new StubContactManager(
            ("one@example.com", "One Example", "contact-1"),
            ("two@example.com", "Two Example", "contact-2"),
            ("three@example.com", "Three Example", "contact-3"),
            ("four@example.com", "Four Example", "contact-4"),
            ("five@example.com", "Five Example", "contact-5"),
            ("six@example.com", "Six Example", "contact-6"));
        var converter = new EmailInteractionConverter(contactManager);

        SplitEmailConversation[] conversations =
        [
            new(
                "conversation-1", 0,
                "EmailConversation:ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-01T08:00:00Z",
                "2025-01-01T08:00:00Z", "2025-01-01T08:00:00Z",
                [ConvertTestData.CreateMessage("message-1", "conversation-1", "Group intro", "2025-01-01T08:00:00Z")]),
        ];

        var participants = new[]
        {
            ConvertTestData.CreateParticipant("message-1", "to", "One Example", "one@example.com", 1),
            ConvertTestData.CreateParticipant("message-1", "to", "Two Example", "two@example.com", 2),
            ConvertTestData.CreateParticipant("message-1", "to", "Three Example", "three@example.com", 3),
            ConvertTestData.CreateParticipant("message-1", "to", "Four Example", "four@example.com", 4),
            ConvertTestData.CreateParticipant("message-1", "to", "Five Example", "five@example.com", 5),
            ConvertTestData.CreateParticipant("message-1", "to", "Six Example", "six@example.com", 6),
        };

        var result = await converter.ConvertAsync(conversations, participants);

        Assert.Empty(result);
    }
    private sealed class StubContactManager(
        params (string EmailAddress, string DisplayName, string ContactId)[] knownContacts) : IContactManager
    {
        private readonly Dictionary<string, ContactResolutionResult> knownContactsByEmail = knownContacts
            .ToDictionary(
                tuple => tuple.EmailAddress,
                tuple => new ContactResolutionResult(
                    ConvertTestData.CreateContact(
                        tuple.ContactId, tuple.DisplayName, ("EmailAddress", tuple.EmailAddress)),
                    0.98,
                    $"Matched email address {tuple.EmailAddress}.",
                    false),
                StringComparer.OrdinalIgnoreCase);

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<ContactLookupIndex> GetLookupIndexAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(
                ContactLookupIndex.Create(knownContactsByEmail.Values.Select(item => item.Contact).ToArray()));

        public Task<ContactResolutionResult?> ResolveOrCreateAsync(
            string? emailAddress, string? displayName, string? linkedInProfileUrl = null, bool allowCreate = true,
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
