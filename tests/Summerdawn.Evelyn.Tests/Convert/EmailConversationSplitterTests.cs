using Summerdawn.Evelyn.Convert;

namespace Summerdawn.Evelyn.Tests.Convert;

public sealed class EmailConversationSplitterTests
{
    [Fact]
    public void Split_WithGapGreaterThanSevenDays_ReturnsTwoConversationWindows()
    {
        var splitter = new EmailConversationSplitter();
        var messages = new[]
        {
            ConvertTestData.CreateMessage("message-1", "conversation-1", "Coffee?", "2025-01-01T08:00:00Z"),
            ConvertTestData.CreateMessage("message-2", "conversation-1", "Coffee?", "2025-01-10T09:00:00Z"),
        };

        var result = splitter.Split(messages);

        Assert.Equal(2, result.Count);
        Assert.Equal(
            "EmailConversation:ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-01T08:00:00Z",
            result[0].SourceReference);
        Assert.Equal(
            "EmailConversation:ConversationId=conversation-1;First=2025-01-10T09:00:00Z;Last=2025-01-10T09:00:00Z",
            result[1].SourceReference);
    }

    [Fact]
    public void Split_WithGapOfSevenDaysOrLess_KeepsMessagesInOneConversationWindow()
    {
        var splitter = new EmailConversationSplitter();
        var messages = new[]
        {
            ConvertTestData.CreateMessage("message-1", "conversation-1", "Coffee?", "2025-01-01T08:00:00Z"),
            ConvertTestData.CreateMessage("message-2", "conversation-1", "Coffee?", "2025-01-08T08:00:00Z"),
        };

        var result = splitter.Split(messages);

        Assert.Single(result);
        Assert.Equal(
            "EmailConversation:ConversationId=conversation-1;First=2025-01-01T08:00:00Z;Last=2025-01-08T08:00:00Z",
            result[0].SourceReference);
        Assert.Equal(["message-1", "message-2"], result[0].Messages.Select(message => message.MessageId).ToArray());
    }

    [Fact]
    public void Split_WithOutOfOrderMessages_OrdersMessagesByConversationTimestamp()
    {
        var splitter = new EmailConversationSplitter();
        var messages = new[]
        {
            ConvertTestData.CreateMessage("message-2", "conversation-1", "Coffee?", "2025-01-02T08:00:00Z"),
            ConvertTestData.CreateMessage("message-1", "conversation-1", "Coffee?", "2025-01-01T08:00:00Z"),
        };

        var result = splitter.Split(messages);

        Assert.Single(result);
        Assert.Equal(["message-1", "message-2"], result[0].Messages.Select(message => message.MessageId).ToArray());
    }
}
