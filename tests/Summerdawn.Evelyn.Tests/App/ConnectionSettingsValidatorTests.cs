using Summerdawn.Evelyn.App.Services;

namespace Summerdawn.Evelyn.Tests.App;

public sealed class ConnectionSettingsValidatorTests
{
    [Fact]
    public void Create_NormalizesBaseUrlAndOptionalApiKey()
    {
        var validator = new ConnectionSettingsValidator();

        var settings = validator.Create("http://10.0.2.2:5000", "  secret-key  ");

        Assert.Equal("http://10.0.2.2:5000/", settings.BaseUrl);
        Assert.Equal("secret-key", settings.ApiKey);
    }

    [Fact]
    public void Create_ThrowsClearErrorForInvalidUrl()
    {
        var validator = new ConnectionSettingsValidator();

        var exception = Assert.Throws<InvalidOperationException>(() => validator.Create("not-a-url", null));

        Assert.Equal("Enter a valid absolute API URL.", exception.Message);
    }
}
