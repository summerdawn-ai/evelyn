using System.Diagnostics;

using Microsoft.Agents.AI;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Provides logging extension methods for <see cref="AIAgent"/> invocations.
/// </summary>
public static class AIAgentLoggingExtensions
{
    /// <summary>
    /// Runs the agent with debug-level start/end logging and trace-level prompt logging.
    /// </summary>
    /// <param name="agent">The agent to invoke.</param>
    /// <param name="prompt">The prompt to send.</param>
    /// <param name="session">The agent session to use.</param>
    /// <param name="agentKey">The agent key for log correlation.</param>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="options">Optional run options.</param>
    /// <param name="cancellationToken">Cancels the invocation.</param>
    /// <returns>The agent response.</returns>
    public static async Task<AgentResponse> RunWithLoggingAsync(
                this AIAgent agent,
                string prompt,
                AgentSession session,
                string agentKey,
                ILogger logger,
                AgentRunOptions? options = null,
                CancellationToken cancellationToken = default)
    {
        LogPrompt(agentKey, prompt, logger);
        logger.LogDebug("Sending inquiry to agent: key={AgentKey}", agentKey);

        long started = Stopwatch.GetTimestamp();

        try
        {
            var response = await agent.RunAsync(prompt, session, options, cancellationToken);
            LogCompletion(agentKey, started, response, logger);
            return response;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Agent invocation failed: key={AgentKey}", agentKey);
            throw;
        }
    }

    /// <summary>
    /// Runs the agent with debug-level start/end logging and trace-level prompt logging, without an explicit session.
    /// </summary>
    /// <param name="agent">The agent to invoke.</param>
    /// <param name="prompt">The prompt to send.</param>
    /// <param name="agentKey">The agent key for log correlation.</param>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="cancellationToken">Cancels the invocation.</param>
    /// <returns>The agent response.</returns>
    public static async Task<AgentResponse> RunWithLoggingAsync(
                this AIAgent agent,
                string prompt,
                string agentKey,
                ILogger logger,
                CancellationToken cancellationToken = default)
    {
        LogPrompt(agentKey, prompt, logger);
        logger.LogDebug("Sending inquiry to agent: key={AgentKey}", agentKey);

        long started = Stopwatch.GetTimestamp();

        try
        {
            var response = await agent.RunAsync(prompt, cancellationToken: cancellationToken);
            LogCompletion(agentKey, started, response, logger);
            return response;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Agent invocation failed: key={AgentKey}", agentKey);
            throw;
        }
    }

    private static void LogPrompt(string agentKey, string prompt, ILogger logger)
    {
        if (logger.IsEnabled(LogLevel.Trace))
        {
            logger.LogTrace("Agent prompt: key={AgentKey}{NewLine}{Prompt}", agentKey, Environment.NewLine, prompt);
        }
    }

    private static void LogCompletion(string agentKey, long started, AgentResponse response, ILogger logger)
    {
        double elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var usage = response.Usage;
        if (usage is { TotalTokenCount: > 0 })
        {
            logger.LogDebug(
                "Agent response received: key={AgentKey}, elapsed_ms={ElapsedMs:F0}, input_tokens={InputTokens}, output_tokens={OutputTokens}, total_tokens={TotalTokens}",
                agentKey, elapsedMs, usage.InputTokenCount, usage.OutputTokenCount, usage.TotalTokenCount);
        }
        else
        {
            logger.LogDebug("Agent response received: key={AgentKey}, elapsed_ms={ElapsedMs:F0}", agentKey, elapsedMs);
        }
    }
}
