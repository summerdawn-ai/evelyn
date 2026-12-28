using System.Net;
using System.Web;

using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Tests.Clients;

public sealed class ChatGptAuthenticationReceiverTests
{
    [Theory]
    [InlineData("&client_id=issued", "issued")]
    [InlineData("", null)]
    public Task ReceiveCodeAsync_ValidCallback_ReturnsCodeAndOptionalClient(string query, string? expectedClient) =>
        RunLoginAsync(async (client, login, redirect, state, token) =>
        {
            using var response = await client.GetAsync($"{redirect}?state={state}&code=a%2Bb{query}", token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = await login;
            Assert.Equal("a+b", result.Code);
            Assert.Equal(expectedClient, result.Client);
        });

    [Theory]
    [InlineData("?state=other&code=a")]
    [InlineData("?state=expected&state=other&code=a")]
    [InlineData("?code=a")]
    [InlineData("/other?state=expected&code=a")]
    public Task ReceiveCodeAsync_UnrelatedRequest_IgnoresRequestAndAcceptsValidCode(string query) =>
        RunLoginAsync(async (client, login, redirect, state, token) =>
        {
            using var invalid = await client.GetAsync(redirect + query.Replace("expected", state), token);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.False(login.IsCompleted);

            using var accepted = await client.GetAsync($"{redirect}?state={state}&code=valid", token);
            Assert.Equal("valid", (await login).Code);
        });

    [Fact]
    public Task ReceiveCodeAsync_WrongHost_IgnoresRequest() =>
        RunLoginAsync(async (client, login, redirect, state, token) =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{redirect}?state={state}&code=a");
            request.Headers.Host = "localhost:1455";
            using var response = await client.SendAsync(request, token);
            Assert.False(response.IsSuccessStatusCode);
            Assert.False(login.IsCompleted);
        });

    [Theory]
    [InlineData("&error=access_denied&code=a")]
    [InlineData("&code=a&code=b")]
    [InlineData("&code=a&client_id=x&client_id=y")]
    [InlineData("")]
    public Task ReceiveCodeAsync_DeniedOrAmbiguousResponse_EndsAttempt(string query) =>
        RunLoginAsync(async (client, login, redirect, state, token) =>
        {
            using var response = await client.GetAsync($"{redirect}?state={state}{query}", token);
            await Assert.ThrowsAsync<InvalidOperationException>(() => login);
        });

    private static async Task RunLoginAsync(Func<HttpClient, Task<(string Code, string? Client, string Verifier, string Nonce)>, string, string,
        CancellationToken, Task> test)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false });
        var browser = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var login = ChatGptAuthenticationReceiver.ReceiveCodeAsync("host", null, null, browser.SetResult, timeout.Token);
        try
        {
            var first = await Task.WhenAny(browser.Task, login);
            if (first == login)
            {
                await login;
            }
            var query = HttpUtility.ParseQueryString(new Uri(await browser.Task).Query);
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
