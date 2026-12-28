using System.ClientModel.Primitives;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class ChatGptAuthenticationPolicyTests
{
    [Theory]
    [InlineData("POST", "https://api.openai.com.example.org/v1/responses")]
    [InlineData("POST", "https://api.openai.com/v1/chat/completions")]
    [InlineData("POST", "https://api.openai.com/v1/responses?other=1")]
    [InlineData("GET", "https://api.openai.com/v1/responses")]
    public async Task ProcessAsync_UnexpectedDestination_RejectsBeforeAcquiringToken(string method, string url)
    {
        using var db = new AuthenticationDatabaseFixture();
        using var services = new ServiceCollection().AddHttpClient().BuildServiceProvider();
        var session = new ChatGptAuthenticationSession(new CredentialStore(db), new CredentialProtection(_ => throw new NotSupportedException()),
            services.GetRequiredService<IHttpClientFactory>(), NullLogger<ChatGptAuthenticationSession>.Instance);
        var policy = new ChatGptAuthenticationPolicy("Plan", session);
        using var message = ClientPipeline.Create(new ClientPipelineOptions()).CreateMessage();
        message.Request.Method = method;
        message.Request.Uri = new Uri(url);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ProcessAsync(message, [], 0).AsTask());
        Assert.Contains("Responses endpoint", error.Message);
        Assert.False(message.Request.Headers.TryGetValue("Authorization", out _));
    }
}
