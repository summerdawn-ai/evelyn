using Summerdawn.Evelyn.Pipeline.Conversion;

namespace Summerdawn.Evelyn.Tests.Pipeline.Conversion;


public sealed class MicrosoftEmailConversationSplitterTests
{
    [Fact]
    public void Split_WithGapGreaterThanSevenDays_ReturnsTwoConversationWindows()
    {
        var splitter = new MicrosoftEmailConversationSplitter();
        var messages = new[]
        {
            ConvertTestData.CreateMessage("message-1", "conversation-1", "Coffee?", "2025-01-01T08:00:00Z"),
            ConvertTestData.CreateMessage("message-2", "conversation-1", "Coffee?", "2025-01-10T09:00:00Z"),
        };

        var result = splitter.Split(messages);

        Assert.Equal(2, result.Count);
        Assert.Equal("ConversationId=conversation-1;First=2025-01-01T08:00:00.0000000Z;Last=2025-01-01T08:00:00.0000000Z",
            result[0].SourceReference);
        Assert.Equal("ConversationId=conversation-1;First=2025-01-10T09:00:00.0000000Z;Last=2025-01-10T09:00:00.0000000Z",
            result[1].SourceReference);
    }

    [Fact]
    public void Split_WithGapOfSevenDaysOrLess_KeepsMessagesInOneConversationWindow()
    {
        var splitter = new MicrosoftEmailConversationSplitter();
        var messages = new[]
        {
            ConvertTestData.CreateMessage("message-1", "conversation-1", "Coffee?", "2025-01-01T08:00:00Z"),
            ConvertTestData.CreateMessage("message-2", "conversation-1", "Coffee?", "2025-01-08T08:00:00Z"),
        };

        var result = splitter.Split(messages);

        Assert.Single(result);
        Assert.Equal("ConversationId=conversation-1;First=2025-01-01T08:00:00.0000000Z;Last=2025-01-08T08:00:00.0000000Z",
            result[0].SourceReference);
        Assert.Equal(["message-1", "message-2"], result[0].Messages.Select(message => message.MessageId).ToArray());
    }

    [Fact]
    public void Split_WithOutOfOrderMessages_OrdersMessagesByConversationTimestamp()
    {
        var splitter = new MicrosoftEmailConversationSplitter();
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
