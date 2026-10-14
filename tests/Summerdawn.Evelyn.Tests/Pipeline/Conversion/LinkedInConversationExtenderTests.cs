using Summerdawn.Evelyn.Pipeline.Conversion;

namespace Summerdawn.Evelyn.Tests.Pipeline.Conversion;

public sealed class LinkedInConversationExtenderTests
{
    [Theory]
    [MemberData(nameof(Cases))]
    public void PlanConversation_WithExistingWindows_ReturnsExpectedPlan(PlanCase testCase)
    {
        var existingWindows = testCase.ExistingWindows
            .Select(window => CreateExistingWindow(window.InteractionId, window.ConversationId, window.StartedAtUtc, window.EndedAtUtc))
            .ToArray();
        var expectedStatus = Enum.Parse<LinkedInConversationExtender.ConversationPlanStatus>(testCase.ExpectedStatus);
        var plan = LinkedInConversationExtender.PlanConversation(testCase.Conversation, existingWindows);

        Assert.Equal(expectedStatus, plan.Status);
        Assert.Equal(expectedStatus == LinkedInConversationExtender.ConversationPlanStatus.Create, plan.Target is null);
        Assert.NotNull(plan.Window);
        Assert.Equal(testCase.ExpectedStartedAtUtc, plan.Window!.StartedAtUtc);
        Assert.Equal(testCase.ExpectedEndedAtUtc, plan.Window.EndedAtUtc);
        Assert.Equal(SourceReferenceCodec.LinkedInConversation(testCase.Conversation.ConversationId, testCase.ExpectedStartedAtUtc, testCase.ExpectedEndedAtUtc),
            plan.Window.SourceReference);
    }

    public static TheoryData<PlanCase> Cases => BuildCases();

    private static PlanCase CreateCase(string name, string startedAtUtc, string endedAtUtc, string expectedStartedAtUtc, string expectedEndedAtUtc,
    string expectedStatus, params ExistingWindowCase[] existingWindows)
    {
        var parsedStartedAtUtc = DateTime.ParseAsUtc(startedAtUtc);
        var parsedEndedAtUtc = DateTime.ParseAsUtc(endedAtUtc);
        var parsedExpectedStartedAtUtc = DateTime.ParseAsUtc(expectedStartedAtUtc);
        var parsedExpectedEndedAtUtc = DateTime.ParseAsUtc(expectedEndedAtUtc);

        var conversation = new SplitLinkedInConversation(
            "conversation-1",
            0,
            SourceReferenceCodec.LinkedInConversation("conversation-1", parsedStartedAtUtc, parsedEndedAtUtc),
            parsedStartedAtUtc,
            parsedEndedAtUtc,
            [ConvertTestData.CreateLinkedInMessage(1, "conversation-1", startedAtUtc, "Hi", "Alice", "Bob")]);

        return new PlanCase(name, conversation, existingWindows, expectedStatus, parsedExpectedStartedAtUtc, parsedExpectedEndedAtUtc);
    }

    private static ExistingWindowCase CreateWindowCase(string interactionId, string conversationId, string startedAtUtc, string endedAtUtc) =>
        new(
            interactionId,
            conversationId,
            startedAtUtc,
            endedAtUtc);

    private static LinkedInConversationExtender.ExistingConversationWindow CreateExistingWindow(
        string interactionId, string conversationId, string startedAtUtc, string endedAtUtc) =>
        new(interactionId, conversationId, DateTime.ParseAsUtc(startedAtUtc), DateTime.ParseAsUtc(endedAtUtc),
            SourceReferenceCodec.LinkedInConversation(conversationId, DateTime.ParseAsUtc(startedAtUtc), DateTime.ParseAsUtc(endedAtUtc)));

    private static TheoryData<PlanCase> BuildCases()
    {
        var cases = new TheoryData<PlanCase>();
        cases.Add(CreateCase(
            "No existing windows creates a new window",
            "2025-01-01T08:00:00Z",
            "2025-01-01T09:00:00Z",
            "2025-01-01T08:00:00Z",
            "2025-01-01T09:00:00Z",
            "Create"));
        cases.Add(CreateCase(
            "Overlapping existing window extends the window",
            "2025-01-01T08:30:00Z",
            "2025-01-01T10:00:00Z",
            "2025-01-01T08:00:00Z",
            "2025-01-01T10:00:00Z",
            "Update",
            CreateWindowCase("li-1", "conversation-1", "2025-01-01T08:00:00Z", "2025-01-01T09:00:00Z")));
        cases.Add(CreateCase(
            "Window within seven days after an existing one merges back",
            "2025-01-06T08:00:00Z",
            "2025-01-06T09:00:00Z",
            "2025-01-01T08:00:00Z",
            "2025-01-06T09:00:00Z",
            "Update",
            CreateWindowCase("li-1", "conversation-1", "2025-01-01T08:00:00Z", "2025-01-01T09:00:00Z")));
        cases.Add(CreateCase(
            "Window more than seven days later creates a new window",
            "2025-01-09T08:00:00Z",
            "2025-01-09T09:00:00Z",
            "2025-01-09T08:00:00Z",
            "2025-01-09T09:00:00Z",
            "Create",
            CreateWindowCase("li-1", "conversation-1", "2025-01-01T08:00:00Z", "2025-01-01T09:00:00Z")));
        cases.Add(CreateCase(
            "Window before existing windows creates a new window",
            "2025-01-01T08:00:00Z",
            "2025-01-01T09:00:00Z",
            "2025-01-01T08:00:00Z",
            "2025-01-01T09:00:00Z",
            "Create",
            CreateWindowCase("li-1", "conversation-1", "2025-01-10T08:00:00Z", "2025-01-10T09:00:00Z")));
        cases.Add(CreateCase(
            "Window spanning multiple existing windows trims before the next one",
            "2025-01-01T12:00:00Z",
            "2025-01-08T12:00:00Z",
            "2025-01-01T08:00:00Z",
            "2025-01-04T07:59:59.9999999Z",
            "Update",
            CreateWindowCase("li-1", "conversation-1", "2025-01-01T08:00:00Z", "2025-01-01T09:00:00Z"),
            CreateWindowCase("li-2", "conversation-1", "2025-01-04T08:00:00Z", "2025-01-04T09:00:00Z"),
            CreateWindowCase("li-3", "conversation-1", "2025-01-07T08:00:00Z", "2025-01-07T09:00:00Z")));
        return cases;
    }

    public sealed record PlanCase(
        string Name,
        SplitLinkedInConversation Conversation,
        ExistingWindowCase[] ExistingWindows,
        string ExpectedStatus,
        DateTime? ExpectedStartedAtUtc,
        DateTime? ExpectedEndedAtUtc);

    public sealed record ExistingWindowCase(string InteractionId, string ConversationId, string StartedAtUtc, string EndedAtUtc);
}
