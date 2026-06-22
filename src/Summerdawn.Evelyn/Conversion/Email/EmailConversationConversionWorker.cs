using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Loads raw email messages, converts them into derived conversation interactions, and persists the batch.
/// </summary>
public sealed class EmailConversationConversionWorker(IEvelynRawRepository rawRepository, EvelynDerivedDbContext dbContext,
    EmailConversationSplitter emailConversationSplitter, EmailConversationConversionProcessor emailConversationConversionProcessor,
    ILogger<EmailConversationConversionWorker> logger)
{
    public async Task<(int SourceMessageCount, int ConversationCount, int InteractionCount)> RunAsync(CancellationToken cancellationToken = default)
    {
        var emailMessages = await rawRepository.LoadEmailMessagesAsync(cancellationToken);
        var emailConversations = emailConversationSplitter.Split(emailMessages);
        logger.LogInformation(
            "Starting email conversation conversion for {ConversationCount} conversations from {MessageCount} raw messages.",
            emailConversations.Count,
            emailMessages.Count);

        var emailInteractions = await emailConversationConversionProcessor.ConvertAsync(emailConversations, cancellationToken);
        await dbContext.Interactions.AddRangeAsync(emailInteractions, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        logger.LogInformation("Finished email conversation conversion with {InteractionCount} interactions.", emailInteractions.Count);
        return (emailMessages.Count, emailConversations.Count, emailInteractions.Count);
    }
}
