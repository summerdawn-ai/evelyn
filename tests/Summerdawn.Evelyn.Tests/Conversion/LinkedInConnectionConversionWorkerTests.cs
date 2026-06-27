using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Conversion;

public sealed class LinkedInConnectionConversionWorkerTests
{
    [Fact]
    public async Task RunAsync_WithExistingLegacyIdentity_BackfillsSourceReference()
    {
        await using var fixture = await ConversionWorkerTestSupport.DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await seedContext.ContactIdentities.AddAsync(
            new ContactIdentityEntity
            {
                Id = "identity-linkedin",
                DisplayName = "Alice Example",
                Type = ContactIdentityType.LinkedInProfileUrl,
                Value = "https://www.linkedin.com/in/alice/",
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.LinkedInConnection,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
            });
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        var worker = new LinkedInConnectionConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                LinkedInConnections =
                [
                    new LinkedInConnectionRecord("https://www.linkedin.com/in/alice/", "Alice", "Example", "Alice Example", "Example Co", "Founder", DateOnly.Parse("2025-01-01"), null),
                ],
            },
            workerContext,
            new LinkedInConnectionConversionProcessor(),
            NullLogger<LinkedInConnectionConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 0, 1, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        var persisted = await verifyContext.ContactIdentities.SingleAsync();
        Assert.Equal(SourceReferenceCodec.LinkedInConnection("https://www.linkedin.com/in/alice/"), persisted.SourceReference);
    }

    [Fact]
    public async Task RunAsync_WithCaseDistinctUrls_CreatesSeparateIdentities()
    {
        await using var fixture = await ConversionWorkerTestSupport.DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await seedContext.ContactIdentities.AddAsync(
            new ContactIdentityEntity
            {
                Id = "identity-linkedin-upper",
                DisplayName = "Alice Example",
                Type = ContactIdentityType.LinkedInProfileUrl,
                Value = "https://www.linkedin.com/in/Alice/",
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.LinkedInConnection,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                SourceReference = SourceReferenceCodec.LinkedInConnection("https://www.linkedin.com/in/Alice/"),
            });
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        var worker = new LinkedInConnectionConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                LinkedInConnections =
                [
                    new LinkedInConnectionRecord("https://www.linkedin.com/in/alice/", "Alice", "Example", "Alice Example", "Example Co", "Founder",
                        DateOnly.Parse("2025-01-01"), null),
                ],
            },
            workerContext,
            new LinkedInConnectionConversionProcessor(),
            NullLogger<LinkedInConnectionConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 1, 0, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        Assert.Equal(2, await verifyContext.ContactIdentities.CountAsync());
    }
}
