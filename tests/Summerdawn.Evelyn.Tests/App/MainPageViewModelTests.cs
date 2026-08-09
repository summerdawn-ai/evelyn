using System.Net;
using System.Net.Http.Json;

using Summerdawn.Evelyn.App.Models;
using Summerdawn.Evelyn.App.Services;
using Summerdawn.Evelyn.App.Storage;

namespace Summerdawn.Evelyn.Tests.App;

public sealed class MainPageViewModelTests
{
    [Fact]
    public async Task ConnectAsync_WithReachableApi_SetsConnectedStateAndPersistsConnection()
    {
        var stateStore = new AppStateStore(new InMemoryPreferences(), new InMemorySecretStore());
        var viewModel = new MainPageViewModel(
            stateStore,
            new EvelynApiClient(new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.MethodNotAllowed)))),
            new ConnectionSettingsValidator())
        {
            BaseUrl = "http://10.0.2.2:5001",
            ApiKey = " demo-key ",
        };

        await viewModel.ConnectAsync();
        var snapshot = await stateStore.LoadAsync();

        Assert.True(viewModel.IsConfigured);
        Assert.True(viewModel.IsConnected);
        Assert.Equal("Connected", viewModel.ConnectionStateLabel);
        Assert.Equal("Connected to http://10.0.2.2:5001/", viewModel.StatusMessage);
        Assert.NotNull(snapshot.ConnectionSettings);
        Assert.Equal("http://10.0.2.2:5001/", snapshot.ConnectionSettings!.BaseUrl);
        Assert.Equal("demo-key", snapshot.ConnectionSettings.ApiKey);
    }

    [Fact]
    public async Task SendAsync_WithSuccessfulApiResponse_AppendsMessagesAndPersistsConversation()
    {
        int postCount = 0;
        var stateStore = new AppStateStore(new InMemoryPreferences(), new InMemorySecretStore());
        var viewModel = new MainPageViewModel(
            stateStore,
            new EvelynApiClient(new HttpClient(new StubHttpMessageHandler(request =>
            {
                if (request.Method == HttpMethod.Get)
                {
                    return new HttpResponseMessage(HttpStatusCode.MethodNotAllowed);
                }

                postCount++;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new QueryResponse("Here is the answer.", "conversation-42")),
                };
            }))),
            new ConnectionSettingsValidator())
        {
            BaseUrl = "http://10.0.2.2:5001/",
        };

        await viewModel.ConnectAsync();
        viewModel.ApplyPrompt("Which relationships need attention this week?");

        await viewModel.SendAsync();
        var snapshot = await stateStore.LoadAsync();

        Assert.Equal(1, postCount);
        Assert.True(viewModel.IsConnected);
        Assert.Equal(string.Empty, viewModel.InputText);
        Assert.Equal(2, viewModel.Messages.Count);
        Assert.Collection(
            viewModel.Messages,
            message =>
            {
                Assert.True(message.IsUser);
                Assert.Equal("Which relationships need attention this week?", message.Text);
            },
            message =>
            {
                Assert.True(message.IsAgent);
                Assert.Equal("Here is the answer.", message.Text);
            });
        Assert.Equal("conversation-42", snapshot.ConversationId);
        Assert.Equal(2, snapshot.Messages.Count);
    }

    [Fact]
    public async Task DisconnectAsync_ClearsSavedConnectionAndTranscript()
    {
        var stateStore = new AppStateStore(new InMemoryPreferences(), new InMemorySecretStore());
        var viewModel = new MainPageViewModel(
            stateStore,
            new EvelynApiClient(new HttpClient(new StubHttpMessageHandler(request =>
                request.Method == HttpMethod.Get
                    ? new HttpResponseMessage(HttpStatusCode.MethodNotAllowed)
                    : new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(new QueryResponse("Answer", "conversation-7")),
                    }))),
            new ConnectionSettingsValidator())
        {
            BaseUrl = "http://10.0.2.2:5001/",
        };

        await viewModel.ConnectAsync();
        viewModel.ApplyPrompt("Who did I speak with?");
        await viewModel.SendAsync();

        await viewModel.DisconnectAsync();
        var snapshot = await stateStore.LoadAsync();

        Assert.False(viewModel.IsConfigured);
        Assert.False(viewModel.IsConnected);
        Assert.Empty(viewModel.Messages);
        Assert.Equal("Disconnected. Add another endpoint to reconnect.", viewModel.StatusMessage);
        Assert.Null(snapshot.ConnectionSettings);
        Assert.Null(snapshot.ConversationId);
        Assert.Empty(snapshot.Messages);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }

    private sealed class InMemoryPreferences : IAppPreferences
    {
        private readonly Dictionary<string, string> values = [];

        public string? GetString(string key) => values.TryGetValue(key, out string? value) ? value : null;

        public void SetString(string key, string value) => values[key] = value;

        public void Remove(string key) => values.Remove(key);
    }

    private sealed class InMemorySecretStore : ISecretStore
    {
        private readonly Dictionary<string, string> values = [];

        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(values.TryGetValue(key, out string? value) ? value : null);

        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
        {
            values[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            values.Remove(key);
            return Task.CompletedTask;
        }
    }
}
