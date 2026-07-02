using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Conversion;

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
        public IReadOnlyList<MicrosoftContactRecord> Contacts { get; init; } = [];

        public IReadOnlyList<LinkedInConnectionRecord> LinkedInConnections { get; init; } = [];

        public IReadOnlyList<MicrosoftEmailRecord> EmailMessages { get; init; } = [];

        public IReadOnlyList<LinkedInMessageRecord> LinkedInMessages { get; init; } = [];

        public IReadOnlyList<MicrosoftEventRecord> CalendarEvents { get; init; } = [];

        public SqliteConnection OpenConnection() => throw new NotSupportedException();

        public Task CreateAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task MigrateAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<MicrosoftContactRecord>> LoadContactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Contacts);

        public Task<IReadOnlyList<LinkedInConnectionRecord>> LoadLinkedInConnectionsAsync(CancellationToken cancellationToken = default) => Task.FromResult(LinkedInConnections);

        public Task<IReadOnlyList<MicrosoftEmailRecord>> LoadEmailMessagesAsync(CancellationToken cancellationToken = default) => Task.FromResult(EmailMessages);

        public Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(CancellationToken cancellationToken = default) => Task.FromResult(LinkedInMessages);

        public Task<IReadOnlyList<MicrosoftEventRecord>> LoadCalendarEventsAsync(CancellationToken cancellationToken = default) => Task.FromResult(CalendarEvents);

        public Task<IReadOnlyList<MicrosoftEmailRecord>> LoadEmailMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(string conversationId, string? firstUtc, string? lastUtc,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MicrosoftEventRecord?> LoadCalendarEventAsync(string eventId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MicrosoftContactRecord?> LoadContactAsync(string contactId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<LinkedInConnectionRecord?> LoadLinkedInConnectionAsync(string profileUrl, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

}
