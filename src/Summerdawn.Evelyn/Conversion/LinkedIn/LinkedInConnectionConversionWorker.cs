using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Loads raw LinkedIn connections, converts them into unresolved identities, and persists the converted batch.
/// </summary>
public sealed class LinkedInConnectionConversionWorker(IEvelynRawRepository rawRepository, EvelynDerivedDbContext dbContext,
    LinkedInConnectionConversionProcessor linkedInConnectionConversionProcessor, ILogger<LinkedInConnectionConversionWorker> logger)
{
    public async Task<(int SourceConnectionCount, int CreatedIdentityCount)> RunAsync(CancellationToken cancellationToken = default)
    {
        var linkedInConnections = await rawRepository.LoadLinkedInConnectionsAsync(cancellationToken);
        logger.LogInformation("Starting LinkedIn connection conversion for {ConnectionCount} raw connections.", linkedInConnections.Count);

        var linkedInIdentities = linkedInConnectionConversionProcessor.ConvertLinkedInConnections(linkedInConnections);
        await dbContext.ContactIdentities.AddRangeAsync(linkedInIdentities, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        logger.LogInformation("Finished LinkedIn connection conversion with {IdentityCount} standalone identities.", linkedInIdentities.Count);
        return (linkedInConnections.Count, linkedInIdentities.Count);
    }
}
