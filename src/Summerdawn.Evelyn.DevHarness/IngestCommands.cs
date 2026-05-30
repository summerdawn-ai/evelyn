using System.CommandLine;
using System.Net.Http.Headers;
using System.Text.Json;

using Azure.Core;
using Azure.Identity;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

using Polly;

using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Ingest;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Builds the four ingest subcommands for the dev harness.
/// </summary>
internal static class IngestCommands
{
    private static readonly string DefaultLocalAppData =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Summerdawn.ai", "Evelyn");

    // ─── download-linkedin ─────────────────────────────────────────────────────

    /// <summary>
    /// Builds the <c>download-linkedin</c> command.
    /// </summary>
    public static Command BuildDownloadLinkedIn(Option<string[]> settingsOption)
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
            DefaultValueFactory = _ => ".\\export\\linkedin",
        };

        var continueFromOption = new Option<string?>("--continue-from")
        {
            Description = "Path to a previous run folder that contains run.json.",
        };

        var command = new Command(
            "download-linkedin",
            "Download LinkedIn member snapshot pages into JSON files.")
        {
            connectionsOption,
            messagesOption,
            outputOption,
            continueFromOption,
        };

        command.SetAction(async (parseResult, ct) =>
        {
            bool connections = parseResult.GetValue(connectionsOption);
            bool messages = parseResult.GetValue(messagesOption);
            string output = parseResult.GetValue(outputOption)!;
            string[] settingsFiles = parseResult.GetValue(settingsOption) ?? [];
            string? continueFrom = parseResult.GetValue(continueFromOption);

            await ExecuteDownloadLinkedInAsync(connections, messages, output, settingsFiles, continueFrom, ct);
        });

        return command;
    }

    private static async Task ExecuteDownloadLinkedInAsync(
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

        using var serviceProvider = BuildLinkedInServiceProvider(linkedInSettings);
        var downloader = serviceProvider.GetRequiredService<LinkedInDownloader>();

        var run = isContinue
            ? await CreateResumedLinkedInRunAsync(continueFrom!, cancellationToken)
            : CreateNewLinkedInRun(output, GetLinkedInResource(connections, messages), linkedInSettings);

        Console.WriteLine($"Run folder: {run.RunFolder}");
        Console.WriteLine($"Resource: {run.Resource} (domain={run.Domain})");
        Console.WriteLine($"User: {run.UserId}");

        await downloader.DownloadAsync(run, cancellationToken);
    }

    private static LinkedInRun CreateNewLinkedInRun(
        string output,
        LinkedInResourceDefinition resource,
        LinkedInSettings settings)
    {
        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string outputRoot = Path.GetFullPath(output);
        string resourceRoot = Path.Combine(outputRoot, SanitizePathSegment(settings.UserId), resource.ManifestName);
        string runFolder = Path.Combine(resourceRoot, runTimestamp);

        Directory.CreateDirectory(runFolder);

        return new LinkedInRun
        {
            Status = "running",
            Resource = resource.ManifestName,
            Domain = resource.Domain,
            UserId = settings.UserId,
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

    private static async Task<LinkedInRun> CreateResumedLinkedInRunAsync(
        string continueFrom,
        CancellationToken cancellationToken)
    {
        string sourceRunFolder = Path.GetFullPath(continueFrom);
        string sourceRunJsonPath = Path.Combine(sourceRunFolder, "run.json");

        if (!File.Exists(sourceRunJsonPath))
        {
            throw new FileNotFoundException(
                $"Could not find run.json in '{sourceRunFolder}'.", sourceRunJsonPath);
        }

        string json = await File.ReadAllTextAsync(sourceRunJsonPath, cancellationToken);
        var sourceRun = JsonSerializer.Deserialize<LinkedInRun>(json, CamelCaseJsonOptions)
                        ?? throw new InvalidOperationException($"Failed to deserialize '{sourceRunJsonPath}'.");

        if (!sourceRun.NextStart.HasValue)
        {
            throw new InvalidOperationException(
                "The specified run is already complete (no nextStart to continue from).");
        }

        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string runFolder = Path.Combine(sourceRun.ResourceRoot, runTimestamp);
        Directory.CreateDirectory(runFolder);

        return new LinkedInRun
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

    private static LinkedInResourceDefinition GetLinkedInResource(bool connections, bool messages)
    {
        return (connections, messages) switch
        {
            (true, false) => new LinkedInResourceDefinition("Connections", "CONNECTIONS"),
            (false, true) => new LinkedInResourceDefinition("Inbox", "INBOX"),
            _ => throw new ArgumentException("Specify exactly one of --connections or --messages."),
        };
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

    private static ServiceProvider BuildLinkedInServiceProvider(LinkedInSettings settings)
    {
        var services = new ServiceCollection();
        services.AddSingleton(settings);

        services.AddHttpClient<LinkedInDownloader>(client =>
            {
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", settings.AccessToken);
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

    // ─── download-microsoft ────────────────────────────────────────────────────

    /// <summary>
    /// Builds the <c>download-microsoft</c> command.
    /// </summary>
    public static Command BuildDownloadMicrosoft(Option<string[]> settingsOption)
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
            DefaultValueFactory = _ => ".\\export\\graph",
        };

        var continueFromOption = new Option<string?>("--continue-from")
        {
            Description = "Path to a previous run folder that contains run.json.",
        };

        var command = new Command(
            "download-microsoft",
            "Download Microsoft Graph pages into JSON files.")
        {
            emailOption,
            contactsOption,
            calendarOption,
            startOption,
            endOption,
            filterOption,
            selectOption,
            outputOption,
            continueFromOption,
        };

        command.SetAction(async (parseResult, ct) =>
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

            await ExecuteDownloadMicrosoftAsync(
                email, contacts, calendar, start, end, filter, select,
                output, settingsFiles, continueFrom, ct);
        });

        return command;
    }

    private static async Task ExecuteDownloadMicrosoftAsync(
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
                throw new ArgumentException(
                    "Do not combine --continue-from with --email, --contacts, or --calendar.");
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

        using var serviceProvider = BuildMicrosoftServiceProvider(microsoftSettings);
        var downloader = serviceProvider.GetRequiredService<MicrosoftDownloader>();

        var run = isContinue
            ? await CreateResumedMicrosoftRunAsync(continueFrom!, cancellationToken)
            : CreateNewMicrosoftRun(
                output,
                GetMicrosoftResource(email, contacts, calendar),
                microsoftSettings, start, end, filter, select);

        Console.WriteLine($"Run folder: {run.RunFolder}");
        Console.WriteLine($"Resource: {run.Resource}");
        Console.WriteLine($"User: {run.UserId}");

        if (!string.IsNullOrWhiteSpace(run.StartDateTime) && !string.IsNullOrWhiteSpace(run.EndDateTime))
        {
            Console.WriteLine($"Window: {run.StartDateTime} -> {run.EndDateTime}");
        }

        await downloader.DownloadAsync(run, cancellationToken);
    }

    private static MicrosoftRun CreateNewMicrosoftRun(
        string output,
        MicrosoftResourceDefinition resource,
        MicrosoftSettings settings,
        DateTimeOffset? start,
        DateTimeOffset? end,
        string? filter,
        string? select)
    {
        const int defaultPageSize = 200;

        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string outputRoot = Path.GetFullPath(output);
        string resourceRoot = Path.Combine(outputRoot, SanitizePathSegment(settings.UserId), resource.ManifestName);
        string runFolder = Path.Combine(resourceRoot, runTimestamp);
        string actualSelect = string.IsNullOrWhiteSpace(select) ? resource.DefaultSelect : select;
        string? startIso = start?.ToUniversalTime().ToString("O");
        string? endIso = end?.ToUniversalTime().ToString("O");

        Directory.CreateDirectory(runFolder);

        return new MicrosoftRun
        {
            Status = "running",
            Resource = resource.ManifestName,
            EndpointSegment = resource.EndpointSegment,
            UserId = settings.UserId,
            TenantId = settings.TenantId,
            OutputRoot = outputRoot,
            ResourceRoot = resourceRoot,
            RunFolder = runFolder,
            Filter = NormalizeOptional(filter),
            StartDateTime = startIso,
            EndDateTime = endIso,
            Select = actualSelect,
            NextLink = BuildInitialMicrosoftUrl(
                settings.UserId, resource, actualSelect, filter, startIso, endIso, defaultPageSize),
            LastCompletedPageNumber = 0,
            StartedAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = null,
            SourceRunFolder = null,
            PageSize = defaultPageSize,
        };
    }

    private static async Task<MicrosoftRun> CreateResumedMicrosoftRunAsync(
        string continueFrom,
        CancellationToken cancellationToken)
    {
        string sourceRunFolder = Path.GetFullPath(continueFrom);
        string sourceRunJsonPath = Path.Combine(sourceRunFolder, "run.json");

        if (!File.Exists(sourceRunJsonPath))
        {
            throw new FileNotFoundException(
                $"Could not find run.json in '{sourceRunFolder}'.", sourceRunJsonPath);
        }

        string json = await File.ReadAllTextAsync(sourceRunJsonPath, cancellationToken);
        var sourceRun = JsonSerializer.Deserialize<MicrosoftRun>(json, CamelCaseJsonOptions)
                        ?? throw new InvalidOperationException($"Failed to deserialize '{sourceRunJsonPath}'.");

        if (string.IsNullOrWhiteSpace(sourceRun.NextLink))
        {
            throw new InvalidOperationException("The specified run has no nextLink to continue from.");
        }

        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string runFolder = Path.Combine(sourceRun.ResourceRoot, runTimestamp);
        Directory.CreateDirectory(runFolder);

        return new MicrosoftRun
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

    private static MicrosoftResourceDefinition GetMicrosoftResource(bool email, bool contacts, bool calendar)
    {
        const string defaultEmailSelect =
            "id,conversationId,conversationIndex,internetMessageId,subject,from,sender," +
            "toRecipients,ccRecipients,bccRecipients,body,bodyPreview,sentDateTime," +
            "receivedDateTime,createdDateTime,lastModifiedDateTime,parentFolderId," +
            "hasAttachments,isRead,webLink";

        const string defaultContactsSelect =
            "id,displayName,givenName,surname,companyName,jobTitle,emailAddresses," +
            "businessPhones,homePhones,mobilePhone,categories,personalNotes," +
            "createdDateTime,lastModifiedDateTime,parentFolderId";

        const string defaultCalendarSelect =
            "id,changeKey,seriesMasterId,type,subject,bodyPreview,body,importance," +
            "sensitivity,organizer,attendees,start,end,location,locations,isAllDay," +
            "isCancelled,showAs,webLink,createdDateTime,lastModifiedDateTime,categories,iCalUId";

        return (email, contacts, calendar) switch
        {
            (true, false, false) => new MicrosoftResourceDefinition("email", "messages", defaultEmailSelect),
            (false, true, false) => new MicrosoftResourceDefinition("contacts", "contacts", defaultContactsSelect),
            (false, false, true) => new MicrosoftResourceDefinition(
                "calendar", "calendar/calendarView", defaultCalendarSelect),
            _ => throw new ArgumentException("Specify exactly one of --email, --contacts, or --calendar."),
        };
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

    private static string GetRequiredSetting(IConfiguration section, string key)
    {
        return section[key] ??
               throw new InvalidOperationException($"Missing required configuration value 'Microsoft:{key}'.");
    }

    private static ServiceProvider BuildMicrosoftServiceProvider(MicrosoftSettings settings)
    {
        var services = new ServiceCollection();
        services.AddSingleton(settings);
        services.AddSingleton<TokenCredential>(_ => new ClientSecretCredential(
            settings.TenantId, settings.ClientId, settings.ClientSecret));
        services.AddTransient<GraphAuthenticationHandler>();

        services.AddHttpClient<MicrosoftDownloader>(client =>
            {
                client.DefaultRequestHeaders.Accept.Add(
                    new MediaTypeWithQualityHeaderValue("application/json"));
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
                            return new ValueTask<TimeSpan?>(
                                retryAfterDelta > TimeSpan.Zero ? retryAfterDelta : TimeSpan.Zero);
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

    private static string BuildInitialMicrosoftUrl(
        string userId,
        MicrosoftResourceDefinition resource,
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

            var queryBuilder = new System.Text.StringBuilder();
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

    // ─── import-linkedin ───────────────────────────────────────────────────────

    /// <summary>
    /// Builds the <c>import-linkedin</c> command.
    /// </summary>
    public static Command BuildImportLinkedIn()
    {
        var (exportDirOption, dbPathOption) = BuildImportOptions();

        var command = new Command(
            "import-linkedin",
            "Import LinkedIn export data into the Evelyn SQLite database.")
        {
            exportDirOption,
            dbPathOption,
        };

        command.SetAction(async (parseResult, ct) =>
        {
            var exportDir = parseResult.GetValue(exportDirOption)!;
            string dbPath = parseResult.GetValue(dbPathOption)!;

            await ExecuteImportAsync(dbPath, exportDir.FullName, static (orchestrator, ct) =>
                orchestrator.RunLinkedInAsync(ct), ct);
        });

        return command;
    }

    // ─── import-microsoft ──────────────────────────────────────────────────────

    /// <summary>
    /// Builds the <c>import-microsoft</c> command.
    /// </summary>
    public static Command BuildImportMicrosoft()
    {
        var (exportDirOption, dbPathOption) = BuildImportOptions();

        var command = new Command(
            "import-microsoft",
            "Import Microsoft export data into the Evelyn SQLite database.")
        {
            exportDirOption,
            dbPathOption,
        };

        command.SetAction(async (parseResult, ct) =>
        {
            var exportDir = parseResult.GetValue(exportDirOption)!;
            string dbPath = parseResult.GetValue(dbPathOption)!;

            await ExecuteImportAsync(dbPath, exportDir.FullName, static (orchestrator, ct) =>
                orchestrator.RunMicrosoftAsync(ct), ct);
        });

        return command;
    }

    private static (Option<DirectoryInfo> exportDirOption, Option<string> dbPathOption) BuildImportOptions()
    {
        var exportDirOption = new Option<DirectoryInfo>("--export-dir")
        {
            Description = "Root export directory (default: %LOCALAPPDATA%\\Summerdawn.ai\\Evelyn\\Export).",
            DefaultValueFactory = _ => new DirectoryInfo(Path.Combine(DefaultLocalAppData, "Export")),
        };

        var dbPathOption = new Option<string>("--db-path")
        {
            Description = "Path to the SQLite database file (default: %LOCALAPPDATA%\\Summerdawn.ai\\Evelyn\\evelyn.db).",
            DefaultValueFactory = _ => Path.Combine(DefaultLocalAppData, "evelyn.db"),
        };

        return (exportDirOption, dbPathOption);
    }

    private static async Task ExecuteImportAsync(
        string dbPath,
        string exportDir,
        Func<ImportOrchestrator, CancellationToken, Task> importAction,
        CancellationToken ct)
    {
        Console.WriteLine($"Database : {dbPath}");
        Console.WriteLine($"Export   : {exportDir}");
        Console.WriteLine();

        var database = new EvelynDatabase(dbPath);
        Console.Write("Initializing schema... ");
        await database.InitializeAsync(ct);
        Console.WriteLine("done.\n");

        await importAction(new ImportOrchestrator(database, exportDir), ct);
    }

    // ─── Shared helpers ────────────────────────────────────────────────────────

    private static readonly JsonSerializerOptions CamelCaseJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static IConfiguration BuildConfiguration(string[] settingsFiles)
    {
        var builder = new ConfigurationBuilder();

        foreach (string file in settingsFiles)
        {
            builder.AddJsonFile(file, optional: false);
        }

        builder.AddEnvironmentVariables();
        return builder.Build();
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

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    // ─── Private records ───────────────────────────────────────────────────────

    private sealed record LinkedInSettings(string UserId, string AccessToken);

    private sealed record LinkedInResourceDefinition(string ManifestName, string Domain);

    private sealed record MicrosoftSettings(
        string TenantId, string UserId, string ClientId, string ClientSecret);

    private sealed record MicrosoftResourceDefinition(
        string ManifestName, string EndpointSegment, string DefaultSelect);
}
