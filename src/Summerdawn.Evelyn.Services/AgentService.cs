using System.ClientModel;
using System.Reflection;
using System.Text.Json;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using OpenAI;

using Summerdawn.Evelyn.Services.Configuration;
using Summerdawn.Evelyn.Services.Data;

namespace Summerdawn.Evelyn.Services;

/// <summary>
/// Manages agent interactions with the Evelyn enriched database using a LLM
/// via an OpenAI-compatible API endpoint.
/// </summary>
public class AgentService : IDisposable
{
    private static readonly Assembly ThisAssembly = typeof(AgentService).Assembly;
    private static readonly string SystemPrompt = LoadEmbeddedPrompt();

    private static readonly JsonSerializerOptions RowSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    private readonly AIAgent agent;
    private bool disposed;

    /// <summary>
    /// Initializes a new instance of <see cref="AgentService"/> with the injected repository and options.
    /// </summary>
    public AgentService(IEvelynQueryRepository repository, IOptions<EvelynOptions> options, ILogger<AgentService> logger)
    {
        var opts = options.Value;

        logger.LogDebug(
            "Creating agent with model {Model} at {BaseUrl}",
            opts.Agent.Model, opts.Agent.BaseUrl);

        // Local function closed over the injected repository.
        // AIFunctionFactory registers it as the execute_sql tool for the LLM.
        async Task<string> ExecuteSql(string query, CancellationToken cancellationToken)
        {
            var rows = await repository.ExecuteQueryAsync(query, cancellationToken);
            return JsonSerializer.Serialize(rows, RowSerializerOptions);
        }

        var executeSqlFunction = AIFunctionFactory.Create(
            ExecuteSql,
            name: "execute_sql",
            description: "Execute a SQLite SELECT query (or CTE) against the Evelyn enriched database. " +
                         "Returns a JSON array of row objects. The 'query' parameter must be a valid SQLite SELECT statement.");

        var openAIClient = new OpenAIClient(
            new ApiKeyCredential(opts.Agent.ResolveApiKey()),
            new OpenAIClientOptions { Endpoint = new Uri(opts.Agent.BaseUrl) });

        // AsIChatClient() converts the OpenAI ChatClient to the Microsoft.Extensions.AI IChatClient
        // abstraction that AsAIAgent() requires.
        agent = openAIClient
            .GetChatClient(opts.Agent.Model)
            .AsIChatClient()
            .AsAIAgent(
                instructions: SystemPrompt,
                name: "Evelyn",
                description: "Personal relationship-intelligence assistant",
                tools: [executeSqlFunction]);
    }

    /// <summary>
    /// Creates a new conversation session. Each session maintains isolated chat history.
    /// </summary>
    public async Task<AgentSession> CreateSessionAsync(CancellationToken cancellationToken = default)
        => await agent.CreateSessionAsync(cancellationToken);

    /// <summary>
    /// Sends a question to the agent and returns its Markdown-formatted response.
    /// </summary>
    /// <param name="question">The user's natural-language question.</param>
    /// <param name="session">The conversation session to maintain history across turns.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The agent's response as a Markdown string.</returns>
    public async Task<string> AskAsync(
        string question, AgentSession session, CancellationToken cancellationToken = default)
    {
        var response = await agent.RunAsync(question, session, options: null, cancellationToken);
        return response.Text ?? string.Empty;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        (agent as IDisposable)?.Dispose();
    }

    private static string LoadEmbeddedPrompt()
    {
        const string resourceName = "Summerdawn.Evelyn.Services.Prompts.agent-system-prompt.md";
        using var stream = ThisAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
