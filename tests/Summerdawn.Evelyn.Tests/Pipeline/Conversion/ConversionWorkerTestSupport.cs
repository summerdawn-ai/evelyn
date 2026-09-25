using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Pipeline.Conversion;

internal static class ConversionWorkerTestSupport
{
    internal static async Task SeedContactWithEmailIdentityAsync(EvelynDerivedDbContext dbContext, string contactId, string displayName, string emailAddress)
    {
        await dbContext.Contacts.AddAsync(
            new ContactEntity
            {
                Id = contactId,
                DisplayName = displayName,
                NeedsEnrichment = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.MicrosoftContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = $"identity-{contactId}",
                        ContactId = contactId,
                        DisplayName = displayName,
                        Type = ContactIdentityType.EmailAddress,
                        Value = emailAddress,
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.MicrosoftContact,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });
    }

    internal sealed class FakeRawRepository : IEvelynRawRepository
    {
        public List<string> LoadedResources { get; } = [];

        public IReadOnlyList<MicrosoftContactRecord> Contacts { get; init; } = [];

        public IReadOnlyList<LinkedInConnectionRecord> LinkedInConnections { get; init; } = [];

        public IReadOnlyList<MicrosoftEmailRecord> EmailMessages { get; init; } = [];

        public IReadOnlyList<LinkedInMessageRecord> LinkedInMessages { get; init; } = [];

        public IReadOnlyList<MicrosoftEventRecord> CalendarEvents { get; init; } = [];

        public SqliteConnection OpenConnection() => new("Data Source=:memory:");

        public Task CreateAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task MigrateAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<MicrosoftContactRecord>> LoadContactsAsync(CancellationToken cancellationToken = default) => Load("Microsoft contacts", Contacts);

        public Task<IReadOnlyList<LinkedInConnectionRecord>> LoadLinkedInConnectionsAsync(CancellationToken cancellationToken = default) => Load("LinkedIn connections", LinkedInConnections);

        public Task<IReadOnlyList<MicrosoftEmailRecord>> LoadEmailMessagesAsync(CancellationToken cancellationToken = default) => Load("Microsoft email", EmailMessages);

        public Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(CancellationToken cancellationToken = default) => Load("LinkedIn inbox", LinkedInMessages);

        public Task<IReadOnlyList<MicrosoftEventRecord>> LoadCalendarEventsAsync(CancellationToken cancellationToken = default) => Load("Microsoft calendar", CalendarEvents);

        public Task<IReadOnlyList<MicrosoftEmailRecord>> LoadEmailMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MicrosoftEmailRecord>>(EmailMessages.Where(message => string.Equals(message.ConversationId, conversationId, StringComparison.OrdinalIgnoreCase)).ToArray());

        public Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(string conversationId, string? firstUtc, string? lastUtc,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LinkedInMessageRecord>>(LinkedInMessages.Where(message => string.Equals(message.ConversationId, conversationId, StringComparison.OrdinalIgnoreCase)).ToArray());

        public Task<MicrosoftEventRecord?> LoadCalendarEventAsync(string eventId, CancellationToken cancellationToken = default) =>
            Task.FromResult(CalendarEvents.FirstOrDefault(item => string.Equals(item.EventId, eventId, StringComparison.OrdinalIgnoreCase)));

        public Task<MicrosoftContactRecord?> LoadContactAsync(string contactId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Contacts.FirstOrDefault(contact => string.Equals(contact.ContactId, contactId, StringComparison.OrdinalIgnoreCase)));

        public Task<LinkedInConnectionRecord?> LoadLinkedInConnectionAsync(string profileUrl, CancellationToken cancellationToken = default) =>
            Task.FromResult(LinkedInConnections.FirstOrDefault(connection => string.Equals(connection.ProfileUrl, profileUrl, StringComparison.OrdinalIgnoreCase)));

        public Task<IReadOnlyDictionary<string, int>> CountRowsByTableAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<string, int>>(new Dictionary<string, int>());

        private Task<IReadOnlyList<T>> Load<T>(string resource, IReadOnlyList<T> rows)
        {
            LoadedResources.Add(resource);
            return Task.FromResult(rows);
        }
    }

}
