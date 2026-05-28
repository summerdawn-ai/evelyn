using System.CommandLine;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Summerdawn.Evelyn.DevHarness;
using Summerdawn.Evelyn.Services;
using Summerdawn.Evelyn.Services.DependencyInjection;

/// <summary>
/// Entry point for the Evelyn dev harness CLI.
/// </summary>
public class Program
{
    /// <summary>
    /// Entry point.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>Exit code.</returns>
    public static int Main(string[] args)
    {
        var settingsOption = new Option<string[]>("--settings")
        {
            Description = "Path(s) to additional JSON settings files to load",
            Arity = ArgumentArity.ZeroOrMore,
            AllowMultipleArgumentsPerToken = true,
        };

        var queryCommand = CreateQueryCommand(settingsOption);

        var rootCommand = new RootCommand("Evelyn dev harness — test agent queries from the command line")
        {
            queryCommand
        };

        try
        {
            return rootCommand.Parse(args).Invoke(new InvocationConfiguration { EnableDefaultExceptionHandler = false });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static Command CreateQueryCommand(Option<string[]> settingsOption)
    {
        var inputOption = new Option<string>("--input", "-i")
        {
            Description = "The natural-language query to send to the agent",
            Required = true,
        };

        var queryCommand = new Command("query", "Send a query to the Evelyn agent and print the response")
        {
            inputOption,
            settingsOption,
        };

        queryCommand.SetAction(async parseResult =>
        {
            string input = parseResult.GetValue(inputOption)!;
            string[] settingsFiles = parseResult.GetValue(settingsOption) ?? [];

            await RunQueryAsync(input, settingsFiles);
        });

        return queryCommand;
    }

    private static async Task RunQueryAsync(string input, string[] settingsFiles)
    {
        var builder = Host.CreateApplicationBuilder();

        // Load embedded defaults at position 0, then any --settings files on top.
        builder.Configuration.AddEvelynHarnessSettings(settingsFiles);

        // All log output goes to stderr so stdout stays clean for the agent response.
        builder.Logging.AddConsole(options =>
        {
            options.LogToStandardErrorThreshold = LogLevel.Trace;
        });

        builder.Services.AddEvelynServices(builder.Configuration);

        using var app = builder.Build();

        using var scope = app.Services.CreateScope();
        var agentService = scope.ServiceProvider.GetRequiredService<AgentService>();
        var session = await agentService.CreateSessionAsync();
        string response = await agentService.AskAsync(input, session);

        Console.WriteLine(response);
    }
}
