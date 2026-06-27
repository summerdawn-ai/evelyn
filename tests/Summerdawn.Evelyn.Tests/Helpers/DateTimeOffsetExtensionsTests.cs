namespace Summerdawn.Evelyn.Tests;

public sealed class DateTimeOffsetExtensionsTests
{
    [Theory]
    [InlineData("2025-01-01T08:00:00Z", "2025-01-01T08:00:00.0000000Z")]
    [InlineData("2025-01-01T09:00:00+01:00", "2025-01-01T08:00:00.0000000Z")]
    [InlineData("2025-01-01T08:00:00", "2025-01-01T08:00:00.0000000Z")]
    public void ParseAsUtc_NormalizesToUtc(string value, string expectedIso)
    {
        var parsed = DateTime.ParseAsUtc(value);

        Assert.Equal(expectedIso, parsed.ToString("O"));
    }
}