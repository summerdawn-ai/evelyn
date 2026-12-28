using System.Net;
using System.Web;

using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Tests.Clients;

public sealed class LinkedInAuthenticationReceiverTests
{
    [Theory]
    [InlineData("?state=other&code=a")]
    [InlineData("?state=expected&state=other&code=a")]
    [InlineData("?code=a")]
    public Task AuthorizeAsync_InvalidState_IgnoresRequestAndAcceptsFirstValidCode(string query) =>
        RunLoginAsync(async (client, login, redirect, state, token) =>
        {
            using var invalid = await client.GetAsync(redirect + query.Replace("expected", state), token);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.False(login.IsCompleted);

            using var accepted = await client.GetAsync($"{redirect}?state={state}&code=a%2Bb", token);
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
            Assert.Equal("a+b", await login);
        });

    [Theory]
    [InlineData("&error=access_denied&code=a")]
    [InlineData("&code=a&code=b")]
    [InlineData("")]
    public Task AuthorizeAsync_DeniedOrInvalidCode_EndsAttempt(string query) =>
        RunLoginAsync(async (client, login, redirect, state, token) =>
        {
            using var response = await client.GetAsync($"{redirect}?state={state}{query}", token);
            await Assert.ThrowsAsync<InvalidOperationException>(() => login);
        });

    private static async Task RunLoginAsync(Func<HttpClient, Task<string>, string, string, CancellationToken, Task> test)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false });
        var browser = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var login = LinkedInAuthenticationReceiver.AuthorizeAsync("scope", browser.SetResult, timeout.Token);
        try
        {
            var url = await Task.WhenAny(browser.Task, login);
            var query = HttpUtility.ParseQueryString(new Uri(await url).Query);
            await test(client, login, query["redirect_uri"]!, query["state"]!, timeout.Token);
        }
        finally
        {
            // Release the shared callback port without masking a failed request or assertion.
            await timeout.CancelAsync();
            await ((Task)login).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        }
    }
}
