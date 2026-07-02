using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Database;

public sealed class EvelynDbContextAuditTimestampTests
{
    [Fact]
    public async Task SaveChangesAsync_WithNewTrackedEntity_SetsCreatedAndLastUpdatedUtc()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();

        var contact = new ContactEntity
        {
            Id = "contact-1",
            DisplayName = "Alice Example",
            GivenName = "Alice",
            FamilyName = "Example",
            NeedsEnrichment = true,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.MicrosoftContact,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

        await dbContext.Contacts.AddAsync(contact);
        await dbContext.SaveChangesAsync();

        Assert.Equal(DateTimeKind.Utc, contact.CreatedUtc.Kind);
        Assert.Equal(contact.CreatedUtc, contact.LastUpdatedUtc);
    }

    [Fact]
    public async Task SaveChangesAsync_WithModifiedTrackedEntity_PreservesCreatedUtcAndUpdatesLastUpdatedUtc()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.InsertContactAsync("contact-1", "2025-01-01T00:00:00Z", "2025-01-01T00:00:00Z");

        await using var dbContext = fixture.CreateDbContext();
        var contact = await dbContext.Contacts.SingleAsync(candidate => candidate.Id == "contact-1");

        contact.Summary = "Updated summary";
        await dbContext.SaveChangesAsync();

        DateTime expectedCreatedUtc = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(expectedCreatedUtc, contact.CreatedUtc);
        Assert.NotEqual(expectedCreatedUtc, contact.LastUpdatedUtc);
        Assert.Equal(DateTimeKind.Utc, contact.LastUpdatedUtc.Kind);
    }

    [Fact]
    public async Task Query_WithNullableUtcColumn_MaterializesUtcKind()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.InsertContactAsync("contact-1", "2025-01-01T00:00:00Z", "2025-01-01T00:00:00Z", "2025-01-02T03:04:05Z");

        await using var dbContext = fixture.CreateDbContext();
        var contact = await dbContext.Contacts.SingleAsync(candidate => candidate.Id == "contact-1");

        DateTime expectedLastRollupUtc = new(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        Assert.Equal(expectedLastRollupUtc, contact.LastRollupUtc);
        Assert.Equal(DateTimeKind.Utc, contact.LastRollupUtc?.Kind);
    }

}
