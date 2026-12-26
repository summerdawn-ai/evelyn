using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.AgentEvaluator.Commands;

/// <summary>
/// Materializes production prompts without opening a provider connection.
/// </summary>
internal static class PrepareCommandHandler
{
    public static async Task<int> RunAsync(PrepareCommand command, CancellationToken token)
    {
        var scenario = EvaluationFiles.ReadAuthored<Scenario>(command.Scenario);
        if (!AIAgentFactory.AgentConfigs.TryGetValue(scenario.Agent, out var agent))
        {
            throw new InvalidDataException($"Unknown agent '{scenario.Agent}'.");
        }
        if (agent.Key == AgentKeys.Federation ? string.IsNullOrWhiteSpace(scenario.Grant) : scenario.Grant is not null)
        {
            throw new InvalidDataException("Supply an approved synthetic grant only for federation scenarios.");
        }

        var selected = scenario.SelectCases(command.Case);
        // Use the selected settings for the model. The prompt builders get a separate configuration backed by synthetic data.
        using var settings = command.LoadSettings();
        var role = ModelClients.Defaults(settings, agent.Type, command.Provider, command.Model);
        using var fixture = new Fixture();
        string seed = EvaluationFiles.RelativeTo(command.Scenario, scenario.Database);
        await using var services = await fixture.PrepareAsync(seed, scenario.Owner, token);
        await using var scope = services.CreateAsyncScope();
        string[] providerTools = settings.GetSection($"Evelyn:Agents:Providers:{role.Provider}:Tools").Get<string[]>() ?? [];
        var tools = EvaluationTools.Defaults(agent, role, providerTools, scope.ServiceProvider, selected);
        // Resolve shared system messages once so every case sees the same context.
        var messages = new Dictionary<string, PreparedRun.Context>();
        foreach (string key in agent.SystemMessages)
        {
            // A grant comes from the fictional caller. Never resolve it against an installed federation session.
            string content = key == "federation_grant" ? scenario.Grant! :
                (await AIAgentFactory.SystemMessageBuilders[key](scope.ServiceProvider, token)).Text;
            messages.Add(key, new(content));
        }

        var config = new PreparedRun.Settings(role.Provider, role.Model, agent.Instructions ?? AgentResourceLoader.Load(agent.InstructionsFile!),
            messages, tools, role.ReasoningEffort);
        string path = Path.GetFullPath(command.Output ?? "inputs.json");
        string folder = Path.GetDirectoryName(path)!;
        string database = Path.GetRelativePath(folder, seed).Replace('\\', '/');
        if (Path.IsPathRooted(database))
        {
            throw new InvalidDataException("Save inputs on the same drive as the database for a portable relative path.");
        }
        // Keep expectations beside the prompt for grading. Only the messages go to the agent.
        var prepared = new PreparedRun(agent.Key, database, config, [], fixture.Hashes, Provenance.Capture(EvaluationFiles.Reference(command.Scenario)));
        foreach (var item in selected)
        {
            await using var caseScope = services.CreateAsyncScope();
            try
            {
                var builder = new PromptBuilder(caseScope.ServiceProvider);
                var turns = new List<PreparedRun.Case>();
                foreach (var turn in item.GetTurns())
                {
                    var prompts = await builder.BuildAsync(scenario, turn.Input, token);
                    // Only the new messages belong to the prepared turn. Earlier responses depend on the variant being run.
                    var input = turn.Input.Messages is { } history ? turn.Input with { Question = history[^1].Content, Messages = null } : turn.Input;
                    turns.Add(new(input, turn.ExpectedOutput, turn.ExpectedResponse, prompts, turn.ExpectedBehavior));
                }

                var preparedCase = item.Turns is null ? turns[0] : new PreparedRun.Case(Turns: [.. turns]);
                prepared.Cases.Add(item.Id, preparedCase);
                if (!preparedCase.IsEligible())
                {
                    Console.WriteLine($"{item.Id}: skipped by eligibility checks");
                }
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                throw new InvalidDataException($"Cannot prepare '{item.Id}': {ex.Message}", ex);
            }
        }

        EvaluationFiles.Save(EvaluationFiles.NewPath(path, "inputs"), prepared);
        int eligible = prepared.Cases.Values.Count(c => c.IsEligible());
        Console.WriteLine($"{agent.Key}: {eligible}/{selected.Length} eligible, {role.Provider}/{role.Model}");
        return eligible == 0 ? 1 : 0;
    }
}
