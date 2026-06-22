using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Loads raw calendar events, converts them into derived interactions, and persists the batch.
/// </summary>
public sealed class CalendarEventConversionWorker(IEvelynRawRepository rawRepository, EvelynDerivedDbContext dbContext,
    CalendarEventConversionProcessor calendarEventConversionProcessor, ILogger<CalendarEventConversionWorker> logger)
{
    public async Task<(int SourceEventCount, int InteractionCount)> RunAsync(CancellationToken cancellationToken = default)
    {
        var calendarEvents = await rawRepository.LoadCalendarEventsAsync(cancellationToken);
        logger.LogInformation("Starting calendar event conversion for {EventCount} events.", calendarEvents.Count);

        var eventInteractions = await calendarEventConversionProcessor.ConvertAsync(calendarEvents, cancellationToken);
        await dbContext.Interactions.AddRangeAsync(eventInteractions, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        logger.LogInformation("Finished calendar event conversion with {InteractionCount} interactions.", eventInteractions.Count);
        return (calendarEvents.Count, eventInteractions.Count);
    }
}
