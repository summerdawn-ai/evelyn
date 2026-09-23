using DotMake.CommandLine;

using Summerdawn.Evelyn.Server.Commands;
using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Asks the local assistant, the configured remote Evelyn, or a named federation peer.
/// </summary>
[CliCommand(Name = "ask", Description = "Ask the local assistant, configured remote Evelyn, or a named peer.")]
internal sealed class AskCommand : ServerCommandBase
{
    /// <summary>
    /// Gets or sets the question to ask.
    /// </summary>
    [CliArgument(Description = "The natural-language question.", Required = true)]
    public string Question { get; set; } = null!;

    /// <summary>
    /// Gets or sets the conversation to continue.
    /// </summary>
    [CliOption(Description = "Conversation ID to continue a conversation.", Required = false)]
    public string? ConversationId { get; set; }

    /// <summary>
    /// Gets or sets whether to use the configured remote Evelyn.
    /// </summary>
    [CliOption(Description = "Ask the configured remote Evelyn over A2A.")]
    public bool Remote { get; set; }

    /// <summary>
    /// Gets or sets the federation peer to ask.
    /// </summary>
    [CliOption(Description = "Ask a configured federation peer by name.", Required = false)]
    public string? Peer { get; set; }

    /// <summary>
    /// Runs the selected local or remote assistant request.
    /// </summary>
    public async Task RunAsync(CliContext context)
    {
        if (Remote && !string.IsNullOrWhiteSpace(Peer))
        {
            throw new InvalidOperationException("Use either --remote or --peer, not both.");
        }

        await using var provider = Remote
            ? ServiceProviderFactory.BuildForRemote(Settings, NoDefaultSettings, Verbose)
            : ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose);
        await provider.GetRequiredService<AskCommandHandler>().RunAsync(Question, ConversationId, Remote, Peer, context.CancellationToken);
    }
}
