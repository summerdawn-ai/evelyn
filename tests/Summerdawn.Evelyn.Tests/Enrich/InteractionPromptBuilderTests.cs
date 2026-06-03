using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Enrich;

namespace Summerdawn.Evelyn.Tests.Enrich;

public sealed class InteractionPromptBuilderTests
{
    private readonly InteractionPromptBuilder builder = new(
        new EmailInteractionPromptBuilder(),
        new LinkedInInteractionPromptBuilder(),
        new EventInteractionPromptBuilder());

    [Fact]
    public void BuildFilterPrompt_EmailConversation_IncludesSubjectAndParticipants()
    {
        var sourceRef = SourceReferenceParser.TryParse(
            "EmailConversation:ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-01T09:00:00Z")!;
        var context = new EnrichInteractionContext(
            new InteractionEntity
            {
                Id = "interaction-1",
                ProcessingState = "Collated",
                Type = "EmailConversation",
                Title = "Coffee next week",
                Description = "Email thread 'Coffee next week' across 1 day and 2 messages",
                Summary = null,
                IsConfidential = false,
                IsIrrelevant = false,
                StartedAtUtc = "2025-01-01T08:00:00Z",
                EndedAtUtc = "2025-01-01T09:00:00Z",
                LocationText = null,
                SourceReference = "EmailConversation:ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-01T09:00:00Z",
                CreatedUtc = "2025-01-01T09:00:00Z",
                LastUpdatedUtc = "2025-01-01T09:00:00Z",
            },
            ["Alice Example"],
            ["contact-alice"]);

        var snapshot = CreateSnapshot();

        string prompt = builder.BuildFilterPrompt(context, sourceRef, snapshot);

        Assert.Contains("Subject: Coffee next week", prompt);
        Assert.Contains("Participants: Alice Example, Bob Example", prompt);
    }

    [Fact]
    public void BuildEnrichmentPrompt_EmailConversation_IncludesMessageContent()
    {
        var sourceRef = SourceReferenceParser.TryParse(
            "EmailConversation:ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-01T09:00:00Z")!;
        var context = new EnrichInteractionContext(
            new InteractionEntity
            {
                Id = "interaction-1",
                ProcessingState = "Collated",
                Type = "EmailConversation",
                Title = "Coffee next week",
                Description = "Email thread 'Coffee next week' across 1 day and 2 messages",
                Summary = null,
                IsConfidential = false,
                IsIrrelevant = false,
                StartedAtUtc = "2025-01-01T08:00:00Z",
                EndedAtUtc = "2025-01-01T09:00:00Z",
                LocationText = null,
                SourceReference = "EmailConversation:ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-01T09:00:00Z",
                CreatedUtc = "2025-01-01T09:00:00Z",
                LastUpdatedUtc = "2025-01-01T09:00:00Z",
            },
            ["Alice Example"],
            ["contact-alice"]);

        var snapshot = CreateSnapshot();

        string prompt = builder.BuildEnrichmentPrompt(context, sourceRef, snapshot);

        Assert.Contains("Messages:", prompt);
        Assert.Contains("Let's grab coffee on Tuesday", prompt);
    }

    [Fact]
    public void ExtractRawParticipants_CalendarEvent_ReturnsAttendees()
    {
        var sourceRef = SourceReferenceParser.TryParse("CalendarEvent:EventId=event-1")!;
        var snapshot = CreateSnapshot();

        var participants = builder.ExtractRawParticipants(sourceRef, snapshot);

        Assert.Contains(participants, participant => participant.Name == "Alice Example");
        Assert.Contains(participants, participant => participant.Name == "Bob Example");
    }

    private static RawEnrichmentSnapshot CreateSnapshot() =>
        new(
            [],
            [],
            [],
            [
                new RawEmailMessageRecord(
                    "message-1",
                    "conversation-1",
                    "Coffee next week",
                    "Let's grab coffee on Tuesday and catch up.",
                    null,
                    "Bjorn Jarisch",
                    "maverick@elemental.ch",
                    "Bjorn Jarisch",
                    "maverick@elemental.ch",
                    "2025-01-01T08:00:00Z",
                    "2025-01-01T08:00:00Z",
                    "2025-01-01T08:00:00Z"),
                new RawEmailMessageRecord(
                    "message-2",
                    "conversation-1",
                    "Re: Coffee next week",
                    "Sounds good, see you there.",
                    null,
                    "Alice Example",
                    "alice@example.com",
                    "Alice Example",
                    "alice@example.com",
                    "2025-01-01T09:00:00Z",
                    "2025-01-01T09:00:00Z",
                    "2025-01-01T09:00:00Z"),
            ],
            [
                new RawEmailParticipantRecord("message-1", "To", "Alice Example", "alice@example.com", 1),
                new RawEmailParticipantRecord("message-1", "Cc", "Bob Example", "bob@example.com", 2),
                new RawEmailParticipantRecord("message-1", "From", "Bjorn Jarisch", "maverick@elemental.ch", 0),
            ],
            [
                new RawCalendarEventRecord(
                    "event-1",
                    "Coffee with Alice",
                    "Meet for coffee",
                    null,
                    "Bjorn Jarisch",
                    "maverick@elemental.ch",
                    "2025-01-02T10:00:00Z",
                    "2025-01-02T11:00:00Z",
                    false,
                    false,
                    "Cafe Example",
                    "2025-01-01T09:00:00Z",
                    "2025-01-01T09:00:00Z"),
            ],
            [
                new RawCalendarAttendeeRecord("event-1", "Required", "Alice Example", "alice@example.com", "Accepted", null, 0),
                new RawCalendarAttendeeRecord("event-1", "Optional", "Bob Example", "bob@example.com", "Accepted", null, 1),
            ]);
}
