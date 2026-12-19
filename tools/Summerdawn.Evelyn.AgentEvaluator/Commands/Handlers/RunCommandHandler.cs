using System.Diagnostics;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.AgentEvaluator.Commands;

/// <summary>
/// Checks every candidate before spending tokens, then checkpoints each variant independently.
/// </summary>
internal static class RunCommandHandler
{
    public static async Task<int> RunAsync(RunCommand command, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(command.Repeat, 1);
        var variants = Variant.Load(command.Inputs, command.Compare, command.NoBase);
        using var settings = command.LoadSettings();
        using var clients = new ModelClients(settings, variants.Select(v => v.Request.Configuration.Provider));
        string folder = command.OutputDirectory ?? EvaluationFiles.RelativeTo(command.Inputs, "Results");
        var source = Provenance.Capture();
        var fixtures = new Dictionary<string, (Fixture Fixture, ServiceProvider Services)>();
        try
        {
            // Check every variant before the first paid call. Variants using the same read-only data share one temporary copy.
            foreach (var variant in variants)
            {
                var request = variant.Request;
                if (!fixtures.TryGetValue(variant.DatabasePath, out var data))
                {
                    var fixture = new Fixture();
                    try
                    {
                        data = (fixture, await fixture.PrepareAsync(variant.DatabasePath, null, token));
                        fixtures.Add(variant.DatabasePath, data);
                    }
                    catch
                    {
                        fixture.Dispose();
                        throw;
                    }
                }

                // The saved prompts and live tool lookups must describe the same snapshot.
                if (data.Fixture.Hashes.Count != request.Hashes.Count || data.Fixture.Hashes.Except(request.Hashes).Any())
                {
                    throw new InvalidDataException($"Fixture changed since preparation of '{variant.Name}'. Prepare it again.");
                }

                var provider = settings.GetSection($"Evelyn:Agents:Providers:{request.Configuration.Provider}").Get<AgentProviderDefinition>()!;
                await using var scope = data.Services.CreateAsyncScope();
                EvaluationTools.Resolve(request, data.Fixture, scope.ServiceProvider, provider);
                using var probe = clients.Create(request.Configuration.Provider, request.Configuration.Model);
            }

            int exitCode = 0;
            for (int iteration = 0; iteration < command.Repeat; iteration++)
            {
                // A shared timestamp groups the variants from one repetition while keeping their results independently diffable.
                string stamp = EvaluationFiles.Timestamp();
                foreach (var variant in variants)
                {
                    var (fixture, services) = fixtures[variant.DatabasePath];
                    string path = EvaluationFiles.NewPath(Path.Combine(folder, $"results-{stamp}-{variant.Name}.json"), "results");
                    var invocation = new RunReport.Invocation(variant.Name, EvaluationFiles.Reference(command.Inputs), source, DateTimeOffset.UtcNow, variant.File);
                    var run = new RunReport(invocation, variant.Request, []);
                    var config = run.Request.Configuration;
                    var clock = Stopwatch.StartNew();
                    foreach (var (id, item) in run.Request.Cases)
                    {
                        if (item.Messages is null)
                        {
                            continue;
                        }

                        // Give each case its own database context so tracked entities cannot leak between conversations.
                        await using var scope = services.CreateAsyncScope();
                        var runner = new AgentRunner(fixture, scope.ServiceProvider, () => clients.Attempts);
                        var answer = await runner.RunAsync(run.Request, item, clients.Create(config.Provider, config.Model), token);
                        // Save each completed answer so an interrupted run can still be graded.
                        run.Answers.Add(id, answer);
                        EvaluationFiles.Save(path, run);
                        string details = answer.Error ?? string.Join(", ", answer.FailedChecks ?? []);
                        string usage = $"{answer.ToolCalls.Count} calls, {answer.ToolRounds} tool rounds, {answer.DurationMs} ms";
                        Console.WriteLine($"{variant.Name} / {id}: {answer.Status} ({usage}) {details}".TrimEnd());
                        if (answer.Status is not ("answered" or "passed"))
                        {
                            exitCode = 1;
                        }
                    }

                    invocation.DurationMs = clock.ElapsedMilliseconds;
                    invocation.CompletedUtc = DateTimeOffset.UtcNow;
                    EvaluationFiles.Save(path, run);
                    if (run.Answers.Count == 0)
                    {
                        Console.Error.WriteLine($"No eligible cases for '{variant.Name}'.");
                        exitCode = 1;
                    }
                }
            }
            return exitCode;
        }
        finally
        {
            foreach (var (fixture, services) in fixtures.Values)
            {
                await services.DisposeAsync();
                fixture.Dispose();
            }
        }
    }
}
