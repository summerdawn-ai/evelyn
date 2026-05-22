using System.CommandLine;
using System.Net.Http.Headers;
using System.Text.Json;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

using Polly;

namespace Summerdawn.Evelyn.Downloader.LinkedIn;

internal static class Program
{
    private const string DefaultOutputRelativePath = ".\\export\\linkedin";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    /// <summary>
    /// Runs the download-linkedin CLI.
    /// </summary>
    public static async Task<int> Main(string[] args)
    {
        var connectionsOption = new Option<bool>("--connections")
        {
            Description = "Download LinkedIn connections (domain=CONNECTIONS).",
        };

        var messagesOption = new Option<bool>("--messages")
        {
            Description = "Download LinkedIn inbox messages (domain=INBOX).",
        };

        var outputOption = new Option<string>("--output")
        {
            Description = "Export root folder. Defaults to .\\export\\linkedin.",
            DefaultValueFactory = _ => DefaultOutputRelativePath,
        };

        var settingsOption = new Option<string[]>("--settings")
        {
            Description = "Path to one or more settings JSON files to load.",
            Arity = ArgumentArity.ZeroOrMore,
            AllowMultipleArgumentsPerToken = true,
        };

        var continueFromOption = new Option<string?>("--continue-from")
        {
            Description = "Path to a previous run folder that contains run.json.",
        };

        var rootCommand = new RootCommand("Download LinkedIn member snapshot pages into JSON files.")
        {
            connectionsOption,
            messagesOption,
            outputOption,
            settingsOption,
            continueFromOption,
        };

        rootCommand.SetAction(async parseResult =>
        {
            bool connections = parseResult.GetValue(connectionsOption);
            bool messages = parseResult.GetValue(messagesOption);
            string output = parseResult.GetValue(outputOption)!;
            string[] settingsFiles = parseResult.GetValue(settingsOption) ?? [];
            string? continueFrom = parseResult.GetValue(continueFromOption);

            await ExecuteAsync(connections, messages, output, settingsFiles, continueFrom, CancellationToken.None);
        });

        try
        {
            return await rootCommand.Parse(args).InvokeAsync();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static async Task ExecuteAsync(
        bool connections,
        bool messages,
        string output,
        string[] settingsFiles,
        string? continueFrom,
        CancellationToken cancellationToken)
    {
        bool isContinue = !string.IsNullOrWhiteSpace(continueFrom);
        int selectedResourceCount = (connections ? 1 : 0) + (messages ? 1 : 0);

        if (isContinue)
        {
            if (selectedResourceCount > 0)
            {
                throw new ArgumentException("Do not combine --continue-from with --connections or --messages.");
            }
        }
        else if (selectedResourceCount != 1)
        {
            throw new ArgumentException("Specify exactly one of --connections or --messages.");
        }

        var configuration = BuildConfiguration(settingsFiles);
        var linkedInSettings = GetLinkedInSettings(configuration);

        using var serviceProvider = BuildServiceProvider(linkedInSettings);
        var downloader = serviceProvider.GetRequiredService<LinkedInDownloader>();

        var run = isContinue
            ? await CreateResumedRunAsync(continueFrom!, cancellationToken)
            : CreateNewRun(output, GetSelectedResource(connections, messages), linkedInSettings);

        Console.WriteLine($"Run folder: {run.RunFolder}");
        Console.WriteLine($"Resource: {run.Resource} (domain={run.Domain})");
        Console.WriteLine($"User: {run.UserId}");

        await downloader.DownloadAsync(run, cancellationToken);
    }

    private static IConfiguration BuildConfiguration(string[] settingsFiles)
    {
        var configurationBuilder = new ConfigurationBuilder();

        foreach (string settingsFile in settingsFiles)
        {
            configurationBuilder.AddJsonFile(settingsFile, optional: false);
        }

        configurationBuilder.AddEnvironmentVariables();
        return configurationBuilder.Build();
    }

    private static LinkedInSettings GetLinkedInSettings(IConfiguration configuration)
    {
        var section = configuration.GetSection("LinkedIn");

        return new LinkedInSettings(
            UserId: section["UserId"] ??
                throw new InvalidOperationException("Missing required configuration value 'LinkedIn:UserId'."),
            AccessToken: section["AccessToken"] ??
                throw new InvalidOperationException("Missing required configuration value 'LinkedIn:AccessToken'."));
    }

    private static ServiceProvider BuildServiceProvider(LinkedInSettings linkedInSettings)
    {
        var services = new ServiceCollection();
        services.AddSingleton(linkedInSettings);

        services.AddHttpClient<LinkedInDownloader>(client =>
            {
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", linkedInSettings.AccessToken);
                client.DefaultRequestHeaders.Add("Linkedin-Version", "202312");
                client.DefaultRequestHeaders.Add("X-Restli-Protocol-Version", "2.0.0");
                client.DefaultRequestHeaders.Accept.Add(
                    new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddResilienceHandler("linkedin", static builder =>
            {
                builder.AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = 20,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = TimeSpan.FromSeconds(5),
                    MaxDelay = TimeSpan.FromMinutes(5),
                    ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                        .Handle<HttpRequestException>()
                        .HandleResult(static response =>
                            response.StatusCode == System.Net.HttpStatusCode.TooManyRequests ||
                            (int)response.StatusCode >= 500),
                    DelayGenerator = static args =>
                    {
                        if (args.Outcome.Result?.Headers.RetryAfter?.Delta is TimeSpan delta)
                        {
                            return new ValueTask<TimeSpan?>(delta > TimeSpan.Zero ? delta : TimeSpan.Zero);
                        }

                        if (args.Outcome.Result?.Headers.RetryAfter?.Date is DateTimeOffset date)
                        {
                            var delay = date - DateTimeOffset.UtcNow;
                            return new ValueTask<TimeSpan?>(delay > TimeSpan.Zero ? delay : TimeSpan.Zero);
                        }

                        return new ValueTask<TimeSpan?>((TimeSpan?)null);
                    },
                });
            });

        return services.BuildServiceProvider();
    }

    private static Run CreateNewRun(string output, ResourceDefinition resource, LinkedInSettings linkedInSettings)
    {
        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string outputRoot = Path.GetFullPath(output);
        string resourceRoot = Path.Combine(outputRoot, SanitizePathSegment(linkedInSettings.UserId), resource.ManifestName);
        string runFolder = Path.Combine(resourceRoot, runTimestamp);

        Directory.CreateDirectory(runFolder);

        return new Run
        {
            Status = "running",
            Resource = resource.ManifestName,
            Domain = resource.Domain,
            UserId = linkedInSettings.UserId,
            OutputRoot = outputRoot,
            ResourceRoot = resourceRoot,
            RunFolder = runFolder,
            NextStart = 0,
            LastCompletedPageNumber = 0,
            StartedAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = null,
            SourceRunFolder = null,
        };
    }

    private static async Task<Run> CreateResumedRunAsync(string continueFrom, CancellationToken cancellationToken)
    {
        string sourceRunFolder = Path.GetFullPath(continueFrom);
        string sourceRunJsonPath = Path.Combine(sourceRunFolder, "run.json");

        if (!File.Exists(sourceRunJsonPath))
        {
            throw new FileNotFoundException($"Could not find run.json in '{sourceRunFolder}'.", sourceRunJsonPath);
        }

        string json = await File.ReadAllTextAsync(sourceRunJsonPath, cancellationToken);
        var sourceRun = JsonSerializer.Deserialize<Run>(json, JsonOptions)
                        ?? throw new InvalidOperationException($"Failed to deserialize '{sourceRunJsonPath}'.");

        if (!sourceRun.NextStart.HasValue)
        {
            throw new InvalidOperationException("The specified run is already complete (no nextStart to continue from).");
        }

        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string runFolder = Path.Combine(sourceRun.ResourceRoot, runTimestamp);
        Directory.CreateDirectory(runFolder);

        return new Run
        {
            Status = "running",
            Resource = sourceRun.Resource,
            Domain = sourceRun.Domain,
            UserId = sourceRun.UserId,
            OutputRoot = sourceRun.OutputRoot,
            ResourceRoot = sourceRun.ResourceRoot,
            RunFolder = runFolder,
            NextStart = sourceRun.NextStart,
            LastCompletedPageNumber = sourceRun.LastCompletedPageNumber,
            StartedAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = null,
            SourceRunFolder = sourceRunFolder,
        };
    }

    private static ResourceDefinition GetSelectedResource(bool connections, bool messages)
    {
        return (connections, messages) switch
        {
            (true, false) => new ResourceDefinition("Connections", "CONNECTIONS"),
            (false, true) => new ResourceDefinition("Inbox", "INBOX"),
            _ => throw new ArgumentException("Specify exactly one of --connections or --messages."),
        };
    }

    private static string SanitizePathSegment(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        var sb = new System.Text.StringBuilder(value.Length);

        foreach (char c in value)
        {
            sb.Append(invalid.Contains(c) ? '_' : c);
        }

        return sb.ToString();
    }

    private sealed record ResourceDefinition(string ManifestName, string Domain);

    private sealed record LinkedInSettings(string UserId, string AccessToken);
}
