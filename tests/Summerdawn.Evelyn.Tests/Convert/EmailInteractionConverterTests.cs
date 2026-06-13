using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Tests.Convert;

public sealed class EmailInteractionConverterTests
{
    [Fact]
    public async Task ConvertAsync_WithResolvedParticipants_ReturnsInteractionWithParticipations()
    {
        var contactManager = new StubContactManager(("alice@example.com", "Alice Example", "contact-alice"), ("bob@example.com", "Bob Example", "contact-bob"));
        var converter = new EmailInteractionConverter(contactManager);

        SplitEmailConversation[] conversations =
        [
            new(
                "conversation-1",
                0,
                "ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-02T09:00:00Z",
                "2025-01-01T08:00:00Z",
                "2025-01-02T09:00:00Z",
                [
                    ConvertTestData.CreateMessage(
                        "message-1",
                        "conversation-1",
                        "Re: Coffee next week",
                        "2025-01-01T08:00:00Z",
                        participants:
                        [
                            ConvertTestData.CreateParticipant("to", "Alice Example", "alice@example.com", 1),
                            ConvertTestData.CreateParticipant("from", "Bjorn Jarisch", "maverick@elemental.ch", 0),
                        ]),
                    ConvertTestData.CreateMessage(
                        "message-2",
                        "conversation-1",
                        "Coffee next week",
                        "2025-01-02T09:00:00Z",
                        participants:
                        [
                            ConvertTestData.CreateParticipant("to", "Bob Example", "bob@example.com", 1),
                        ]),
                ]),
        ];

        var result = await converter.ConvertAsync(conversations);

        var interaction = Assert.Single(result);
        Assert.Equal(InteractionType.EmailConversation, interaction.Type);
        Assert.Equal("Coffee next week", interaction.Title);
        Assert.Equal(2, interaction.Participations.Count);
        Assert.Equal(["contact-alice", "contact-bob"], interaction.Participations.Select(participation => participation.ContactId).OrderBy(id => id).ToArray());
    }

    [Fact]
    public async Task ConvertAsync_WithMoreThanFiveExternalPeople_ReturnsNoInteractions()
    {
        var contactManager = new StubContactManager(("one@example.com", "One Example", "contact-1"),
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
                "ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-01T08:00:00Z",
                "2025-01-01T08:00:00Z", "2025-01-01T08:00:00Z",
                [
                    ConvertTestData.CreateMessage(
                        "message-1",
                        "conversation-1",
                        "Group intro",
                        "2025-01-01T08:00:00Z",
                        participants:
                        [
                            ConvertTestData.CreateParticipant("to", "One Example", "one@example.com", 1),
                            ConvertTestData.CreateParticipant("to", "Two Example", "two@example.com", 2),
                            ConvertTestData.CreateParticipant("to", "Three Example", "three@example.com", 3),
                            ConvertTestData.CreateParticipant("to", "Four Example", "four@example.com", 4),
                            ConvertTestData.CreateParticipant("to", "Five Example", "five@example.com", 5),
                            ConvertTestData.CreateParticipant("to", "Six Example", "six@example.com", 6),
                        ]),
                ]),
        ];

        var result = await converter.ConvertAsync(conversations);

        Assert.Empty(result);
    }
    private sealed class StubContactManager(params (string EmailAddress, string DisplayName, string ContactId)[] knownContacts) : IContactManager
    {
        private readonly Dictionary<string, ContactResolutionResult> knownContactsByEmail = knownContacts
            .ToDictionary(
                tuple => tuple.EmailAddress,
                tuple => new ContactResolutionResult(ConvertTestData.CreateContact(tuple.ContactId, tuple.DisplayName, (ContactIdentityType.EmailAddress, tuple.EmailAddress)),
                    0.98,
                    $"Matched email address {tuple.EmailAddress}.",
                    false),
                StringComparer.OrdinalIgnoreCase);

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<ContactLookupIndex> GetLookupIndexAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ContactLookupIndex.Create(knownContactsByEmail.Values.Select(item => item.Contact).ToArray()));

        public Task<ContactResolutionResult?> ResolveOrCreateAsync(string? emailAddress, string? displayName, string? linkedInProfileUrl, DataSourceKind sourceKind,
            DataSourceMethod sourceMethod, bool allowCreate = true, CancellationToken cancellationToken = default)
        {
            if (emailAddress is not null && knownContactsByEmail.TryGetValue(emailAddress, out var resolution))
            {
                return Task.FromResult<ContactResolutionResult?>(resolution);
            }

            return Task.FromResult<ContactResolutionResult?>(null);
        }
    }
}
