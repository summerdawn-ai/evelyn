using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Pipeline.Conversion;

/// <summary>
/// Loads raw LinkedIn connections and upserts their deterministic standalone identity rows.
/// </summary>
public sealed class LinkedInConnectionConversionWorker(IEvelynRawRepository rawRepository, EvelynDerivedDbContext dbContext,
    LinkedInConnectionConversionProcessor linkedInConnectionConversionProcessor, ILogger<LinkedInConnectionConversionWorker> logger)
{
    public async Task<(int SourceConnectionCount, int CreatedIdentityCount, int UpdatedIdentityCount, int SkippedIdentityCount)> RunAsync(
        CancellationToken cancellationToken = default)
    {
        var linkedInConnections = await rawRepository.LoadLinkedInConnectionsAsync(cancellationToken);
        logger.LogInformation("Processing {ConnectionCount} raw LinkedIn connections.", linkedInConnections.Count);

        var desiredIdentities = linkedInConnectionConversionProcessor.ConvertLinkedInConnections(linkedInConnections);
        var existingIdentities = await dbContext.ContactIdentities
            .Where(identity => identity.Type == ContactIdentityType.LinkedInProfileUrl)
            .ToListAsync(cancellationToken);
        var existingBySourceReference = existingIdentities
            .Where(identity => !string.IsNullOrWhiteSpace(identity.SourceReference))
            .GroupBy(identity => identity.SourceReference!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var existingByValue = existingIdentities
            .Where(identity => !string.IsNullOrWhiteSpace(identity.Value))
            .GroupBy(identity => identity.Value!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        int createdCount = 0;
        int updatedCount = 0;
        int skippedCount = 0;

        foreach (var desired in desiredIdentities)
        {
            ContactIdentityEntity? existing = null;
            if (!string.IsNullOrWhiteSpace(desired.SourceReference)
                && existingBySourceReference.TryGetValue(desired.SourceReference, out var existingByReference))
            {
                existing = existingByReference;
            }
            else if (!string.IsNullOrWhiteSpace(desired.Value) && existingByValue.TryGetValue(desired.Value, out var existingByDurableValue))
            {
                existing = existingByDurableValue;
            }

            if (existing is null)
            {
                await dbContext.ContactIdentities.AddAsync(desired, cancellationToken);
                createdCount++;
                continue;
            }

            if (SourceVersionDecider.ShouldReplace(existing.SourceVersion, desired.SourceVersion)
                || SourceVersionDecider.ShouldBackfillTracking(existing.SourceReference, existing.SourceVersion, desired.SourceReference, desired.SourceVersion))
            {
                existing.DisplayName = desired.DisplayName;
                existing.Type = desired.Type;
                existing.Value = desired.Value;
                existing.SourceCreatedUtc = desired.SourceCreatedUtc;
                existing.SourceMethod = desired.SourceMethod;
                existing.SourceKind = desired.SourceKind;
                existing.SourceConfidence = desired.SourceConfidence;
                existing.SourceEvidence = desired.SourceEvidence;
                existing.SourceReference = desired.SourceReference;
                existing.SourceVersion = desired.SourceVersion;
                updatedCount++;
                continue;
            }

            skippedCount++;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        logger.LogInformation(
            "Finished LinkedIn connection conversion: created {CreatedCount}, updated {UpdatedCount}, skipped {SkippedCount}.",
            createdCount,
            updatedCount,
            skippedCount);

        return (linkedInConnections.Count, createdCount, updatedCount, skippedCount);
    }
}
