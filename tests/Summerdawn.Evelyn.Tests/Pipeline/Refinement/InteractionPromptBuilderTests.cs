using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.Tests.Pipeline.Refinement;

public sealed class InteractionPromptBuilderTests
{
    private readonly IUserIdentityHelper userIdentityHelper = new UserIdentityHelper(
        Options.Create(
            new UserIdentityHelperOptions
            {
                User = new UserIdentityDefinition
                {
                    EmailAddresses = ["maverick@elemental.ch"],
                    Names = ["Bjorn Jarisch"],
                },
            }));

    private readonly InteractionPromptBuilder builder = new(new EmailInteractionPromptBuilder(),
        new LinkedInInteractionPromptBuilder(),
        new EventInteractionPromptBuilder());

    [Fact]
    public void BuildFilterPrompt_EmailConversation_IncludesSubjectAndParticipants()
    {
        var interaction = CreateInteraction();
        interaction.Title = "Email thread";
        interaction.Description = null;
        var rawContent = CreateEmailRawContent();

        string prompt = builder.BuildFilterPrompt(interaction, rawContent);

        Assert.Contains("Coffee next week", prompt);
        Assert.Contains("Alice Example", prompt);
        Assert.Contains("Bob Example", prompt);
    }

    [Fact]
    public void BuildEnrichmentPrompt_EmailConversation_IncludesMessageContent()
    {
        var interaction = CreateInteraction();
        var rawContent = CreateEmailRawContent();

        string prompt = builder.BuildEnrichmentPrompt(interaction, rawContent);

        Assert.Contains("Let's grab coffee on Tuesday and catch up.", prompt);
        Assert.Contains("Sounds good, see you there.", prompt);
    }

    [Theory]
    [InlineData(false, "None")]
    [InlineData(true, "Unavailable")]
    public void BuildEnrichmentPrompt_WithoutExcerpts_DistinguishesMissingTextFromNoMessages(bool hasMessage, string expected)
    {
        var rawContent = CreateEmailRawContent();
        var message = rawContent.Messages[0] with { BodyPreview = " " };
        var input = rawContent with { Messages = hasMessage ? [message] : [] };

        string prompt = builder.BuildEnrichmentPrompt(CreateInteraction(), input);

        Assert.Contains(expected, prompt);
    }

    [Theory]
    [InlineData(InteractionType.EmailConversation, 10, 255)]
    [InlineData(InteractionType.LinkedInConversation, 8, 300)]
    public void BuildEnrichmentPrompt_SampledConversation_SeparatesGapFromMissingText(InteractionType type, int sampleSize, int characterLimit)
    {
        var interaction = CreateInteraction();
        interaction.Type = type;
        var start = interaction.StartedAtUtc!.Value;
        int count = (2 * sampleSize) + 3;
        var indices = Enumerable.Range(0, count);
        string? Preview(int index) => index == 1 ? null : $"Excerpt {index:D2} " + new string('x', characterLimit);
        var email = CreateEmailRawContent().Messages[0];
        InteractionRawContent rawContent = type == InteractionType.EmailConversation
            ? new EmailInteractionRawContent(indices.Select(i => email with
            {
                MessageId = $"message-{i}",
                SentAtUtc = start.AddMinutes(i),
                ReceivedAtUtc = null,
                BodyPreview = Preview(i),
            }).ToArray(), userIdentityHelper)
            : new LinkedInInteractionRawContent(indices.Select(i => new LinkedInMessageRecord(i, "conversation-1", start.AddMinutes(i),
                null, null, null, "Alice Example", null, null, null, Preview(i))).ToArray(), userIdentityHelper);

        string prompt = builder.BuildEnrichmentPrompt(interaction, rawContent);

        Assert.Contains($"Available messages: {count}", prompt);
        Assert.Contains($"Messages shown: {count - 4}", prompt);
        Assert.Contains(Preview(0)![..characterLimit], prompt);
        Assert.DoesNotContain(Preview(0)![..(characterLimit + 1)], prompt);
        Assert.DoesNotContain($"Excerpt {sampleSize:D2} ", prompt);
        string[] samples = prompt.Split("Messages omitted between samples: 3");
        Assert.Equal(2, samples.Length);
        Assert.Contains("Earliest available messages", samples[0]);
        Assert.Contains($"Excerpt {sampleSize - 1:D2} ", samples[0]);
        Assert.Contains("Latest available messages", samples[1]);
        Assert.Contains($"Excerpt {sampleSize + 3:D2} ", samples[1]);
        Assert.Contains($"Excerpt {count - 1:D2} ", samples[1]);
        Assert.Contains($"{start.AddMinutes(count - 1):yyyy-MM-dd HH:mm:ss} UTC", prompt);
    }

    [Fact]
    public void BuildEnrichmentPrompt_EmailConversation_IncludesFullNameReference()
    {
        var interaction = CreateInteraction();
        var rawContent = CreateEmailRawContent();

        string prompt = builder.BuildEnrichmentPrompt(interaction, rawContent);

        Assert.Contains("Alice Example", prompt);
        Assert.Contains("Bob Example", prompt);
    }

    [Fact]
    public void BuildEnrichmentPrompt_EmailConversation_DoesNotMentionSuggestedContacts()
    {
        var interaction = CreateInteraction();
        var rawContent = CreateEmailRawContent();

        string prompt = builder.BuildEnrichmentPrompt(interaction, rawContent);

        Assert.DoesNotContain("Suggested contacts", prompt);
    }

    [Fact]
    public void BuildEnrichmentPrompt_CalendarEvent_EndsWithSavedSummaryAndGeneratedTopicsOnly()
    {
        var interaction = CreateCalendarInteraction();
        interaction.Summary = "Alice invited Bob to a workshop.";
        interaction.Attributes.Add(new InteractionAttributeEntity
        {
            Id = "generated",
            InteractionId = interaction.Id,
            Type = AttributeType.Topic,
            Value = "workshop planning",
            Stability = AttributeStability.Transient,
            SourceKind = DataSourceKind.InteractionEnrichment,
            SourceMethod = DataSourceMethod.Llm,
        });
        interaction.Attributes.Add(new InteractionAttributeEntity
        {
            Id = "other",
            InteractionId = interaction.Id,
            Type = AttributeType.Topic,
            Value = "personal tag",
            Stability = AttributeStability.Durable,
            SourceKind = DataSourceKind.User,
            SourceMethod = DataSourceMethod.Deterministic,
        });

        string prompt = builder.BuildEnrichmentPrompt(interaction, CreateCalendarRawContent());

        string json = prompt.Split("## Previous Enrichment")[1];
        var saved = InteractionResponseParser.TryParseEnrichmentResponse(json);
        Assert.NotNull(saved);
        Assert.Equal(interaction.Summary, saved.Summary);
        Assert.Equal("workshop planning", Assert.Single(saved.Topics));
        Assert.DoesNotContain("suggested_mentions", json);
        Assert.DoesNotContain(interaction.Summary, builder.BuildFilterPrompt(interaction, CreateCalendarRawContent()));
    }

    [Fact]
    public void BuildEnrichmentPrompt_CalendarEvent_InstructsSuggestedMentionsToExcludeExistingAttendees()
    {
        var interaction = CreateCalendarInteraction();
        var rawContent = CreateCalendarRawContent();

        string prompt = builder.BuildEnrichmentPrompt(interaction, rawContent);

        Assert.Contains("additional people", prompt);
        Assert.Contains("not already listed", prompt);
        Assert.Contains("participant full names", prompt);
        Assert.Contains("attendees", prompt);
    }

    [Fact]
    public void BuildEnrichmentPrompt_CalendarEvent_UsesIdentityDisplayNameWhenContactDisplayNameMissing()
    {
        var interaction = CreateCalendarInteraction();
        interaction.Participations.Add(
            new ParticipationEntity
            {
                Id = "participation-identity-only",
                InteractionId = interaction.Id,
                ContactIdentityId = "identity-charles-mention",
                SourceMethod = DataSourceMethod.Llm,
                SourceKind = DataSourceKind.CalendarEvent,
                ContactIdentity = new ContactIdentityEntity
                {
                    Id = "identity-charles-mention",
                    ContactId = null,
                    DisplayName = "Charles Bennett",
                    SourceMethod = DataSourceMethod.Llm,
                    SourceKind = DataSourceKind.CalendarEvent,
                    Type = ContactIdentityType.InteractionMention,
                },
            });
        var rawContent = CreateCalendarRawContent();

        string prompt = builder.BuildEnrichmentPrompt(interaction, rawContent);

        Assert.Contains("Charles Bennett", prompt);
        Assert.Contains("Alice Example", prompt);
        Assert.Contains("Bob Example", prompt);
    }

    [Theory]
    [InlineData(false, "None")]
    [InlineData(true, "Unavailable")]
    public void BuildEnrichmentPrompt_WithoutAttendeeNames_DistinguishesUnnamedAttendeesFromNoAttendees(bool hasAttendee, string expected)
    {
        var rawContent = CreateCalendarRawContent();
        var calendarEvent = rawContent.CalendarEvent! with { OrganizerName = "Alice Example", OrganizerAddress = "organizer@example.com" };
        var attendee = calendarEvent.Attendees[0] with { DisplayName = null };
        var input = rawContent with { CalendarEvent = calendarEvent with { Attendees = hasAttendee ? [attendee] : [] } };

        string prompt = builder.BuildEnrichmentPrompt(CreateCalendarInteraction(), input);

        Assert.Contains(expected, prompt);
        Assert.DoesNotContain("alice@example.com", prompt);
    }

    [Fact]
    public void BuildEnrichmentPrompt_CalendarEvent_UsesBodyTextWindow()
    {
        var interaction = CreateCalendarInteraction();
        string longBodyText = new string('A', 2600) + " MID " + new string('Z', 2600);
        var rawContent = new CalendarInteractionRawContent(
            new MicrosoftEventRecord("event-1", "Coffee with Alice", "Meet for coffee", "<html>ignored</html>", longBodyText,
                "Bjorn Jarisch", "maverick@elemental.ch", DateTime.ParseAsUtc("2025-01-02T10:00:00Z"), DateTime.ParseAsUtc("2025-01-02T11:00:00Z"), false, false, false, "Cafe Example", null,
                DateTime.ParseAsUtc("2025-01-01T09:00:00Z"), DateTime.ParseAsUtc("2025-01-01T09:00:00Z"),
                [
                    new MicrosoftEventRecord.Attendee("Required", "Alice Example", "alice@example.com", "Accepted", 0),
                ]),
            userIdentityHelper);

        string prompt = builder.BuildEnrichmentPrompt(interaction, rawContent);

        Assert.Contains(new string('A', 500), prompt);
        Assert.Contains(new string('Z', 500), prompt);
        Assert.DoesNotContain("MID", prompt);
    }

    [Fact]
    public void ParticipantCandidates_CalendarEvent_ReturnsAttendees()
    {
        var rawContent = CreateCalendarRawContent();

        var participants = rawContent.ParticipantCandidates;

        Assert.Contains(participants, participant => participant.Name == "Alice Example");
        Assert.Contains(participants, participant => participant.Name == "Bob Example");
    }

    private EmailInteractionRawContent CreateEmailRawContent() =>
        new(
            [
                new MicrosoftEmailRecord(
                    "message-1", "conversation-1", "Coffee next week", "Let's grab coffee on Tuesday and catch up.",
                    "Bjorn Jarisch", "maverick@elemental.ch", "Bjorn Jarisch", "maverick@elemental.ch",
                    DateTime.ParseAsUtc("2025-01-01T08:00:00Z"), DateTime.ParseAsUtc("2025-01-01T08:00:00Z"), null, DateTime.ParseAsUtc("2025-01-01T08:00:00Z"),
                    [
                        new MicrosoftEmailRecord.Participant("To", "Alice Example", "alice@example.com", 1),
                        new MicrosoftEmailRecord.Participant("Cc", "Bob Example", "bob@example.com", 2),
                        new MicrosoftEmailRecord.Participant("From", "Bjorn Jarisch", "maverick@elemental.ch", 0),
                    ]),
                new MicrosoftEmailRecord(
                    "message-2", "conversation-1", "Re: Coffee next week", "Sounds good, see you there.",
                    "Alice Example", "alice@example.com", "Alice Example", "alice@example.com", DateTime.ParseAsUtc("2025-01-01T09:00:00Z"),
                    DateTime.ParseAsUtc("2025-01-01T09:00:00Z"), null, DateTime.ParseAsUtc("2025-01-01T09:00:00Z"),
                    [
                        new MicrosoftEmailRecord.Participant("From", "Alice Example", "alice@example.com", 0),
                    ]),
            ],
            userIdentityHelper);

    private static InteractionEntity CreateInteraction() =>
        new()
        {
            Id = "interaction-1",
            Type = InteractionType.EmailConversation,
            Title = "Coffee next week",
            Description = "Email thread 'Coffee next week' across 1 day and 2 messages",
            StartedAtUtc = DateTime.ParseAsUtc("2025-01-01T08:00:00Z"),
            EndedAtUtc = DateTime.ParseAsUtc("2025-01-01T09:00:00Z"),
            NeedsEnrichment = true,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            SourceReference = SourceReferenceCodec.EmailConversation("conversation-1", DateTime.ParseAsUtc("2025-01-01T08:00:00Z"), DateTime.ParseAsUtc("2025-01-01T09:00:00Z")),
            Participations =
            [
                new ParticipationEntity
                {
                    Id = "participation-1",
                    InteractionId = "interaction-1",
                    ContactIdentityId = "identity-alice-participant",
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.EmailConversation,
                    ContactIdentity = new ContactIdentityEntity
                    {
                        Id = "identity-alice-participant",
                        ContactId = "contact-alice",
                        DisplayName = "Alice Example",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.EmailConversation,
                        Type = ContactIdentityType.InteractionParticipant,
                        Value = "alice@example.com",
                        Contact = new ContactEntity
                        {
                            Id = "contact-alice",
                            SourceMethod = DataSourceMethod.Deterministic,
                            SourceKind = DataSourceKind.MicrosoftContact,
                            DisplayName = "Alice Example",
                        },
                    },
                },
            ],
        };

    private CalendarInteractionRawContent CreateCalendarRawContent() =>
        new(
            new MicrosoftEventRecord(
                "event-1", "Coffee with Alice", "Meet for coffee", null, "Meet for coffee", "Bjorn Jarisch", "maverick@elemental.ch",
                DateTime.ParseAsUtc("2025-01-02T10:00:00Z"),
                DateTime.ParseAsUtc("2025-01-02T11:00:00Z"),
                false,
                false,
                false,
                "Cafe Example",
                null,
                DateTime.ParseAsUtc("2025-01-01T09:00:00Z"),
                DateTime.ParseAsUtc("2025-01-01T09:00:00Z"),
                [
                    new MicrosoftEventRecord.Attendee("Required", "Alice Example", "alice@example.com", "Accepted", 0),
                    new MicrosoftEventRecord.Attendee("Optional", "Bob Example", "bob@example.com", "Accepted", 1),
                ]),
            userIdentityHelper);

    private static InteractionEntity CreateCalendarInteraction() =>
        new()
        {
            Id = "interaction-2",
            Type = InteractionType.CalendarEvent,
            Title = "Coffee with Alice",
            Description = "Calendar event 'Coffee with Alice'",
            StartedAtUtc = DateTime.ParseAsUtc("2025-01-02T10:00:00Z"),
            EndedAtUtc = DateTime.ParseAsUtc("2025-01-02T11:00:00Z"),
            NeedsEnrichment = true,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.CalendarEvent,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            SourceReference = SourceReferenceCodec.CalendarEvent("event-1"),
        };
}
