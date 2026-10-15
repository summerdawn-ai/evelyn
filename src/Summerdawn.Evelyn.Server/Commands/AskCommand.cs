using DotMake.CommandLine;

using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Asks the local assistant, the configured remote Evelyn, or a named federation peer.
/// </summary>
[CliCommand(Name = "ask", Description = "Ask the local assistant, configured remote Evelyn, or a named peer")]
internal sealed class AskCommand : ServerCommandBase
{
    /// <summary>
    /// Gets or sets the question to ask.
    /// </summary>
    [CliArgument(Required = true, Description = "The natural-language question")]
    public string Question { get; set; } = null!;

    /// <summary>
    /// Gets or sets the conversation to continue.
    /// </summary>
    [CliOption(Required = false, Description = "Conversation ID to continue a conversation")]
    public string? ConversationId { get; set; }

    /// <summary>
    /// Gets or sets whether to use the configured remote Evelyn.
    /// </summary>
    [CliOption(Required = false, Description = "Ask the configured remote Evelyn over A2A", Group = "AskDestination")]
    public bool Remote { get; set; }

    /// <summary>
    /// Gets or sets the federation peer to ask.
    /// </summary>
    [CliOption(Required = false, Description = "Ask a configured federation peer by name", Group = "AskDestination")]
    public string? Peer { get; set; }

    /// <summary>
    /// Runs the selected local or remote assistant request.
    /// </summary>
    public async Task<int> RunAsync(CliContext context)
    {
        try
        {
            await using var provider = Remote
                ? ServiceProviderFactory.BuildForRemote(Settings, NoDefaultSettings, Verbose)
                : ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose);
            await provider.GetRequiredService<AskCommandHandler>().RunAsync(Question, ConversationId, Remote, Peer, context.CancellationToken);
            return 0;
        }
        catch (CommandValidationException exception)
        {
            return context.ReportValidationError(exception);
        }
    }
}
