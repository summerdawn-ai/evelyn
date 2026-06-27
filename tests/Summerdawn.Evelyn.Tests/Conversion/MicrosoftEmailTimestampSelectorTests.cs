using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Conversion;


public sealed class MicrosoftEmailTimestampSelectorTests
{
    [Fact]
    public void GetCanonicalTimestamp_WithValidReceivedAndSent_ReturnsReceived()
    {
        var message = new MicrosoftEmailRecord("msg-1", "conv-1", null, null, null, null, null, null,
            SentAtUtc: DateTime.ParseAsUtc("2025-01-10T08:00:00Z"),
            ReceivedAtUtc: DateTime.ParseAsUtc("2025-01-10T08:05:00Z"),
            null, null, []);

        var result = MicrosoftEmailTimestampSelector.GetCanonicalTimestamp(message);

        Assert.Equal(DateTime.ParseAsUtc("2025-01-10T08:05:00Z"), result);
    }

    [Fact]
    public void GetCanonicalTimestamp_WithSentOnlyAndNoReceived_ReturnsSent()
    {
        var message = new MicrosoftEmailRecord("msg-1", "conv-1", null, null, null, null, null, null,
            SentAtUtc: DateTime.ParseAsUtc("2025-01-10T08:00:00Z"),
            ReceivedAtUtc: null,
            null, null, []);

        var result = MicrosoftEmailTimestampSelector.GetCanonicalTimestamp(message);

        Assert.Equal(DateTime.ParseAsUtc("2025-01-10T08:00:00Z"), result);
    }

    [Theory]
    [InlineData("1800-01-01T00:00:00Z")]
    [InlineData("0001-01-01T00:00:00Z")]
    [InlineData("1969-12-31T23:59:59Z")]
    public void GetCanonicalTimestamp_WithSentinelReceivedDate_FallsBackToSent(string sentinelReceived)
    {
        var message = new MicrosoftEmailRecord("msg-1", "conv-1", null, null, null, null, null, null,
            SentAtUtc: DateTime.ParseAsUtc("2025-01-10T08:00:00Z"),
            ReceivedAtUtc: DateTime.ParseAsUtc(sentinelReceived),
            null, null, []);

        var result = MicrosoftEmailTimestampSelector.GetCanonicalTimestamp(message);

        Assert.Equal(DateTime.ParseAsUtc("2025-01-10T08:00:00Z"), result);
    }

    [Fact]
    public void GetCanonicalTimestamp_WithNeitherReceivedNorSent_ReturnsCreated()
    {
        var message = new MicrosoftEmailRecord("msg-1", "conv-1", null, null, null, null, null, null,
            SentAtUtc: null,
            ReceivedAtUtc: null,
            null, DateTime.ParseAsUtc("2025-01-10T00:00:00Z"), []);

        var result = MicrosoftEmailTimestampSelector.GetCanonicalTimestamp(message);

        Assert.Equal(DateTime.ParseAsUtc("2025-01-10T00:00:00Z"), result);
    }

    [Fact]
    public void GetCanonicalTimestamp_WithAllTimestampsNull_ReturnsNull()
    {
        var message = new MicrosoftEmailRecord("msg-1", "conv-1", null, null, null, null, null, null,
            SentAtUtc: null, ReceivedAtUtc: null, null, CreatedAtUtc: null, []);

        var result = MicrosoftEmailTimestampSelector.GetCanonicalTimestamp(message);

        Assert.Null(result);
    }
}
