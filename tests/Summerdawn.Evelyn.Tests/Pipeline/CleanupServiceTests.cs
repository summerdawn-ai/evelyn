using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline;

namespace Summerdawn.Evelyn.Tests.Pipeline;

public sealed class CleanupServiceTests
{
    private static readonly DateTime ConversionStart = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("Completed")]
    [InlineData("Interrupted")]
    [InlineData("Faulted")]
    public async Task CleanupMicrosoftAsync_OverlappingRuns_DeletesOnlyCoveredRowsOutsidePendingWindows(string state)
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        await using var derived = fixture.CreateDerivedDbContext();
        await using var raw = new SqliteEvelynRawRepositoryForCleanup(Path.Combine(fixture.DirectoryPath, "raw.db"));
        var service = new CleanupService(raw, derived, NullLogger<CleanupService>.Instance);
        await using var db = OpenRaw(fixture);
        await ExecuteAsync(db, $$"""
            INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc) VALUES
                ('old','Import','MicrosoftEmail','{{state}}','{}','2026-09-30','2026-10-01T11:59:59.9999999Z'),
                ('tie','Import','MicrosoftEmail','{{state}}','{}','2026-09-30','2026-10-01T12:00:00Z'),
                ('late','Import','MicrosoftEmail','{{state}}','{}','2026-09-30','2026-10-01T12:00:01Z'),
                ('active','Import','MicrosoftEmail','Running','{}','2026-09-30','2026-09-30'),
                ('unknown','Import','MicrosoftEmail','Unknown','{}','2026-09-30','2026-09-30'),
                ('event','Import','MicrosoftEvent','Completed','{}','2026-09-30','2026-09-30');
            INSERT INTO MicrosoftEmail (MessageId, ConversationId, ReceivedAtUtc, RunReference, RawJson) VALUES
                ('a','thread','2026-09-01T10:00:00Z','RunId=old','{}'),
                ('b','thread','2026-09-01T11:00:00Z','RunId=old','{}'),
                ('c','thread','2026-09-01T11:00:00.001Z','RunId=old','{}'),
                ('filtered',NULL,NULL,'RunId=old','{}');
            UPDATE MicrosoftEmail SET SentAtUtc = '2026-09-01T09:59:55Z' WHERE MessageId = 'a';
            INSERT INTO MicrosoftEmail (MessageId, ConversationId, RunReference, RawJson)
                SELECT Id, 'thread', 'RunId=' || Id, '{}' FROM Run WHERE Id <> 'old';
            INSERT INTO MicrosoftEmail (MessageId, RunReference, RawJson) VALUES ('missing','RunId=unknown','{}');
            INSERT INTO MicrosoftEvent (EventId, RunReference, RawJson) VALUES ('event','RunId=event','{}');
            """);
        derived.Runs.AddRange(Conversion("MicrosoftEmail", ConversionStart), Conversion("MicrosoftEmail", ConversionStart.AddDays(1), "Faulted"),
            Conversion("MicrosoftEvent", ConversionStart, "Faulted"));
        await derived.SaveChangesAsync();
        await derived.Database.ExecuteSqlRawAsync("""
            INSERT INTO Interaction (Id, Type, NeedsEnrichment, SourceMethod, SourceKind, SourceReference, CreatedUtc, LastUpdatedUtc)
            VALUES ('i','EmailConversation',1,'Deterministic','EmailConversation',
                'ConversationId=thread;First=2026-09-01T10:00:00.0000000Z;Last=2026-09-01T11:00:00.0000000Z','2026-09-30','2026-09-30');
            """);

        var email = await service.CleanupMicrosoftAsync(MicrosoftResource.Email);
        var calendar = await service.CleanupMicrosoftAsync(MicrosoftResource.Calendar);

        Assert.Equal(new CleanupResult(10, 2), email);
        Assert.Equal(8, email.RetainedCount);
        Assert.Equal(new CleanupResult(1, 0), calendar);

        Assert.Equal("a,active,b,event,late,missing,tie,unknown", await ScalarAsync(db, "SELECT group_concat(MessageId, ',' ORDER BY MessageId) FROM MicrosoftEmail"));
        Assert.Equal(1, await raw.CountAsync("MicrosoftEvent"));
        Assert.Equal(2L, await ScalarAsync(db, "SELECT json_extract(DetailsJson, '$.deleted') FROM Run WHERE Operation='Cleanup' AND Type='MicrosoftEmail'"));
        Assert.Equal(2L, await ScalarAsync(db, "SELECT COUNT(*) FROM Run WHERE Operation='Cleanup' AND State='Completed'"));
        var interaction = await derived.Interactions.AsNoTracking().SingleAsync();
        Assert.True(interaction.NeedsEnrichment);
        Assert.Equal("ConversationId=thread;First=2026-09-01T10:00:00.0000000Z;Last=2026-09-01T11:00:00.0000000Z", interaction.SourceReference);

        await derived.Database.ExecuteSqlRawAsync("UPDATE Interaction SET NeedsEnrichment = 0");
        await service.CleanupMicrosoftAsync(MicrosoftResource.Email);
        Assert.Equal(6, await raw.CountAsync("MicrosoftEmail"));
    }

    [Fact]
    public async Task Cleanup_PendingSources_RetainsOnlyRequiredInputsUntilRefinementFinishes()
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        await using var derived = fixture.CreateDerivedDbContext();
        await using var raw = new SqliteEvelynRawRepositoryForCleanup(Path.Combine(fixture.DirectoryPath, "raw.db"));
        await using var db = OpenRaw(fixture);
        var service = new CleanupService(raw, derived, NullLogger<CleanupService>.Instance);
        string[] resources = ["MicrosoftContact", "MicrosoftEmail", "MicrosoftEvent", "LinkedInConnection", "LinkedInMessage"];
        foreach (string resource in resources)
        {
            await using var command = db.CreateCommand();
            command.CommandText = """
                INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
                VALUES ($type, 'Import', $type, 'Completed', '{}', '2026-09-30', '2026-09-30')
                """;
            command.Parameters.AddWithValue("$type", resource);
            await command.ExecuteNonQueryAsync();
            derived.Runs.Add(Conversion(resource, ConversionStart));
        }

        await derived.SaveChangesAsync();

        await ExecuteAsync(db, """
            INSERT INTO MicrosoftContact (ContactId, RunReference, RawJson) VALUES ('m','RunId=MicrosoftContact','{}'), ('other','RunId=MicrosoftContact','{}');
            INSERT INTO MicrosoftEvent (EventId, RunReference, RawJson) VALUES ('e','RunId=MicrosoftEvent','{}'), ('other','RunId=MicrosoftEvent','{}');
            INSERT INTO LinkedInConnection (ProfileUrl, RunReference, RawJson) VALUES ('profile','RunId=LinkedInConnection','{}'),
                ('unresolved','RunId=LinkedInConnection','{}'), ('other','RunId=LinkedInConnection','{}');
            INSERT INTO LinkedInMessage (ConversationId, SentAtUtc, RunReference, RawJson) VALUES
                ('thread','2026-09-01T10:30:00Z','RunId=LinkedInMessage','{}'), ('other','2026-09-01T10:30:00Z','RunId=LinkedInMessage','{}');
            """);
        await derived.Database.ExecuteSqlRawAsync("""
            INSERT INTO Contact (Id, NeedsEnrichment, SourceMethod, SourceKind, SourceReference, CreatedUtc, LastUpdatedUtc)
                VALUES ('contact',1,'Deterministic','MicrosoftContact','ContactId=m','2026-09-30','2026-09-30');
            INSERT INTO ContactIdentity (Id, ContactId, Type, Value, SourceMethod, SourceKind, CreatedUtc, LastUpdatedUtc) VALUES
                ('attached','contact','LinkedInProfileUrl','PROFILE','Deterministic','LinkedInConnection','2026-09-30','2026-09-30'),
                ('pending',NULL,'LinkedInProfileUrl','unresolved','Deterministic','LinkedInConnection','2026-09-30','2026-09-30');
            INSERT INTO Interaction (Id, Type, NeedsEnrichment, SourceMethod, SourceKind, SourceReference, CreatedUtc, LastUpdatedUtc) VALUES
                ('event','CalendarEvent',1,'Deterministic','CalendarEvent','EventId=e','2026-09-30','2026-09-30'),
                ('thread','LinkedInConversation',1,'Deterministic','LinkedInConversation',
                    'ConversationId=thread;First=2026-09-01T10:00:00Z;Last=2026-09-01T11:00:00Z','2026-09-30','2026-09-30');
            """);

        await CleanupAllAsync();

        Assert.Equal("m", await ScalarAsync(db, "SELECT group_concat(ContactId) FROM MicrosoftContact"));
        Assert.Equal("e", await ScalarAsync(db, "SELECT group_concat(EventId) FROM MicrosoftEvent"));
        Assert.Equal("profile,unresolved", await ScalarAsync(db, "SELECT group_concat(ProfileUrl, ',' ORDER BY ProfileUrl) FROM LinkedInConnection"));
        Assert.Equal("thread", await ScalarAsync(db, "SELECT group_concat(ConversationId) FROM LinkedInMessage"));
        Assert.Equal(2, await derived.ContactIdentities.CountAsync());
        Assert.Equal(2, await derived.Interactions.CountAsync());

        await derived.Database.ExecuteSqlRawAsync("UPDATE ContactIdentity SET ContactId='contact'; UPDATE Contact SET NeedsEnrichment=0; UPDATE Interaction SET NeedsEnrichment=0;");
        await CleanupAllAsync();
        foreach (string resource in resources)
        {
            Assert.Equal(0, await raw.CountAsync(resource));
        }

        Assert.Equal(5, await derived.Runs.CountAsync());

        async Task CleanupAllAsync()
        {
            foreach (var resource in Enum.GetValues<MicrosoftResource>())
            {
                await service.CleanupMicrosoftAsync(resource);
            }

            foreach (var resource in Enum.GetValues<LinkedInResource>())
            {
                await service.CleanupLinkedInAsync(resource);
            }
        }
    }

    [Fact]
    public async Task CleanupLinkedInAsync_WhenCanceled_RecordsCancellationWithoutDeletingPayloads()
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        await using var derived = fixture.CreateDerivedDbContext();
        await using var raw = new SqliteEvelynRawRepositoryForCleanup(Path.Combine(fixture.DirectoryPath, "raw.db"));
        await using var db = OpenRaw(fixture);
        var service = new CleanupService(raw, derived, NullLogger<CleanupService>.Instance);
        await ExecuteAsync(db, "INSERT INTO LinkedInConnection (ProfileUrl, RunReference, RawJson) VALUES ('a','RunId=run','{}')");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.CleanupLinkedInAsync(LinkedInResource.Connections,
            force: true, cancellationToken: new CancellationToken(canceled: true)));

        Assert.Equal(1, await raw.CountAsync("LinkedInConnection"));
        Assert.Equal("Canceled", await ScalarAsync(db, "SELECT State FROM Run WHERE Operation='Cleanup' AND Type='LinkedInConnection'"));
    }

    [Fact]
    public async Task DeleteAsync_AnotherProcessReplacesSelectedRow_GuardsOriginalReferenceAndCountsOnlyAffectedRows()
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        await using var raw = new SqliteEvelynRawRepositoryForCleanup(Path.Combine(fixture.DirectoryPath, "raw.db"));
        await using var db = OpenRaw(fixture);
        await ExecuteAsync(db, """
            INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
                VALUES ('old','Import','MicrosoftEmail','Completed','{}','2026-09-30','2026-09-30');
            INSERT INTO MicrosoftEmail (MessageId, ConversationId, RunReference, RawJson) VALUES ('a','first','RunId=old','{}'), ('b','second','RunId=old','{}');
            """);

        List<(object Id, string RunReference)> candidates = [];
        await foreach (var candidate in raw.LoadCleanupCandidatesAsync("MicrosoftEmail", includeMetadata: true))
        {
            candidates.Add((candidate.Id, candidate.RunReference));
        }

        await ExecuteAsync(db, "INSERT OR REPLACE INTO MicrosoftEmail (MessageId, RunReference, RawJson) VALUES ('a','RunId=new','{}')");
        await raw.BeginTransactionAsync();
        int deleted = await raw.DeleteAsync("MicrosoftEmail", candidates);
        await raw.CommitTransactionAsync();

        Assert.Equal(1, deleted);
        Assert.Equal("RunId=new", await ScalarAsync(db, "SELECT group_concat(RunReference) FROM MicrosoftEmail"));
    }

    private static RunEntity Conversion(string type, DateTime start, string state = "Completed") => new()
    {
        Operation = "Convert",
        Type = type,
        State = state,
        DetailsJson = "{}",
        CreatedAtUtc = start,
        UpdatedAtUtc = start.AddSeconds(1),
    };

    private static SqliteConnection OpenRaw(PipelineDatabaseFixture fixture)
    {
        var db = new SqliteConnection($"Data Source={Path.Combine(fixture.DirectoryPath, "raw.db")};Pooling=False");
        db.Open();
        return db;
    }

    private static async Task ExecuteAsync(SqliteConnection db, string sql)
    {
        await using var command = db.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<object?> ScalarAsync(SqliteConnection db, string sql)
    {
        await using var command = db.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }
}
