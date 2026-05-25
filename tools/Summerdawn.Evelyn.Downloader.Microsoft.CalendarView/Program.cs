using System.CommandLine;
using System.Text;
using System.Text.Json;

using Azure.Core;
using Azure.Identity;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

using Polly;

namespace Summerdawn.Evelyn.Downloader.Microsoft.CalendarView;

internal static class Program
{
    private const string DefaultOutputRelativePath = ".\\export\\graph-calendarview";
    private const int DefaultPageSize = 200;
    private const string CalendarViewSelect = "id,changeKey,seriesMasterId,type,subject,bodyPreview,body,importance,sensitivity,organizer,attendees,start,end,location,locations,isAllDay,isCancelled,showAs,webLink,categories,iCalUId";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    /// <summary>
    /// Runs the download-microsoft-calendarview CLI.
    /// </summary>
    public static async Task<int> Main(string[] args)
    {
        Option<DateTimeOffset> startOption = new("--start")
        {
            Description = "Inclusive calendarView start timestamp in ISO 8601 format.",
            Required = true,
        };

        Option<DateTimeOffset> endOption = new("--end")
        {
            Description = "Exclusive calendarView end timestamp in ISO 8601 format.",
            Required = true,
        };

        var selectOption = new Option<string?>("--select")
        {
            Description = "Optional $select override. The default omits createdDateTime and lastModifiedDateTime because calendarView does not support selecting them.",
        };

        var outputOption = new Option<string>("--output")
        {
            Description = "Export root folder. Defaults to .\\export\\graph-calendarview.",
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

        RootCommand rootCommand = new("Download Microsoft Graph calendarView pages into JSON files.")
        {
            startOption,
            endOption,
            selectOption,
            outputOption,
            settingsOption,
            continueFromOption,
        };

        rootCommand.SetAction(async parseResult =>
        {
            var start = parseResult.GetValue(startOption);
            var end = parseResult.GetValue(endOption);
            string? select = parseResult.GetValue(selectOption);
            string output = parseResult.GetValue(outputOption)!;
            string[] settingsFiles = parseResult.GetValue(settingsOption) ?? [];
            string? continueFrom = parseResult.GetValue(continueFromOption);

            await ExecuteAsync(start, end, select, output, settingsFiles, continueFrom, CancellationToken.None);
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
        DateTimeOffset start,
        DateTimeOffset end,
        string? select,
        string output,
        string[] settingsFiles,
        string? continueFrom,
        CancellationToken cancellationToken)
    {
        if (end <= start)
        {
            throw new ArgumentException("--end must be later than --start.");
        }

        bool isContinue = !string.IsNullOrWhiteSpace(continueFrom);

        if (isContinue && !string.IsNullOrWhiteSpace(select))
        {
            throw new ArgumentException("Do not combine --continue-from with --select.");
        }

        var configuration = BuildConfiguration(settingsFiles);
        var microsoftSettings = GetMicrosoftSettings(configuration);

        using var serviceProvider = BuildServiceProvider(microsoftSettings);
        var downloader = serviceProvider.GetRequiredService<MicrosoftDownloader>();

        var run = isContinue
            ? await CreateResumedRunAsync(continueFrom!, cancellationToken)
            : CreateNewRun(output, microsoftSettings, start, end, select);

        Console.WriteLine($"Run folder: {run.RunFolder}");
        Console.WriteLine($"Resource: {run.Resource}");
        Console.WriteLine($"User: {run.UserId}");
        Console.WriteLine($"Window: {run.StartDateTime} -> {run.EndDateTime}");

        await downloader.DownloadAsync(run, cancellationToken);
    }

    private static IConfiguration BuildConfiguration(string[] settingsFiles)
    {
        ConfigurationBuilder configurationBuilder = new();
        AddJsonFiles(configurationBuilder, settingsFiles);
        configurationBuilder.AddEnvironmentVariables();
        return configurationBuilder.Build();
    }

    private static void AddJsonFiles(IConfigurationBuilder configurationBuilder, string[] paths)
    {
        foreach (string settingsFile in paths)
        {
            configurationBuilder.AddJsonFile(settingsFile, optional: false);
        }
    }

    private static MicrosoftSettings GetMicrosoftSettings(IConfiguration configuration)
    {
        var section = configuration.GetSection("Microsoft");

        return new MicrosoftSettings(
            TenantId: GetRequiredSetting(section, "TenantId"),
            UserId: GetRequiredSetting(section, "UserId"),
            ClientId: GetRequiredSetting(section, "ClientId"),
            ClientSecret: GetRequiredSetting(section, "ClientSecret"));
    }

    private static string GetRequiredSetting(IConfiguration configuration, string key)
    {
        return configuration[key] ??
               throw new InvalidOperationException($"Missing required configuration value 'Microsoft:{key}'.");
    }

    private static ServiceProvider BuildServiceProvider(MicrosoftSettings microsoftSettings)
    {
        ServiceCollection services = new();
        services.AddSingleton(microsoftSettings);
        services.AddSingleton<TokenCredential>(_ => new ClientSecretCredential(
            microsoftSettings.TenantId,
            microsoftSettings.ClientId,
            microsoftSettings.ClientSecret));
        services.AddTransient<GraphAuthenticationHandler>();

        services.AddHttpClient<MicrosoftDownloader>(client =>
            {
                client.DefaultRequestHeaders.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddHttpMessageHandler<GraphAuthenticationHandler>()
            .AddResilienceHandler("graph", static builder =>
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
                        if (args.Outcome.Result?.Headers.RetryAfter?.Delta is TimeSpan retryAfterDelta)
                        {
                            return new ValueTask<TimeSpan?>(retryAfterDelta > TimeSpan.Zero ? retryAfterDelta : TimeSpan.Zero);
                        }

                        if (args.Outcome.Result?.Headers.RetryAfter?.Date is DateTimeOffset retryAfterDate)
                        {
                            var delay = retryAfterDate - DateTimeOffset.UtcNow;
                            return new ValueTask<TimeSpan?>(delay > TimeSpan.Zero ? delay : TimeSpan.Zero);
                        }

                        return new ValueTask<TimeSpan?>((TimeSpan?)null);
                    },
                });
            });

        return services.BuildServiceProvider();
    }

    private static Run CreateNewRun(
        string output,
        MicrosoftSettings microsoftSettings,
        DateTimeOffset start,
        DateTimeOffset end,
        string? select)
    {
        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string outputRoot = Path.GetFullPath(output);
        string resourceRoot = Path.Combine(outputRoot, SanitizePathSegment(microsoftSettings.UserId), "calendar");
        string runFolder = Path.Combine(resourceRoot, runTimestamp);
        string actualSelect = string.IsNullOrWhiteSpace(select) ? CalendarViewSelect : select;
        string startIso = start.ToUniversalTime().ToString("O");
        string endIso = end.ToUniversalTime().ToString("O");

        Directory.CreateDirectory(runFolder);

        return new Run
        {
            Status = "running",
            Resource = "calendar",
            EndpointSegment = "calendar/calendarView",
            UserId = microsoftSettings.UserId,
            TenantId = microsoftSettings.TenantId,
            OutputRoot = outputRoot,
            ResourceRoot = resourceRoot,
            RunFolder = runFolder,
            StartDateTime = startIso,
            EndDateTime = endIso,
            Select = actualSelect,
            NextLink = BuildInitialUrl(microsoftSettings.UserId, startIso, endIso, actualSelect, DefaultPageSize),
            LastCompletedPageNumber = 0,
            StartedAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = null,
            SourceRunFolder = null,
            PageSize = DefaultPageSize,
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

        if (string.IsNullOrWhiteSpace(sourceRun.NextLink))
        {
            throw new InvalidOperationException("The specified run has no nextLink to continue from.");
        }

        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string runFolder = Path.Combine(sourceRun.ResourceRoot, runTimestamp);
        Directory.CreateDirectory(runFolder);

        return new Run
        {
            Status = "running",
            Resource = sourceRun.Resource,
            EndpointSegment = sourceRun.EndpointSegment,
            UserId = sourceRun.UserId,
            TenantId = sourceRun.TenantId,
            OutputRoot = sourceRun.OutputRoot,
            ResourceRoot = sourceRun.ResourceRoot,
            RunFolder = runFolder,
            StartDateTime = sourceRun.StartDateTime,
            EndDateTime = sourceRun.EndDateTime,
            Select = sourceRun.Select,
            NextLink = sourceRun.NextLink,
            LastCompletedPageNumber = sourceRun.LastCompletedPageNumber,
            StartedAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = null,
            SourceRunFolder = sourceRunFolder,
            PageSize = sourceRun.PageSize,
        };
    }

    private static string BuildInitialUrl(string userId, string startDateTime, string endDateTime, string select, int pageSize)
    {
        StringBuilder queryBuilder = new();
        queryBuilder.Append($"startDateTime={Uri.EscapeDataString(startDateTime)}");
        queryBuilder.Append($"&endDateTime={Uri.EscapeDataString(endDateTime)}");
        queryBuilder.Append($"&$select={Uri.EscapeDataString(select)}");
        queryBuilder.Append($"&$top={pageSize}");
        return $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(userId)}/calendar/calendarView?{queryBuilder}";
    }

    private static string SanitizePathSegment(string value)
    {
        char[] invalidCharacters = Path.GetInvalidFileNameChars();
        StringBuilder builder = new(value.Length);

        foreach (char character in value)
        {
            builder.Append(invalidCharacters.Contains(character) ? '_' : character);
        }

        return builder.ToString();
    }

    private sealed record MicrosoftSettings(string TenantId, string UserId, string ClientId, string ClientSecret);
}
