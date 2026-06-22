using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Loads raw LinkedIn messages, converts them into derived conversation interactions, and persists the batch.
/// </summary>
public sealed class LinkedInConversationConversionWorker(IEvelynRawRepository rawRepository, EvelynDerivedDbContext dbContext,
    LinkedInConversationSplitter linkedInConversationSplitter, LinkedInConversationConversionProcessor linkedInConversationConversionProcessor,
    ILogger<LinkedInConversationConversionWorker> logger)
{
    public async Task<(int SourceMessageCount, int ConversationCount, int InteractionCount)> RunAsync(CancellationToken cancellationToken = default)
    {
        var linkedInMessages = await rawRepository.LoadLinkedInMessagesAsync(cancellationToken);
        var linkedInConversations = linkedInConversationSplitter.Split(linkedInMessages);
        logger.LogInformation(
            "Starting LinkedIn conversation conversion for {ConversationCount} conversations from {MessageCount} raw messages.",
            linkedInConversations.Count,
            linkedInMessages.Count);

        var linkedInInteractions = await linkedInConversationConversionProcessor.ConvertAsync(linkedInConversations, cancellationToken);
        await dbContext.Interactions.AddRangeAsync(linkedInInteractions, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        logger.LogInformation("Finished LinkedIn conversation conversion with {InteractionCount} interactions.", linkedInInteractions.Count);
        return (linkedInMessages.Count, linkedInConversations.Count, linkedInInteractions.Count);
    }
}
