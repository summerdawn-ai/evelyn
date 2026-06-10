using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Loads the raw source material needed to enrich one interaction from the raw database boundary.
/// </summary>
public sealed class InteractionRawContentLoader(IEvelynRawRepository rawRepository) : IInteractionRawContentLoader
{
    /// <inheritdoc />
    public async Task<InteractionRawContent> LoadAsync(ParsedSourceReference sourceReference, CancellationToken cancellationToken = default)
    {
        return sourceReference.InteractionType switch
        {
            "EmailConversation" => await LoadEmailAsync(sourceReference, cancellationToken),
            "LinkedInConversation" => await LoadLinkedInAsync(sourceReference, cancellationToken),
            "CalendarEvent" => await LoadCalendarAsync(sourceReference, cancellationToken),
            _ => throw new InvalidOperationException(
                $"No raw-content loader is registered for interaction type '{sourceReference.InteractionType}'."),
        };
    }

    private async Task<EmailInteractionRawContent> LoadEmailAsync(ParsedSourceReference sourceReference, CancellationToken cancellationToken)
    {
        string conversationId = sourceReference.ConversationId
            ?? throw new InvalidOperationException("Email interaction source references must include a conversation identifier.");
        var messages = await rawRepository.LoadEmailMessagesAsync(
            conversationId,
            sourceReference.First,
            sourceReference.Last,
            cancellationToken);
        var participants = messages.Count == 0
            ? Array.Empty<RawEmailParticipantRecord>()
            : await rawRepository.LoadEmailParticipantsAsync(messages.Select(message => message.MessageId).ToArray(), cancellationToken);
        return new EmailInteractionRawContent(messages, participants);
    }

    private async Task<LinkedInInteractionRawContent> LoadLinkedInAsync(ParsedSourceReference sourceReference, CancellationToken cancellationToken)
    {
        string conversationId = sourceReference.ConversationId
            ?? throw new InvalidOperationException("LinkedIn interaction source references must include a conversation identifier.");
        var messages = await rawRepository.LoadLinkedInMessagesAsync(
            conversationId,
            sourceReference.First,
            sourceReference.Last,
            cancellationToken);
        return new LinkedInInteractionRawContent(messages);
    }

    private async Task<CalendarInteractionRawContent> LoadCalendarAsync(ParsedSourceReference sourceReference, CancellationToken cancellationToken)
    {
        string eventId = sourceReference.EventId
            ?? throw new InvalidOperationException("Calendar interaction source references must include an event identifier.");
        var calendarEvent = await rawRepository.LoadCalendarEventAsync(eventId, cancellationToken);
        var attendees = await rawRepository.LoadCalendarAttendeesAsync(eventId, cancellationToken);
        return new CalendarInteractionRawContent(calendarEvent, attendees);
    }
}
