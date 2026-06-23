using Summerdawn.Evelyn.Conversion;

namespace Summerdawn.Evelyn.Tests.Conversion;

public sealed class EmailConversationExtenderTests
{
    [Theory]
    [MemberData(nameof(Cases))]
    public void PlanConversation_WithExistingWindows_ReturnsExpectedPlan(PlanCase testCase)
    {
        var plan = EmailConversationExtender.PlanConversation(testCase.Conversation, testCase.ExistingWindows);

        Assert.Equal(testCase.ExpectedStatus, plan.Status);
        Assert.Equal(testCase.ExpectedStatus == EmailConversationExtender.ConversationPlanStatus.Create, plan.Target is null);
        Assert.NotNull(plan.Window);
        Assert.Equal(testCase.ExpectedStartedAtUtc, plan.Window!.StartedAtUtc);
        Assert.Equal(testCase.ExpectedEndedAtUtc, plan.Window.EndedAtUtc);
        Assert.Equal(SourceReferenceCodec.EmailConversation(testCase.Conversation.ConversationId, testCase.ExpectedStartedAtUtc, testCase.ExpectedEndedAtUtc),
            plan.Window.SourceReference);
    }

    public static TheoryData<PlanCase> Cases => BuildCases();

    private static PlanCase CreateCase(string name, string startedAtUtc, string endedAtUtc, string expectedStartedAtUtc, string expectedEndedAtUtc,
        EmailConversationExtender.ConversationPlanStatus expectedStatus, params EmailConversationExtender.ExistingConversationWindow[] existingWindows)
    {
        var conversation = new SplitEmailConversation(
            "conversation-1",
            0,
            SourceReferenceCodec.EmailConversation("conversation-1", startedAtUtc, endedAtUtc),
            startedAtUtc,
            endedAtUtc,
            [ConvertTestData.CreateMessage("message-1", "conversation-1", "Coffee?", startedAtUtc, endedAtUtc)]);

        return new PlanCase(name, conversation, existingWindows, expectedStatus, expectedStartedAtUtc, expectedEndedAtUtc);
    }

    private static EmailConversationExtender.ExistingConversationWindow CreateExistingWindow(string interactionId, string conversationId, string startedAtUtc, string endedAtUtc) =>
        new(
            interactionId,
            conversationId,
            DateTimeOffset.Parse(startedAtUtc),
            DateTimeOffset.Parse(endedAtUtc),
            SourceReferenceCodec.EmailConversation(conversationId, startedAtUtc, endedAtUtc));

    private static TheoryData<PlanCase> BuildCases()
    {
        var cases = new TheoryData<PlanCase>();
        cases.Add(CreateCase(
            "No existing windows creates a new window",
            "2025-01-01T08:00:00Z",
            "2025-01-01T09:00:00Z",
            "2025-01-01T08:00:00.0000000Z",
            "2025-01-01T09:00:00.0000000Z",
            EmailConversationExtender.ConversationPlanStatus.Create));
        cases.Add(CreateCase(
            "Overlapping existing window extends the window",
            "2025-01-01T08:30:00Z",
            "2025-01-01T10:00:00Z",
            "2025-01-01T08:00:00.0000000Z",
            "2025-01-01T10:00:00.0000000Z",
            EmailConversationExtender.ConversationPlanStatus.Update,
            CreateExistingWindow("email-1", "conversation-1", "2025-01-01T08:00:00Z", "2025-01-01T09:00:00Z")));
        cases.Add(CreateCase(
            "Window within seven days after an existing one merges back",
            "2025-01-06T08:00:00Z",
            "2025-01-06T09:00:00Z",
            "2025-01-01T08:00:00.0000000Z",
            "2025-01-06T09:00:00.0000000Z",
            EmailConversationExtender.ConversationPlanStatus.Update,
            CreateExistingWindow("email-1", "conversation-1", "2025-01-01T08:00:00Z", "2025-01-01T09:00:00Z")));
        cases.Add(CreateCase(
            "Window more than seven days later creates a new window",
            "2025-01-09T08:00:00Z",
            "2025-01-09T09:00:00Z",
            "2025-01-09T08:00:00.0000000Z",
            "2025-01-09T09:00:00.0000000Z",
            EmailConversationExtender.ConversationPlanStatus.Create,
            CreateExistingWindow("email-1", "conversation-1", "2025-01-01T08:00:00Z", "2025-01-01T09:00:00Z")));
        cases.Add(CreateCase(
            "Window before existing windows creates a new window",
            "2025-01-01T08:00:00Z",
            "2025-01-01T09:00:00Z",
            "2025-01-01T08:00:00.0000000Z",
            "2025-01-01T09:00:00.0000000Z",
            EmailConversationExtender.ConversationPlanStatus.Create,
            CreateExistingWindow("email-1", "conversation-1", "2025-01-10T08:00:00Z", "2025-01-10T09:00:00Z")));
        cases.Add(CreateCase(
            "Window spanning multiple existing windows trims before the next one",
            "2025-01-01T12:00:00Z",
            "2025-01-08T12:00:00Z",
            "2025-01-01T08:00:00.0000000Z",
            "2025-01-04T07:59:59.9999999Z",
            EmailConversationExtender.ConversationPlanStatus.Update,
            CreateExistingWindow("email-1", "conversation-1", "2025-01-01T08:00:00Z", "2025-01-01T09:00:00Z"),
            CreateExistingWindow("email-2", "conversation-1", "2025-01-04T08:00:00Z", "2025-01-04T09:00:00Z"),
            CreateExistingWindow("email-3", "conversation-1", "2025-01-07T08:00:00Z", "2025-01-07T09:00:00Z")));
        return cases;
    }

    public sealed record PlanCase(
        string Name,
        SplitEmailConversation Conversation,
        EmailConversationExtender.ExistingConversationWindow[] ExistingWindows,
        EmailConversationExtender.ConversationPlanStatus ExpectedStatus,
        string ExpectedStartedAtUtc,
        string ExpectedEndedAtUtc);
}
