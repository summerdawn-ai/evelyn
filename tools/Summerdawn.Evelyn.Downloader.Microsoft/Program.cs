using System.CommandLine;
using System.Text;
using System.Text.Json;

using Azure.Core;
using Azure.Identity;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

using Polly;

namespace Summerdawn.Evelyn.Downloader.Microsoft;

internal static class Program
{
    private const string DefaultOutputRelativePath = ".\\export\\graph";
    private const int DefaultPageSize = 200;

    private static readonly ResourceDefinition EmailResource = new(
        ManifestName: "email",
        EndpointSegment: "messages",
        DefaultSelect: "id,conversationId,conversationIndex,internetMessageId,subject,from,sender,toRecipients,ccRecipients,bccRecipients,body,bodyPreview,sentDateTime,receivedDateTime,createdDateTime,lastModifiedDateTime,parentFolderId,hasAttachments,isRead,webLink");

    private static readonly ResourceDefinition ContactsResource = new(
        ManifestName: "contacts",
        EndpointSegment: "contacts",
        DefaultSelect: "id,displayName,givenName,surname,companyName,jobTitle,emailAddresses,businessPhones,homePhones,mobilePhone,categories,personalNotes,createdDateTime,lastModifiedDateTime,parentFolderId");

    private static readonly ResourceDefinition CalendarResource = new(
        ManifestName: "calendar",
        EndpointSegment: "calendar/calendarView",
        DefaultSelect: "id,changeKey,seriesMasterId,type,subject,bodyPreview,body,importance,sensitivity,organizer,attendees,start,end,location,locations,isAllDay,isCancelled,showAs,webLink,createdDateTime,lastModifiedDateTime,categories,iCalUId");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    /// <summary>
    /// Runs the download-microsoft CLI.
    /// </summary>
    public static async Task<int> Main(string[] args)
    {
        var emailOption = new Option<bool>("--email")
        {
            Description = "Download email messages from Microsoft Graph.",
        };

        var contactsOption = new Option<bool>("--contacts")
        {
            Description = "Download contacts from Microsoft Graph.",
        };

        var calendarOption = new Option<bool>("--calendar")
        {
            Description = "Download calendar events from Microsoft Graph calendarView.",
        };

        var startOption = new Option<DateTimeOffset?>("--start")
        {
            Description = "Inclusive calendarView start timestamp in ISO 8601 format. Required with --calendar.",
        };

        var endOption = new Option<DateTimeOffset?>("--end")
        {
            Description = "Exclusive calendarView end timestamp in ISO 8601 format. Required with --calendar.",
        };

        var filterOption = new Option<string?>("--filter")
        {
            Description = "Optional OData filter expression.",
        };

        var selectOption = new Option<string?>("--select")
        {
            Description = "Optional $select override. Defaults are resource-specific.",
        };

        var outputOption = new Option<string>("--output")
        {
            Description = "Export root folder. Defaults to .\\export\\graph.",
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

        var rootCommand = new RootCommand("Download Microsoft Graph pages into JSON files.")
        {
            emailOption,
            contactsOption,
            calendarOption,
            startOption,
            endOption,
            filterOption,
            selectOption,
            outputOption,
            settingsOption,
            continueFromOption,
        };

        rootCommand.SetAction(async parseResult =>
        {
            bool email = parseResult.GetValue(emailOption);
            bool contacts = parseResult.GetValue(contactsOption);
            bool calendar = parseResult.GetValue(calendarOption);
            var start = parseResult.GetValue(startOption);
            var end = parseResult.GetValue(endOption);
            string? filter = parseResult.GetValue(filterOption);
            string? select = parseResult.GetValue(selectOption);
            string output = parseResult.GetValue(outputOption)!;
            string[] settingsFiles = parseResult.GetValue(settingsOption) ?? [];
            string? continueFrom = parseResult.GetValue(continueFromOption);

            await ExecuteAsync(email, contacts, calendar, start, end, filter, select, output, settingsFiles, continueFrom, CancellationToken.None);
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
        bool email,
        bool contacts,
        bool calendar,
        DateTimeOffset? start,
        DateTimeOffset? end,
        string? filter,
        string? select,
        string output,
        string[] settingsFiles,
        string? continueFrom,
        CancellationToken cancellationToken)
    {
        bool isContinue = !string.IsNullOrWhiteSpace(continueFrom);
        int selectedResourceCount = (email ? 1 : 0) + (contacts ? 1 : 0) + (calendar ? 1 : 0);

        if (isContinue)
        {
            if (selectedResourceCount > 0)
            {
                throw new ArgumentException("Do not combine --continue-from with --email, --contacts, or --calendar.");
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                throw new ArgumentException("Do not combine --continue-from with --filter.");
            }

            if (!string.IsNullOrWhiteSpace(select))
            {
                throw new ArgumentException("Do not combine --continue-from with --select.");
            }

            if (start is not null || end is not null)
            {
                throw new ArgumentException("Do not combine --continue-from with --start or --end.");
            }
        }
        else if (selectedResourceCount != 1)
        {
            throw new ArgumentException("Specify exactly one of --email, --contacts, or --calendar.");
        }

        if (calendar)
        {
            if (start is null || end is null)
            {
                throw new ArgumentException("Specify both --start and --end with --calendar.");
            }

            if (end <= start)
            {
                throw new ArgumentException("--end must be later than --start.");
            }
        }
        else if (start is not null || end is not null)
        {
            throw new ArgumentException("--start and --end are only supported with --calendar.");
        }

        var configuration = BuildConfiguration(settingsFiles);
        var microsoftSettings = GetMicrosoftSettings(configuration);

        using var serviceProvider = BuildServiceProvider(microsoftSettings);
        var downloader = serviceProvider.GetRequiredService<MicrosoftDownloader>();

        var run = isContinue
            ? await CreateResumedRunAsync(continueFrom!, cancellationToken)
            : CreateNewRun(output, GetSelectedResource(email, contacts, calendar), microsoftSettings, start, end, filter, select);

        Console.WriteLine($"Run folder: {run.RunFolder}");
        Console.WriteLine($"Resource: {run.Resource}");
        Console.WriteLine($"User: {run.UserId}");

        if (!string.IsNullOrWhiteSpace(run.StartDateTime) && !string.IsNullOrWhiteSpace(run.EndDateTime))
        {
            Console.WriteLine($"Window: {run.StartDateTime} -> {run.EndDateTime}");
        }

        await downloader.DownloadAsync(run, cancellationToken);
    }

    private static IConfiguration BuildConfiguration(string[] settingsFiles)
    {
        var configurationBuilder = new ConfigurationBuilder();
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
        var services = new ServiceCollection();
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
        ResourceDefinition resource,
        MicrosoftSettings microsoftSettings,
        DateTimeOffset? start,
        DateTimeOffset? end,
        string? filter,
        string? select)
    {
        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string outputRoot = Path.GetFullPath(output);
        string resourceRoot = Path.Combine(outputRoot, SanitizePathSegment(microsoftSettings.UserId), resource.ManifestName);
        string runFolder = Path.Combine(resourceRoot, runTimestamp);
        string actualSelect = string.IsNullOrWhiteSpace(select) ? resource.DefaultSelect : select;
        string? startIso = start?.ToUniversalTime().ToString("O");
        string? endIso = end?.ToUniversalTime().ToString("O");

        Directory.CreateDirectory(runFolder);

        return new Run
        {
            Status = "running",
            Resource = resource.ManifestName,
            EndpointSegment = resource.EndpointSegment,
            UserId = microsoftSettings.UserId,
            TenantId = microsoftSettings.TenantId,
            OutputRoot = outputRoot,
            ResourceRoot = resourceRoot,
            RunFolder = runFolder,
            Filter = NormalizeOptional(filter),
            StartDateTime = startIso,
            EndDateTime = endIso,
            Select = actualSelect,
            NextLink = BuildInitialUrl(microsoftSettings.UserId, resource, actualSelect, filter, startIso, endIso, DefaultPageSize),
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
            Filter = sourceRun.Filter,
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

    private static ResourceDefinition GetSelectedResource(bool email, bool contacts, bool calendar)
    {
        return (email, contacts, calendar) switch
        {
            (true, false, false) => EmailResource,
            (false, true, false) => ContactsResource,
            (false, false, true) => CalendarResource,
            _ => throw new ArgumentException("Specify exactly one of --email, --contacts, or --calendar."),
        };
    }

    private static string BuildInitialUrl(
        string userId,
        ResourceDefinition resource,
        string select,
        string? filter,
        string? startDateTime,
        string? endDateTime,
        int pageSize)
    {
        if (resource.ManifestName == "calendar")
        {
            if (string.IsNullOrWhiteSpace(startDateTime) || string.IsNullOrWhiteSpace(endDateTime))
            {
                throw new InvalidOperationException("Calendar exports require both start and end timestamps.");
            }

            StringBuilder queryBuilder = new();
            queryBuilder.Append($"startDateTime={Uri.EscapeDataString(startDateTime)}");
            queryBuilder.Append($"&endDateTime={Uri.EscapeDataString(endDateTime)}");
            queryBuilder.Append($"&$select={Uri.EscapeDataString(select)}");
            queryBuilder.Append($"&$top={pageSize}");
            if (!string.IsNullOrWhiteSpace(filter))
            {
                queryBuilder.Append($"&$filter={Uri.EscapeDataString(filter)}");
            }
            return $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(userId)}/{resource.EndpointSegment}?{queryBuilder}";
        }

        var queryParts = new List<string>
        {
            $"$select={Uri.EscapeDataString(select)}",
            $"$top={pageSize}",
        };

        if (!string.IsNullOrWhiteSpace(filter))
        {
            queryParts.Add($"$filter={Uri.EscapeDataString(filter)}");
        }

        string query = string.Join("&", queryParts);
        return $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(userId)}/{resource.EndpointSegment}?{query}";
    }

    private static string SanitizePathSegment(string value)
    {
        char[] invalidCharacters = Path.GetInvalidFileNameChars();
        var builder = new System.Text.StringBuilder(value.Length);

        foreach (char character in value)
        {
            builder.Append(invalidCharacters.Contains(character) ? '_' : character);
        }

        return builder.ToString();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private sealed record ResourceDefinition(string ManifestName, string EndpointSegment, string DefaultSelect);

    private sealed record MicrosoftSettings(string TenantId, string UserId, string ClientId, string ClientSecret);
}
