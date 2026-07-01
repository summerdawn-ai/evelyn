namespace Summerdawn.Evelyn.Tests.Helpers;

public sealed class IdentityHelperTests
{
    [Theory]
    [InlineData("+41 79 123 45 67", "+41791234567")]
    [InlineData("0041 44 123 45 67", "+41441234567")]
    [InlineData("(079) 123-45-67", "0791234567")]
    public void NormalizePhoneNumber_NormalizesToCanonicalFormat(string value, string expected)
    {
        string result = Summerdawn.Evelyn.IdentityHelper.NormalizePhoneNumber(value);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NormalizePhoneNumber_ReturnsEmptyForBlankValues(string? value)
    {
        string result = Summerdawn.Evelyn.IdentityHelper.NormalizePhoneNumber(value);

        Assert.Equal(string.Empty, result);
    }

    [Theory]
    [InlineData("079 123 45 67")]
    [InlineData("0791234567")]
    public void NormalizePhoneNumber_NormalizesNationalFormatNumbers(string value)
    {
        string result = Summerdawn.Evelyn.IdentityHelper.NormalizePhoneNumber(value);

        Assert.Equal("0791234567", result);
    }
}
