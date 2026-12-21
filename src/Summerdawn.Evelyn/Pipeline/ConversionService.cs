using System.Text.Json;

using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Pipeline.Conversion;

namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Dispatches conversion of raw source data by resource type into the derived relationship graph.
/// </summary>
public sealed class ConversionService(MicrosoftContactConversionWorker microsoftContactWorker,
    LinkedInConnectionConversionWorker linkedInConnectionWorker, MicrosoftEmailConversionWorker microsoftEmailWorker,
    LinkedInConversationConversionWorker linkedInConversationWorker, MicrosoftEventConversionWorker microsoftEventWorker,
    EvelynDerivedDbContext dbContext, IDbContextFactory<EvelynDerivedDbContext> dbContextFactory, ILogger<ConversionService> logger)
{
    /// <summary>
    /// Converts all available raw records for the selected Microsoft resource type.
    /// </summary>
    public async Task<ConversionResult> ConvertMicrosoftAsync(MicrosoftImportResource resource, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting Microsoft conversion for {Resource}.", resource);
        Func<CancellationToken, Task<ConversionResult>> convert = resource switch
        {
            MicrosoftImportResource.Contacts => ConvertMicrosoftContactsAsync,
            MicrosoftImportResource.Email => ConvertMicrosoftEmailAsync,
            MicrosoftImportResource.Calendar => ConvertMicrosoftEventsAsync,
            _ => throw new ArgumentOutOfRangeException(nameof(resource), resource, "Unsupported Microsoft conversion resource."),
        };
        var result = await RunHelper.ExecuteDerivedAsync(dbContext, dbContextFactory, logger, "Convert", RunHelper.GetSourceType(resource),
            () => convert(cancellationToken), Summarize);
        logger.LogInformation(
            "Finished Microsoft conversion for {Resource} with {SourceCount} source records, {CreatedCount} created, {UpdatedCount} updated, and {SkippedCount} skipped.",
            resource, result.SourceCount, result.CreatedCount, result.UpdatedCount, result.SkippedCount);
        return result;
    }

    /// <summary>
    /// Converts all available raw records for the selected LinkedIn resource type.
    /// </summary>
    public async Task<ConversionResult> ConvertLinkedInAsync(LinkedInImportResource resource, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting LinkedIn conversion for {Resource}.", resource);
        Func<CancellationToken, Task<ConversionResult>> convert = resource switch
        {
            LinkedInImportResource.Connections => ConvertLinkedInConnectionsAsync,
            LinkedInImportResource.Inbox => ConvertLinkedInConversationsAsync,
            _ => throw new ArgumentOutOfRangeException(nameof(resource), resource, "Unsupported LinkedIn conversion resource."),
        };
        var result = await RunHelper.ExecuteDerivedAsync(dbContext, dbContextFactory, logger, "Convert", RunHelper.GetSourceType(resource),
            () => convert(cancellationToken), Summarize);
        logger.LogInformation(
            "Finished LinkedIn conversion for {Resource} with {SourceCount} source records, {CreatedCount} created, {UpdatedCount} updated, and {SkippedCount} skipped.",
            resource, result.SourceCount, result.CreatedCount, result.UpdatedCount, result.SkippedCount);
        return result;
    }

    private static (string State, string DetailsJson) Summarize(ConversionResult result) =>
        ("Completed", JsonSerializer.Serialize(new
        {
            source = result.SourceCount,
            created = result.CreatedCount,
            updated = result.UpdatedCount,
            skipped = result.SkippedCount,
        }));

    private async Task<ConversionResult> ConvertMicrosoftContactsAsync(CancellationToken cancellationToken)
    {
        var result = await microsoftContactWorker.RunAsync(cancellationToken);
        return new ConversionResult(result.SourceContactCount, result.CreatedContactCount, result.UpdatedContactCount, result.SkippedContactCount);
    }

    private async Task<ConversionResult> ConvertMicrosoftEmailAsync(CancellationToken cancellationToken)
    {
        var result = await microsoftEmailWorker.RunAsync(cancellationToken);
        return new ConversionResult(result.SourceMessageCount, result.CreatedInteractionCount, result.UpdatedInteractionCount, result.SkippedInteractionCount);
    }

    private async Task<ConversionResult> ConvertMicrosoftEventsAsync(CancellationToken cancellationToken)
    {
        var result = await microsoftEventWorker.RunAsync(cancellationToken);
        return new ConversionResult(result.SourceEventCount, result.CreatedInteractionCount, result.UpdatedInteractionCount, result.SkippedInteractionCount);
    }

    private async Task<ConversionResult> ConvertLinkedInConnectionsAsync(CancellationToken cancellationToken)
    {
        var result = await linkedInConnectionWorker.RunAsync(cancellationToken);
        return new ConversionResult(result.SourceConnectionCount, result.CreatedIdentityCount, result.UpdatedIdentityCount, result.SkippedIdentityCount);
    }

    private async Task<ConversionResult> ConvertLinkedInConversationsAsync(CancellationToken cancellationToken)
    {
        var result = await linkedInConversationWorker.RunAsync(cancellationToken);
        return new ConversionResult(result.SourceMessageCount, result.CreatedInteractionCount, result.UpdatedInteractionCount, result.SkippedInteractionCount);
    }
}
