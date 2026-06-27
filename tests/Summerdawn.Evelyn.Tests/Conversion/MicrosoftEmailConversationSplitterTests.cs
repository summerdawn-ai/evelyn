using Summerdawn.Evelyn.Conversion;

namespace Summerdawn.Evelyn.Tests.Conversion;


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

    [Fact]
    public void Split_WithValidReceivedAndSent_UsesReceivedForOrdering()
    {
        // Message-1 has an earlier sent time but a later received time; ordering should use received.
        var splitter = new MicrosoftEmailConversationSplitter();
        var messages = new[]
        {
            ConvertTestData.CreateMessage("message-1", "conversation-1", "Hello", "2025-01-01T08:00:00Z", "2025-01-02T09:00:00Z"),
            ConvertTestData.CreateMessage("message-2", "conversation-1", "Hello", "2025-01-02T08:00:00Z", "2025-01-02T08:30:00Z"),
        };

        var result = splitter.Split(messages);

        Assert.Single(result);
        // message-2 has an earlier received timestamp and should come first.
        Assert.Equal(["message-2", "message-1"], result[0].Messages.Select(message => message.MessageId).ToArray());
    }

    [Fact]
    public void Split_WithSentinelReceivedDate_FallsBackToSentForOrdering()
    {
        // message-1 has a sentinel received date (1800-01-01) and should order by its sent time instead.
        var splitter = new MicrosoftEmailConversationSplitter();
        var messages = new[]
        {
            ConvertTestData.CreateMessage("message-1", "conversation-1", "Hello", "2025-01-01T08:00:00Z", "1800-01-01T00:00:00Z"),
            ConvertTestData.CreateMessage("message-2", "conversation-1", "Hello", "2025-01-02T08:00:00Z"),
        };

        var result = splitter.Split(messages);

        Assert.Single(result);
        Assert.Equal(["message-1", "message-2"], result[0].Messages.Select(message => message.MessageId).ToArray());
    }
}

