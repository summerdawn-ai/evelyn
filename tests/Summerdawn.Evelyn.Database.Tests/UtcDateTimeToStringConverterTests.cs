using System.Globalization;
using System.Text.RegularExpressions;

using Microsoft.Data.Sqlite;

using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Database.Tests;

public sealed partial class UtcDateTimeToStringConverterTests
{
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{7}Z$")]
    private static partial Regex RoundTripFormat();

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    public void ConvertToProvider_WithDateTimeKind_ReturnsUtcRoundTripText(DateTimeKind kind)
    {
        var value = DateTime.SpecifyKind(new DateTime(2026, 12, 20, 15, 0, 0).AddTicks(1234567), kind);
        var converter = new UtcDateTimeToStringConverter();

        object? text = converter.ConvertToProvider(value);

        var expectedUtc = kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
        Assert.Equal(expectedUtc.ToString("O", CultureInfo.InvariantCulture), text);
    }

    [Theory]
    [InlineData("2026-12-20T15:00:00.1234567Z")]
    [InlineData("2026-12-20 15:00:00.1234567")]
    [InlineData("2026-12-20T16:00:00.1234567+01:00")]
    public void ConvertFromProvider_WithStoredText_ReturnsUtcDateTime(string text)
    {
        var converter = new UtcDateTimeToStringConverter();

        var value = (DateTime)converter.ConvertFromProvider(text)!;

        Assert.Equal(new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc).AddTicks(1234567), value);
        Assert.Equal(DateTimeKind.Utc, value.Kind);
    }

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Local)]
    public async Task SaveChangesAsync_WithDateTimeKind_StoresInvariantUtcRoundTripText(DateTimeKind kind)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        var value = DateTime.SpecifyKind(new DateTime(2026, 12, 20, 15, 0, 0).AddTicks(1234567), kind);
        var expectedUtc = kind == DateTimeKind.Local
            ? value.ToUniversalTime()
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);

        await using (var dbContext = fixture.CreateDbContext())
        {
            dbContext.Contacts.Add(CreateContact("contact-1", value));
            await dbContext.SaveChangesAsync();
        }

        await using var readContext = fixture.CreateDbContext();
        var row = (await readContext.ExecuteReadOnlyQueryAsync("SELECT LastRollupUtc, CreatedUtc FROM Contact")).Single();
        Assert.Equal(expectedUtc.ToString("O", CultureInfo.InvariantCulture), row["LastRollupUtc"]);
        Assert.Matches(RoundTripFormat(), (string)row["CreatedUtc"]!);

        var contact = await readContext.Contacts.SingleAsync();
        Assert.Equal(expectedUtc, contact.LastRollupUtc);
        Assert.Equal(DateTimeKind.Utc, contact.LastRollupUtc?.Kind);
    }

    [Fact]
    public async Task SaveChangesAsync_WithNullDateTime_StoresNull()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();

        await using (var dbContext = fixture.CreateDbContext())
        {
            dbContext.Contacts.Add(CreateContact("contact-1", null));
            await dbContext.SaveChangesAsync();
        }

        await using var readContext = fixture.CreateDbContext();
        var row = (await readContext.ExecuteReadOnlyQueryAsync("SELECT LastRollupUtc FROM Contact")).Single();
        Assert.Null(row["LastRollupUtc"]);
        Assert.Null((await readContext.Contacts.SingleAsync()).LastRollupUtc);
    }

    [Fact]
    public async Task Query_WithFractionalSecondTimestamps_FiltersAndOrdersByInstant()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        var baseUtc = new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc);

        await using (var dbContext = fixture.CreateDbContext())
        {
            dbContext.Contacts.AddRange(
                CreateContact("late", baseUtc.AddSeconds(1)),
                CreateContact("whole", baseUtc),
                CreateContact("tick", baseUtc.AddTicks(1)),
                CreateContact("half", baseUtc.AddMilliseconds(500)));
            await dbContext.SaveChangesAsync();
        }

        await using var readContext = fixture.CreateDbContext();
        var ids = await readContext.Contacts
            .Where(contact => contact.LastRollupUtc > baseUtc)
            .OrderBy(contact => contact.LastRollupUtc)
            .Select(contact => contact.Id)
            .ToListAsync();

        Assert.Equal(["tick", "half", "late"], ids);
    }

    [Fact]
    public async Task SaveChangesAsync_WithAppContext_StoresInvariantUtcRoundTripText()
    {
        string directoryPath = Path.Combine(Path.GetTempPath(), $"evelyn-database-tests-{Guid.NewGuid():N}");
        string databasePath = Path.Combine(directoryPath, "app.db");
        Directory.CreateDirectory(directoryPath);

        try
        {
            await ManifestSqlRunner.CreateAsync(databasePath, "Summerdawn.Evelyn.Database.App");
            await ManifestSqlRunner.MigrateAsync(databasePath, "Summerdawn.Evelyn.Database.App");

            var options = new DbContextOptionsBuilder<EvelynAppDbContext>()
                .UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;")
                .Options;

            await using (var dbContext = new EvelynAppDbContext(options))
            {
                dbContext.FederationPeers.Add(new FederationPeerEntity
                {
                    Id = "peer-1",
                    Name = "Alice",
                    ApiKey = "key",
                    EndpointUrl = "https://example.com/",
                });
                await dbContext.SaveChangesAsync();
            }

            await using var readContext = new EvelynAppDbContext(options);
            var row = (await readContext.ExecuteReadOnlyQueryAsync("SELECT CreatedUtc, LastUpdatedUtc FROM FederationPeer")).Single();
            Assert.Matches(RoundTripFormat(), (string)row["CreatedUtc"]!);
            Assert.Matches(RoundTripFormat(), (string)row["LastUpdatedUtc"]!);

            var peer = await readContext.FederationPeers.SingleAsync();
            Assert.Equal(DateTimeKind.Utc, peer.CreatedUtc.Kind);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    private static ContactEntity CreateContact(string id, DateTime? lastRollupUtc) =>
        new()
        {
            Id = id,
            DisplayName = "Alice Example",
            NeedsEnrichment = true,
            LastRollupUtc = lastRollupUtc,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.MicrosoftContact,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };
}
