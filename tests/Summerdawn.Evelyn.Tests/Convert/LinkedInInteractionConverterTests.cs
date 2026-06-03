using Summerdawn.Evelyn.Convert;

namespace Summerdawn.Evelyn.Tests.Convert;

public sealed class LinkedInInteractionConverterTests
{
    [Fact]
    public async Task ConvertAsync_WithSplitConversation_ReturnsLinkedInInteraction()
    {
        var contactManager = new StubContactManager(
            ("https://www.linkedin.com/in/alice-example", "Alice Example", "contact-alice"),
            ("https://www.linkedin.com/in/bob-example", "Bob Example", "contact-bob"));
        var converter = new LinkedInInteractionConverter(contactManager);

        SplitLinkedInConversation[] conversations =
        [
            new(
                "conversation-1",
                1,
                "LinkedInConversation:ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-02T08:00:00Z",
                "2025-01-01T08:00:00Z",
                "2025-01-02T08:00:00Z",
                [
                    ConvertTestData.CreateLinkedInMessage(
                        1,
                        "conversation-1",
                        "2025-01-01T08:00:00Z",
                        "Founder intro",
                        "Alice Example",
                        "Bob Example",
                        "https://www.linkedin.com/in/alice-example",
                        "[\"https://www.linkedin.com/in/bob-example\"]"),
                ]),
        ];

        var result = await converter.ConvertAsync(conversations);

        var interaction = Assert.Single(result);
        Assert.Equal("LinkedInConversation", interaction.Type);
        Assert.Equal("Continued LinkedIn conversation: Founder intro", interaction.Title);
        Assert.Equal(2, interaction.Participations.Count);
    }

    private sealed class StubContactManager(params (string ProfileUrl, string DisplayName, string ContactId)[] knownContacts) : IContactManager
    {
        private readonly Dictionary<string, ContactResolutionResult> knownContactsByProfileUrl = knownContacts
            .ToDictionary(
                tuple => tuple.ProfileUrl,
                tuple => new ContactResolutionResult(
                    ConvertTestData.CreateContact(tuple.ContactId, tuple.DisplayName, ("LinkedInProfileUrl", tuple.ProfileUrl)),
                    1.0,
                    $"Matched LinkedIn profile URL {tuple.ProfileUrl}.",
                    false),
                StringComparer.OrdinalIgnoreCase);

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<ContactLookupIndex> GetLookupIndexAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ContactLookupIndex.Create(knownContactsByProfileUrl.Values.Select(item => item.Contact).ToArray()));

        public Task<ContactResolutionResult?> ResolveOrCreateAsync(
            string? emailAddress,
            string? displayName,
            string? linkedInProfileUrl = null,
            bool allowCreate = true,
            CancellationToken cancellationToken = default)
        {
            if (linkedInProfileUrl is not null &&
                knownContactsByProfileUrl.TryGetValue(linkedInProfileUrl, out var resolution))
            {
                return Task.FromResult<ContactResolutionResult?>(resolution);
            }

            return Task.FromResult<ContactResolutionResult?>(null);
        }
    }
}
