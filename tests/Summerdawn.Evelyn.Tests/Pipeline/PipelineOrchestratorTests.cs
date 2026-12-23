using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

using Microsoft.Agents.AI;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.DependencyInjection;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.Tests.Pipeline;

public sealed class PipelineOrchestratorTests
{
    [Fact]
    public async Task RunAsync_WithTwoConfiguredConnectors_ImportsThenConvertsRefinesAndCleansUpBeforeRepeating()
    {
        // Configure both sources and pause their first responses to observe phase order.
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        using var services = CreateServices(fixture, microsoftHandler, linkedInHandler, microsoftConfigured: true, linkedInConfigured: true);
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();

        using var cancellation = new CancellationTokenSource();
        var pipeline = orchestrator.RunAsync(TimeSpan.FromMilliseconds(50), cancellation.Token);
        await WaitForFirstRequestOrFailureAsync(pipeline, microsoftHandler.WaitForFirstRequestAsync());
        Assert.Equal(0, linkedInHandler.RequestCount);

        microsoftHandler.ReleaseFirstRequest();
        await WaitForFirstRequestOrFailureAsync(pipeline, linkedInHandler.WaitForFirstRequestAsync());
        int firstCycleMicrosoftRequests = microsoftHandler.RequestCount;

        // Microsoft raw data is present, but conversion waits until the selected LinkedIn imports finish too.
        Assert.Equal(1, await fixture.CreateRawRepository().CountAsync("MicrosoftContact"));
        await using (var beforeConversion = fixture.CreateDerivedDbContext())
        {
            Assert.Equal(0, await beforeConversion.Contacts.CountAsync());
        }

        // Block the next import before it can replace cleaned-up payloads.
        microsoftHandler.PauseAfter = firstCycleMicrosoftRequests;
        linkedInHandler.ReleaseFirstRequest();
        await WaitForRequestCountOrFailureAsync(pipeline, microsoftHandler, firstCycleMicrosoftRequests + 1);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pipeline);

        // Cleanup can release the payloads only after refinement resolves and enriches the contacts.
        Assert.Equal(1, microsoftHandler.MaximumConcurrentRequests);
        Assert.Equal(1, linkedInHandler.MaximumConcurrentRequests);
        Assert.Equal(0, await fixture.CreateRawRepository().CountAsync("MicrosoftContact"));
        Assert.Equal(0, await fixture.CreateRawRepository().CountAsync("LinkedInConnection"));
        await using var raw = new SqliteConnection($"Data Source={Path.Combine(fixture.DirectoryPath, "raw.db")};Pooling=False");
        await raw.OpenAsync();
        await using var command = raw.CreateCommand();
        command.CommandText = """
            SELECT COUNT(DISTINCT Type) FROM Run
            WHERE Operation = 'Cleanup' AND State = 'Completed' AND json_extract(DetailsJson, '$.force') = 0
            """;
        Assert.Equal(5L, await command.ExecuteScalarAsync());

        await using var convertedContext = fixture.CreateDerivedDbContext();
        Assert.Equal(1, await convertedContext.ContactIdentities.CountAsync(identity =>
            identity.Type == ContactIdentityType.LinkedInProfileUrl && identity.ContactId != null));
        Assert.True(await convertedContext.Contacts.AnyAsync(contact => contact.Summary == "Pipeline test enrichment."));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunSourceImportAsync_ImportsOnlyTheRequestedSource(bool microsoft)
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        using var services = CreateServices(fixture, microsoftHandler, linkedInHandler, microsoftConfigured: microsoft, linkedInConfigured: !microsoft);
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();
        microsoftHandler.ReleaseFirstRequest();
        linkedInHandler.ReleaseFirstRequest();

        if (microsoft)
        {
            await orchestrator.RunMicrosoftImportAsync();
        }
        else
        {
            await orchestrator.RunLinkedInImportAsync();
        }

        Assert.Equal(microsoft ? 1 : 0, await fixture.CreateRawRepository().CountAsync("MicrosoftContact"));
        Assert.Equal(microsoft ? 0 : 1, await fixture.CreateRawRepository().CountAsync("LinkedInConnection"));
        Assert.Equal(microsoft, microsoftHandler.RequestCount > 0);
        Assert.Equal(!microsoft, linkedInHandler.RequestCount > 0);
        await using var convertedContext = fixture.CreateDerivedDbContext();
        Assert.Equal(microsoft ? 1 : 0, await convertedContext.Contacts.CountAsync());
        Assert.Equal(microsoft ? 0 : 1, await convertedContext.ContactIdentities.CountAsync(identity =>
            identity.Type == ContactIdentityType.LinkedInProfileUrl));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunSourceImportAsync_WithFullImport_DoesNotApplyIncrementalBaseline(bool microsoft)
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        using var services = CreateServices(fixture, microsoftHandler, linkedInHandler, microsoftConfigured: microsoft,
            linkedInConfigured: !microsoft, microsoftResources: microsoft ? ["Contacts"] : null,
            linkedInResources: microsoft ? null : ["Connections"]);
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();
        microsoftHandler.ReleaseFirstRequest();
        linkedInHandler.ReleaseFirstRequest();

        if (microsoft)
        {
            await orchestrator.RunMicrosoftImportAsync();
            await orchestrator.RunMicrosoftImportAsync(full: true);
        }
        else
        {
            await orchestrator.RunLinkedInImportAsync();
            await orchestrator.RunLinkedInImportAsync(full: true);
        }

        var repository = new SqliteEvelynRawRepositoryForImport(Path.Combine(fixture.DirectoryPath, "raw.db"));
        var run = await repository.LoadLatestRunAsync(microsoft ? "MicrosoftContact" : "LinkedInConnection", ["Completed"]);
        Assert.NotNull(run);
        using var details = JsonDocument.Parse(run.DetailsJson);
        Assert.Equal(JsonValueKind.Null, details.RootElement.GetProperty("incrementalBaselineUtc").ValueKind);
        Assert.Equal(microsoft ? 2 : 4, microsoft ? microsoftHandler.RequestCount : linkedInHandler.RequestCount);
    }

    [Fact]
    public async Task RunImportAsync_UsesConfiguredResourcesAndInteractionAgeFilters()
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        using var services = CreateServices(fixture, microsoftHandler, linkedInHandler, microsoftConfigured: true, linkedInConfigured: true,
            microsoftResources: ["Email"], microsoftInteractionMaxAge: "2024-06-01T00:00:00Z",
            linkedInResources: ["Inbox"], linkedInInteractionMaxAge: "2024-06-01T00:00:00Z");
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();
        microsoftHandler.ReleaseFirstRequest();
        linkedInHandler.ReleaseFirstRequest();

        await orchestrator.RunImportAsync();

        string microsoftRequest = Uri.UnescapeDataString(Assert.Single(microsoftHandler.Requests));
        string linkedInRequest = Uri.UnescapeDataString(Assert.Single(linkedInHandler.Requests));
        Assert.EndsWith("/messages", new Uri(microsoftRequest).AbsolutePath, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("receivedDateTime gt 2024-06-01T00:00:00.0000000+00:00", microsoftRequest);
        Assert.DoesNotContain("/contacts", microsoftRequest, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=CONNECTIONS", linkedInRequest, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("/memberSnapshotData", new Uri(linkedInRequest).AbsolutePath, StringComparison.OrdinalIgnoreCase);

        var importRepository = new SqliteEvelynRawRepositoryForImport(Path.Combine(fixture.DirectoryPath, "raw.db"));
        var linkedInRun = await importRepository.LoadLatestRunAsync("LinkedInMessage", ["Completed"]);
        Assert.NotNull(linkedInRun);
        using var details = JsonDocument.Parse(linkedInRun.DetailsJson);
        Assert.Equal("sentAtUtc gt 2024-06-01T00:00:00.0000000+00:00", details.RootElement.GetProperty("filter").GetString());
    }

    [Fact]
    public async Task RunImportAsync_WithEmptyResourceSelections_DoesNoImportWork()
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        using var services = CreateServices(fixture, microsoftHandler, linkedInHandler, microsoftConfigured: true, linkedInConfigured: true,
            configureServices: configuredServices =>
            {
                configuredServices.Configure<PipelineOrchestratorOptions>(pipeline =>
                {
                    pipeline.MicrosoftFilter.Resources = [];
                    pipeline.LinkedInFilter.Resources = [];
                });
            });
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();

        await orchestrator.RunImportAsync();

        Assert.Equal(0, microsoftHandler.RequestCount);
        Assert.Equal(0, linkedInHandler.RequestCount);
    }

    [Fact]
    public async Task RunImportAsync_WithInvalidInteractionMaxAgeAndNonInteractionResources_ThrowsBeforeNetworkRequests()
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        using var services = CreateServices(fixture, microsoftHandler, linkedInHandler, microsoftConfigured: true, linkedInConfigured: true,
            microsoftResources: ["Contacts"], microsoftInteractionMaxAge: "invalid",
            linkedInResources: ["Connections"], linkedInInteractionMaxAge: "invalid");
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();

        await Assert.ThrowsAsync<FormatException>(() => orchestrator.RunImportAsync());

        Assert.Equal(0, microsoftHandler.RequestCount);
        Assert.Equal(0, linkedInHandler.RequestCount);
    }

    [Fact]
    public async Task RunImportAsync_WhenNoConnectorIsConfigured_FailsBeforeStartingWork()
    {
        // Arrange an unconfigured pipeline and request-counting handlers to detect accidental network work.
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        using var services = CreateServices(fixture, microsoftHandler, linkedInHandler, microsoftConfigured: false, linkedInConfigured: false);
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();

        // Request all-source import and capture the expected configuration failure.
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => orchestrator.RunImportAsync(cancellationToken: CancellationToken.None));

        // Assert that the runner fails before either connector receives a request.
        Assert.Contains("No Microsoft or LinkedIn connector is configured", exception.Message);
        Assert.Equal(0, microsoftHandler.RequestCount);
        Assert.Equal(0, linkedInHandler.RequestCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunSourceImportAsync_WhenRequestedConnectorIsNotConfigured_FailsBeforeStartingWork(bool microsoftConfigured)
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        using var services = CreateServices(fixture, microsoftHandler, linkedInHandler,
            microsoftConfigured, linkedInConfigured: !microsoftConfigured);
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => microsoftConfigured
            ? orchestrator.RunLinkedInImportAsync(cancellationToken: CancellationToken.None)
            : orchestrator.RunMicrosoftImportAsync(cancellationToken: CancellationToken.None));
        Assert.Equal(0, microsoftHandler.RequestCount);
        Assert.Equal(0, linkedInHandler.RequestCount);
    }

    [Fact]
    public async Task RunRefinementAsync_WithMalformedSourceReference_RecordsSkippedInteraction()
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        using var services = CreateServices(fixture, microsoftHandler, linkedInHandler, microsoftConfigured: false, linkedInConfigured: false,
            configureServices: provider => provider.AddSingleton<IAIAgentFactory, UnexpectedAgentFactory>());
        await using var dbContext = fixture.CreateDerivedDbContext();
        dbContext.Interactions.Add(new InteractionEntity
        {
            Id = "event-1",
            Type = InteractionType.CalendarEvent,
            NeedsEnrichment = true,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.CalendarEvent,
            SourceReference = "invalid",
        });
        await dbContext.SaveChangesAsync();

        await services.GetRequiredService<PipelineOrchestrator>().RunRefinementAsync();

        var run = await dbContext.Runs.SingleAsync(run => run.Type == "InteractionEnrichment");
        using var details = JsonDocument.Parse(run.DetailsJson);
        Assert.Equal(1, details.RootElement.GetProperty("skipped").GetInt32());
        Assert.Equal(0, details.RootElement.GetProperty("processed").GetInt32());
    }

    [Fact]
    public async Task RunRefinementAsync_WhenStepThrowsInRepeatingMode_ContinuesLaterSteps()
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        var refinementRetried = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var services = CreateServices(fixture, microsoftHandler, linkedInHandler, microsoftConfigured: true, linkedInConfigured: true,
            configureServices: provider => ReplaceRefinementServiceToFailOnce(provider, refinementRetried));
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();
        microsoftHandler.ReleaseFirstRequest();
        linkedInHandler.ReleaseFirstRequest();
        await orchestrator.RunImportAsync();

        using var cancellation = new CancellationTokenSource();
        var refinement = orchestrator.RunRefinementAsync(TimeSpan.FromMilliseconds(50), cancellation.Token);
        await WaitForEnrichedContactAsync(fixture);
        await refinementRetried.Task.WaitAsync(TimeSpan.FromSeconds(20));
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refinement);

        await using var dbContext = fixture.CreateDerivedDbContext();
        Assert.True(await dbContext.Contacts.AnyAsync(contact => contact.Summary == "Pipeline test enrichment."));
    }

    [Fact]
    public async Task RunCleanupAsync_WhenHistoryWriteFails_RollsBackResourceStopsCycleAndAllowsRetry()
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        await using var services = CreateServices(fixture, microsoftHandler, linkedInHandler, microsoftConfigured: false, linkedInConfigured: false);
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();
        await using var raw = fixture.CreateRawRepository();
        await using var db = new SqliteConnection($"Data Source={Path.Combine(fixture.DirectoryPath, "raw.db")};Pooling=False");
        await db.OpenAsync();
        await using var command = db.CreateCommand();
        command.CommandText = """
            INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
                VALUES ('run','Import','MicrosoftEmail','Running','{"cursor":12}','2026-09-30','2026-09-30');
            INSERT INTO MicrosoftContact (ContactId, RunReference, RawJson) VALUES ('m','RunId=other','{}');
            INSERT INTO MicrosoftEmail (MessageId, RunReference, RawJson) VALUES ('a','RunId=run','{}'), ('b','RunId=run','{}');
            INSERT INTO MicrosoftEvent (EventId, RunReference, RawJson) VALUES ('e','RunId=other','{}');
            CREATE TRIGGER RejectCompletion BEFORE INSERT ON Run
            WHEN NEW.Operation='Cleanup' AND NEW.Type='MicrosoftEmail' AND NEW.State='Completed'
            BEGIN SELECT RAISE(ABORT, 'simulated failure'); END;
            """;
        await command.ExecuteNonQueryAsync();

        await Assert.ThrowsAsync<SqliteException>(() => orchestrator.RunCleanupAsync(force: true));

        // Contacts committed, email rolled back, and no later resource was attempted.
        Assert.Equal(0, await raw.CountAsync("MicrosoftContact"));
        Assert.Equal(2, await raw.CountAsync("MicrosoftEmail"));
        Assert.Equal(1, await raw.CountAsync("MicrosoftEvent"));
        command.CommandText = "SELECT group_concat(Type || ':' || State, ',' ORDER BY rowid) FROM Run WHERE Operation='Cleanup'";
        Assert.Equal("MicrosoftContact:Completed,MicrosoftEmail:Faulted", await command.ExecuteScalarAsync());
        command.CommandText = "SELECT json_extract(LastErrorResponseJson, '$.type') FROM Run WHERE State='Faulted'";
        Assert.Equal("SqliteException", await command.ExecuteScalarAsync());

        command.CommandText = "DROP TRIGGER RejectCompletion";
        await command.ExecuteNonQueryAsync();
        await orchestrator.RunCleanupAsync(force: true);
        Assert.Equal(0, await raw.CountAsync("MicrosoftEmail"));
        Assert.Equal(0, await raw.CountAsync("MicrosoftEvent"));
        command.CommandText = "SELECT json_extract(DetailsJson, '$.cursor') FROM Run WHERE Id='run' AND State='Running'";
        Assert.Equal(12L, await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task RunCleanupAsync_WhenRepeating_RestartsAtFirstResourceAfterFailure()
    {
        await using var fixture = await PipelineDatabaseFixture.CreateAsync();
        using var microsoftHandler = new BlockingPipelineHandler(CreateMicrosoftResponse);
        using var linkedInHandler = new BlockingPipelineHandler(CreateLinkedInResponse);
        await using var services = CreateServices(fixture, microsoftHandler, linkedInHandler, microsoftConfigured: false, linkedInConfigured: false);
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();
        await using var db = new SqliteConnection($"Data Source={Path.Combine(fixture.DirectoryPath, "raw.db")};Pooling=False");
        await db.OpenAsync();
        await using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TRIGGER FailFirstCleanup BEFORE INSERT ON Run
            WHEN NEW.Operation='Cleanup' AND NEW.Type='MicrosoftEmail' AND NEW.State='Completed'
                AND NOT EXISTS (SELECT 1 FROM Run WHERE State='Faulted')
            BEGIN SELECT RAISE(ABORT, 'transient failure'); END;
            """;
        await command.ExecuteNonQueryAsync();

        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var cleanup = orchestrator.RunCleanupAsync("Microsoft", TimeSpan.FromMilliseconds(50), cancellationToken: cancellation.Token);
        try
        {
            // Observe the first two cycles without assuming how quickly the retry runs.
            command.CommandText = """
                SELECT group_concat(Type || ':' || State, ',') FROM
                    (SELECT Type, State FROM Run WHERE Operation='Cleanup' ORDER BY rowid LIMIT 5)
                HAVING COUNT(*) = 5
                """;
            string? history;
            do
            {
                await Task.Delay(10, cancellation.Token);
                history = await command.ExecuteScalarAsync(cancellation.Token) as string;
            }
            while (history is null);

            Assert.Equal("MicrosoftContact:Completed,MicrosoftEmail:Faulted,MicrosoftContact:Completed,MicrosoftEmail:Completed,MicrosoftEvent:Completed", history);
        }
        finally
        {
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cleanup);
        }
    }

    [Fact]
    public async Task RunCleanupAsync_WithForceAndInterval_RejectsRepeatedDeletion()
    {
        using var services = new ServiceCollection().AddLogging().AddSingleton<PipelineOrchestrator>().BuildServiceProvider();
        var orchestrator = services.GetRequiredService<PipelineOrchestrator>();

        await Assert.ThrowsAsync<ArgumentException>(() => orchestrator.RunCleanupAsync(interval: TimeSpan.FromDays(1), force: true,
            cancellationToken: new CancellationToken(canceled: true)));
    }

    private static ServiceProvider CreateServices(PipelineDatabaseFixture fixture, BlockingPipelineHandler microsoftHandler, BlockingPipelineHandler linkedInHandler,
        bool microsoftConfigured, bool linkedInConfigured, Action<ServiceCollection>? configureServices = null, string[]? microsoftResources = null,
        string? microsoftInteractionMaxAge = null, string[]? linkedInResources = null, string? linkedInInteractionMaxAge = null)
    {
        // Build real pipeline services over isolated storage with in-memory settings and deterministic substitutes.
        var settings = new Dictionary<string, string?>
        {
            ["Evelyn:DataDirectory"] = fixture.DirectoryPath,
            ["Evelyn:Connectors:Microsoft:UserId"] = microsoftConfigured ? "test-user@example.com" : null,
            ["Evelyn:Connectors:Microsoft:Credential:Type"] = microsoftConfigured ? "ClientSecretCredential" : null,
            ["Evelyn:Connectors:LinkedIn:UserId"] = linkedInConfigured ? "test-linkedin-user" : null,
            ["Evelyn:Connectors:LinkedIn:Credential:Type"] = linkedInConfigured ? "AccessTokenCredential" : null,
            ["Evelyn:Connectors:LinkedIn:Credential:AccessToken"] = linkedInConfigured ? "test-linkedin-token" : null,
            ["Evelyn:Connectors:Microsoft:Filter:InteractionMaxAge"] = microsoftInteractionMaxAge,
            ["Evelyn:Connectors:LinkedIn:Filter:InteractionMaxAge"] = linkedInInteractionMaxAge,
        };
        AddResources(settings, "Evelyn:Connectors:Microsoft:Filter:Resources", microsoftResources);
        AddResources(settings, "Evelyn:Connectors:LinkedIn:Filter:Resources", linkedInResources);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        // Replace external authentication and network handlers so requests stay within the test.
        if (microsoftConfigured)
        {
            services.RemoveAll<TokenCredential>();
            services.AddSingleton<TokenCredential>(new TestTokenCredential());
        }

        services.AddHttpClient<MicrosoftGraphPageClient>().ConfigurePrimaryHttpMessageHandler(() => microsoftHandler);
        services.AddHttpClient<LinkedInDmaPageClient>().ConfigurePrimaryHttpMessageHandler(() => linkedInHandler);

        // Keep refinement deterministic so assertions don't depend on model-backed behavior.
        services.AddSingleton<IContactEnrichmentProcessor, TestContactEnrichmentProcessor>();
        services.AddSingleton<IContactDeduplicationProcessor, TestContactDeduplicationProcessor>();
        services.AddSingleton<IContactAttributionProcessor, TestContactAttributionProcessor>();
        services.AddSingleton<IContactRollupProcessor, TestContactRollupProcessor>();
        configureServices?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private static void AddResources(IDictionary<string, string?> settings, string key, string[]? resources)
    {
        if (resources is null)
        {
            return;
        }

        for (int index = 0; index < resources.Length; index++)
        {
            settings[$"{key}:{index}"] = resources[index];
        }
    }

    private static async Task WaitForEnrichedContactAsync(PipelineDatabaseFixture fixture)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (true)
        {
            await using var context = fixture.CreateDerivedDbContext();
            if (await context.Contacts.AnyAsync(contact => contact.Summary == "Pipeline test enrichment.", timeout.Token))
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }

    private static void ReplaceRefinementServiceToFailOnce(ServiceCollection services, TaskCompletionSource refinementRetried)
    {
        int creationCount = 0;
        services.Replace(ServiceDescriptor.Scoped<RefinementService>(provider =>
        {
            int currentCreation = Interlocked.Increment(ref creationCount);
            if (currentCreation == 1)
            {
                throw new InvalidOperationException("Simulated refinement-step failure.");
            }

            if (currentCreation == 5)
            {
                refinementRetried.TrySetResult();
            }

            return ActivatorUtilities.CreateInstance<RefinementService>(provider);
        }));
    }

    private static HttpResponseMessage CreateMicrosoftResponse(HttpRequestMessage request)
    {
        // Return contacts only for the contacts endpoint; other imported resources receive empty results.
        string response = request.RequestUri?.AbsolutePath.EndsWith("/contacts", StringComparison.OrdinalIgnoreCase) == true
            ? CreateMicrosoftContacts()
            : """{"value":[]}""";
        return JsonResponse(HttpStatusCode.OK, response);
    }

    private static HttpResponseMessage CreateLinkedInResponse(HttpRequestMessage request)
    {
        // Return one connection page for the connections request and empty results for other LinkedIn imports.
        string response = request.RequestUri?.Query.Contains("domain=CONNECTIONS", StringComparison.OrdinalIgnoreCase) == true
            && request.RequestUri.Query.Contains("start=0", StringComparison.OrdinalIgnoreCase)
            ? CreateLinkedInConnections()
            : """{"elements":[],"paging":{"links":[]}}""";
        return JsonResponse(HttpStatusCode.OK, response);
    }

    private static string CreateMicrosoftContacts() =>
        JsonSerializer.Serialize(new
        {
            value = new[]
            {
                new
                {
                    id = "microsoft-contact-1",
                    displayName = "Pipeline Contact 1",
                    givenName = "Pipeline",
                    surname = "Contact 1",
                    emailAddresses = new[] { new { address = "contact1@example.com", name = "Pipeline Contact 1" } },
                    createdDateTime = "2026-09-01T00:00:00Z",
                    lastModifiedDateTime = "2026-09-01T00:00:00Z",
                    changeKey = "change-1",
                },
            },
        });

    private static string CreateLinkedInConnections() =>
        """
        {
          "elements": [
            {
              "snapshotData": [
                {
                  "URL": "https://www.linkedin.com/in/pipeline-contact",
                  "First Name": "Pipeline",
                  "Last Name": "Contact",
                  "Connected On": "20 May 2026"
                }
              ]
            }
          ],
          "paging": {
            "links": []
          }
        }
        """;

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string content) => new(statusCode)
    {
        Content = new StringContent(content, Encoding.UTF8, "application/json"),
    };

    private static async Task WaitForFirstRequestOrFailureAsync(Task operation, Task firstRequest)
    {
        // Surface a failed worker immediately instead of waiting for a request that will never arrive.
        var completed = await Task.WhenAny(operation, firstRequest).WaitAsync(TimeSpan.FromSeconds(10));
        if (completed == operation)
        {
            await operation;
        }

        await firstRequest;
    }

    private static async Task WaitForRequestCountOrFailureAsync(Task operation, BlockingPipelineHandler handler, int expectedCount)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (handler.RequestCount < expectedCount)
        {
            if (operation.IsCompleted)
            {
                await operation;
                throw new InvalidOperationException("The pipeline ended before starting the next cycle.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }

    private sealed class BlockingPipelineHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        private readonly ConcurrentQueue<string> requests = new();
        private readonly TaskCompletionSource firstRequestStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource firstRequestReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int requestCount;
        private int activeRequests;
        private int maximumConcurrentRequests;

        public int PauseAfter { get; set; } = int.MaxValue;

        public int RequestCount => Volatile.Read(ref requestCount);

        public int MaximumConcurrentRequests => Volatile.Read(ref maximumConcurrentRequests);

        public string[] Requests => requests.ToArray();

        public Task WaitForFirstRequestAsync() => firstRequestStarted.Task;

        public void ReleaseFirstRequest() => firstRequestReleased.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            int requestNumber = Interlocked.Increment(ref requestCount);
            requests.Enqueue(request.RequestUri?.ToString() ?? string.Empty);
            int active = Interlocked.Increment(ref activeRequests);
            UpdateMaximum(active);
            try
            {
                if (requestNumber == 1)
                {
                    // Pause the first request so tests can control when its import response completes.
                    firstRequestStarted.TrySetResult();
                    await firstRequestReleased.Task.WaitAsync(cancellationToken);
                }
                else if (requestNumber > PauseAfter)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }

                return responseFactory(request);
            }
            finally
            {
                Interlocked.Decrement(ref activeRequests);
            }
        }

        private void UpdateMaximum(int current)
        {
            int observed;
            do
            {
                observed = Volatile.Read(ref maximumConcurrentRequests);
                if (current <= observed)
                {
                    return;
                }
            }
            while (Interlocked.CompareExchange(ref maximumConcurrentRequests, current, observed) != observed);
        }
    }

    private sealed class TestTokenCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new("pipeline-test-token", DateTimeOffset.UtcNow.AddHours(1));

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(GetToken(requestContext, cancellationToken));
    }

    private sealed class UnexpectedAgentFactory : IAIAgentFactory
    {
        public Task<AIAgent> CreateAsync(string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException($"Skipped interactions must not invoke the {key} agent.");
    }

    private sealed class TestContactEnrichmentProcessor : IContactEnrichmentProcessor
    {
        public Task<ContactEnrichmentResult> EnrichAsync(ContactEnrichmentContext context, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new ContactEnrichmentResult(
                new ContactEnrichmentContactDetails(context.Contact.DisplayName, null, null, null, null),
                "Pipeline test enrichment.",
                [],
                []));
        }
    }

    private sealed class TestContactDeduplicationProcessor : IContactDeduplicationProcessor
    {
        public Task<ContactDeduplicationDecision> DeduplicateAsync(ContactDeduplicationContext context,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ContactDeduplicationDecision(ContactDeduplicationAction.Promote, null, "pipeline test"));
    }

    private sealed class TestContactAttributionProcessor : IContactAttributionProcessor
    {
        public Task<ContactAttributionDecision> AttributeAsync(ContactAttributionContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ContactAttributionDecision(null, null, "no candidate event"));
    }

    private sealed class TestContactRollupProcessor : IContactRollupProcessor
    {
        public Task<ContactRollupResult> RollupAsync(ContactRollupContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ContactRollupResult("Reviewed the interaction.", ContactRelationship.Unknown, RelationshipStrength.Weak, []));
    }
}
