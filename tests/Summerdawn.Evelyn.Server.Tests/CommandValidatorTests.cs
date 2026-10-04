using System.CommandLine.Parsing;

using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Tests;

public sealed class CommandValidatorTests
{
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    [InlineData(false, false, true)]
    public async Task ValidateAndRun_ReportsWhetherValidationPassedAndRunsCommand(bool needsApproval, bool approved, bool shouldRun)
    {
        string markerPath = GetMarkerPath();
        try
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            var arguments = new List<string> { "validate" };
            if (needsApproval)
            {
                arguments.Add("--needs-approval");
            }

            if (approved)
            {
                arguments.Add("--approved");
            }

            arguments.AddRange(["--marker-path", markerPath]);
            int exitCode = await Cli.RunAsync<TestRootCommand>(arguments.ToArray(), new CliSettings { Output = output, Error = error, Theme = CliTheme.NoColor });

            Assert.Equal(shouldRun, exitCode == 0);
            Assert.Equal(shouldRun, File.Exists(markerPath));
        }
        finally
        {
            if (File.Exists(markerPath))
            {
                File.Delete(markerPath);
            }
        }
    }

    private static string GetMarkerPath() => Path.Combine(Path.GetTempPath(), $"evelyn-command-validator-{Guid.NewGuid():N}.txt");

    [CliCommand(Children = [typeof(TestCommand)])]
    internal sealed class TestRootCommand
    {
        public void Run(CliContext context) => context.ShowHelp();
    }

    [CliCommand(Name = "validate")]
    internal sealed class TestCommand
    {
        [CliOption]
        public bool NeedsApproval { get; set; }

        [CliOption]
        public bool Approved { get; set; }

        [CliOption(Required = true)]
        public string MarkerPath { get; set; } = string.Empty;

        public Task<int> RunAsync(CliContext context) => CommandValidator.ValidateAndRun(context, Validate, RunAfterValidateAsync);

        private async Task<int> RunAfterValidateAsync(CliContext context)
        {
            await File.WriteAllTextAsync(MarkerPath, "ran", context.CancellationToken);
            return 0;
        }

        private static void Validate(CommandResult result)
        {
            if (result.GetValue<bool>("--needs-approval") && !result.GetValue<bool>("--approved"))
            {
                result.AddError("The test command requires approval.");
            }
        }
    }
}
