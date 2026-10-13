using Azure.Identity;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Server.Commands;

namespace Summerdawn.Evelyn.Server.Tests;

public sealed class HealthCommandHandlerTests
{
    [Fact]
    public async Task CheckConnectorAsync_MicrosoftAuthenticationFailure_LogsUnhealthyWithReasonWithoutThrowing()
    {
        using var fixture = CreateFixture();

        await fixture.Handler.CheckConnectorAsync("Microsoft", CancellationToken.None);

        Assert.Equal(
            "Health check for connector Microsoft failed: Invalid client secret.",
            Assert.Single(fixture.LoggerProvider.Messages, log => log.Level == LogLevel.Error).Message);
    }

    [Fact]
    public async Task CheckAllAsync_MicrosoftAuthenticationFailure_LogsUnhealthyWithoutThrowingAggregateFailure()
    {
        using var fixture = CreateFixture(includeMicrosoftSettings: true);

        await fixture.Handler.CheckAllAsync(CancellationToken.None);

        Assert.Equal(
            "Health check for connector Microsoft failed: Invalid client secret.",
            Assert.Single(fixture.LoggerProvider.Messages, log => log.Level == LogLevel.Error).Message);
    }

    [Fact]
    public async Task CheckAllAsync_WithMicrosoftCredentialDefaultsAndNoMailbox_SkipsConnector()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Evelyn:Connectors:Microsoft:Credential:CredentialType"] = "InteractiveLoginCredential",
            ["Evelyn:Connectors:Microsoft:Credential:ClientId"] = "cfd41d5c-3902-4a98-8d74-f6a548a16270",
        }).Build();
        bool connectorOptionsResolved = false;
        var services = new ServiceCollection();
        services.AddSingleton<IOptions<MicrosoftConnectorOptions>>(_ =>
        {
            connectorOptionsResolved = true;
            throw new InvalidOperationException("The unconfigured connector must not be resolved.");
        });
        using var provider = services.BuildServiceProvider();
        var loggerProvider = new RecordingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(loggerProvider));
        var handler = new HealthCommandHandler(provider, configuration, loggerFactory.CreateLogger<HealthCommandHandler>());

        await handler.CheckAllAsync(CancellationToken.None);

        Assert.False(connectorOptionsResolved);
        Assert.DoesNotContain(loggerProvider.Messages, entry => entry.Level == LogLevel.Error);
        Assert.Contains(loggerProvider.Messages, entry => entry.Level == LogLevel.Information && entry.Message == "Connector Microsoft is not configured.");
    }

    [Fact]
    public async Task CheckConnectorAsync_WithNoMicrosoftMailbox_LogsUnhealthyWithoutThrowing()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.Configure<MicrosoftConnectorOptions>(configuration.GetSection("Evelyn:Connectors:Microsoft"));
        using var provider = services.BuildServiceProvider();
        var loggerProvider = new RecordingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(loggerProvider));
        var handler = new HealthCommandHandler(provider, configuration, loggerFactory.CreateLogger<HealthCommandHandler>());

        await handler.CheckConnectorAsync("Microsoft", CancellationToken.None);

        Assert.Equal(
            "Health check for connector Microsoft failed: The Microsoft connector is missing its user ID.",
            Assert.Single(loggerProvider.Messages, log => log.Level == LogLevel.Error).Message);
    }

    private static HealthCheckFixture CreateFixture(bool includeMicrosoftSettings = false)
    {
        var services = new ServiceCollection()
            .AddSingleton<IOptions<MicrosoftConnectorOptions>>(Options.Create(new MicrosoftConnectorOptions { UserId = "user@example.com" }))
            .AddSingleton(new MicrosoftGraphPageClient(
                new HttpClient(new ThrowingHttpMessageHandler(new AuthenticationFailedException("Invalid client secret."))),
                NullLogger<MicrosoftGraphPageClient>.Instance))
            .BuildServiceProvider();
        var configurationBuilder = new ConfigurationBuilder();
        if (includeMicrosoftSettings)
        {
            configurationBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Evelyn:Connectors:Microsoft:UserId"] = "user@example.com",
            });
        }

        var loggerProvider = new RecordingLoggerProvider();
        var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(loggerProvider));
        var handler = new HealthCommandHandler(services, configurationBuilder.Build(), loggerFactory.CreateLogger<HealthCommandHandler>());
        return new HealthCheckFixture(handler, services, loggerProvider, loggerFactory);
    }

    private sealed class HealthCheckFixture : IDisposable
    {
        private readonly ServiceProvider services;
        private readonly ILoggerFactory loggerFactory;

        internal HealthCheckFixture(HealthCommandHandler handler, ServiceProvider services, RecordingLoggerProvider loggerProvider,
            ILoggerFactory loggerFactory)
        {
            Handler = handler;
            this.services = services;
            LoggerProvider = loggerProvider;
            this.loggerFactory = loggerFactory;
        }

        internal HealthCommandHandler Handler { get; }
        internal RecordingLoggerProvider LoggerProvider { get; }

        public void Dispose()
        {
            loggerFactory.Dispose();
            services.Dispose();
        }
    }

    private sealed class ThrowingHttpMessageHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromException<HttpResponseMessage>(exception);
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        internal List<(LogLevel Level, string Message)> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => new RecordingLogger(this);

        public void Dispose()
        {
        }

        private sealed class RecordingLogger(RecordingLoggerProvider provider) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => provider.Messages.Add((logLevel, formatter(state, exception)));
        }
    }
}
