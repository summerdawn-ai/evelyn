using Microsoft.AspNetCore.Http;

namespace Summerdawn.Evelyn.Server.Tests.Helpers;

public sealed class LinkedInAuthenticationReceiverTests
{
    [Theory]
    [InlineData("?state=other&code=a")]
    [InlineData("?state=expected&state=other&code=a")]
    [InlineData("?code=a")]
    public async Task HandleCallbackAsync_InvalidState_IgnoresRequestAndAcceptsOnlyOneValidCode(string query)
    {
        var result = new TaskCompletionSource<string>();
        var invalid = Callback(query);
        await LinkedInAuthenticationReceiver.HandleCallbackAsync(invalid, "expected", result);
        Assert.Equal(400, invalid.Response.StatusCode);
        Assert.False(result.Task.IsCompleted);

        await LinkedInAuthenticationReceiver.HandleCallbackAsync(Callback("?state=expected&code=a%2Bb"), "expected", result);
        var repeat = Callback("?state=expected&code=second");
        await LinkedInAuthenticationReceiver.HandleCallbackAsync(repeat, "expected", result);
        Assert.Equal(409, repeat.Response.StatusCode);
        Assert.Equal("a+b", await result.Task);
    }

    [Theory]
    [InlineData("?state=expected&error=access_denied&code=a")]
    [InlineData("?state=expected&code=a&code=b")]
    [InlineData("?state=expected")]
    public async Task HandleCallbackAsync_DeniedOrInvalidCode_EndsAttempt(string query)
    {
        var result = new TaskCompletionSource<string>();
        await LinkedInAuthenticationReceiver.HandleCallbackAsync(Callback(query), "expected", result);
        await Assert.ThrowsAsync<InvalidOperationException>(() => result.Task);
    }

    private static DefaultHttpContext Callback(string query)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Host = new HostString("localhost", 52381);
        context.Request.Path = "/linkedin/callback";
        context.Request.QueryString = new QueryString(query);
        return context;
    }
}
