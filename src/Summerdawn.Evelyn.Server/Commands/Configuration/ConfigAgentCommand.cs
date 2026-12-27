using DotMake.CommandLine;

using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages configured agent roles.
/// </summary>
[CliCommand(Name = "agent", Description = "Manage configured agent roles",
    Children = [typeof(ListCommand), typeof(ShowCommand), typeof(AddCommand), typeof(UpdateCommand), typeof(RemoveCommand)])]
internal sealed class ConfigAgentCommand
{
    /// <summary>
    /// Shows configuration command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();

    [CliCommand(Name = "list", Description = "List configured agent roles")]
    internal sealed class ListCommand : ConfigCommandBase
    {
        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            static (handler, path, cancellationToken) => handler.ListAgentsAsync(path, cancellationToken));
    }

    [CliCommand(Name = "show", Description = "Show one configured agent role")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the agent role to show.
        /// </summary>
        [CliArgument(Required = true, Description = "Agent role", AllowedValues = ["Pipeline", "Assistant", "Federation"])]
        public AgentType AgentType { get; set; }

        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.ShowAgentAsync(path, AgentType, cancellationToken));
    }

    [CliCommand(Name = "add", Description = "Add one configured agent role")]
    internal sealed class AddCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the agent role to add.
        /// </summary>
        [CliArgument(Required = true, Description = "Agent role", AllowedValues = ["Pipeline", "Assistant", "Federation"])]
        public AgentType AgentType { get; set; }

        /// <summary>
        /// Gets or sets the configured provider name for this role.
        /// </summary>
        [CliOption(Required = true, Description = "Name of the configured provider to use for this agent role",
            ValidationPattern = @"\S", ValidationMessage = "Specify a nonempty value.")]
        public string Provider { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the model name for this role.
        /// </summary>
        [CliOption(Required = true, Description = "Model or deployment name to use for this agent role",
            ValidationPattern = @"\S", ValidationMessage = "Specify a nonempty value.")]
        public string Model { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the estimated conversation token budget for conversational agents.
        /// </summary>
        [CliOption(Required = false, Description = "Estimated message token budget for Assistant and Federation agents",
            ValidationPattern = @"^[1-9][0-9]*$", ValidationMessage = "Specify a positive value.")]
        public int? ConversationTokenBudget { get; set; }

        /// <summary>
        /// Gets or sets the model reasoning effort hint.
        /// </summary>
        [CliOption(Required = false, Description = "Reasoning effort hint passed to the model", AllowedValues = ["None", "Low", "Medium", "High", "ExtraHigh"])]
        public ReasoningEffort? ReasoningEffort { get; set; }

        /// <summary>
        /// Gets or sets the reasoning output level.
        /// </summary>
        [CliOption(Required = false, Description = "Reasoning output level returned by the provider", AllowedValues = ["None", "Summary", "Full"])]
        public ReasoningOutput? ReasoningOutput { get; set; }

        /// <summary>
        /// Gets or sets the tool names allowed for this agent type.
        /// </summary>
        [CliOption(Required = false, Description = "Tools that agents of this type are allowed to use",
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
        public string[] AllowedTools { get; set; } = [];

        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.AddAgentAsync(path, AgentType, Provider, Model, ConversationTokenBudget, ReasoningEffort,
                ReasoningOutput, AllowedTools, cancellationToken));
    }

    [CliCommand(Name = "update", Description = "Update one configured agent role")]
    internal sealed class UpdateCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the agent role to update.
        /// </summary>
        [CliArgument(Required = true, Description = "Agent role", AllowedValues = ["Pipeline", "Assistant", "Federation"])]
        public AgentType AgentType { get; set; }

        /// <summary>
        /// Gets or sets the replacement provider name.
        /// </summary>
        [CliOption(Required = false, Description = "New name of the configured provider for this agent role",
            ValidationPattern = @"\S", ValidationMessage = "Specify a nonempty value.")]
        public string? Provider { get; set; }

        /// <summary>
        /// Gets or sets the replacement model name.
        /// </summary>
        [CliOption(Required = false, Description = "New model or deployment name for this agent role",
            ValidationPattern = @"\S", ValidationMessage = "Specify a nonempty value.")]
        public string? Model { get; set; }

        /// <summary>
        /// Gets or sets the estimated conversation token budget for conversational agents.
        /// </summary>
        [CliOption(Required = false, Description = "Estimated message token budget for Assistant and Federation agents",
            ValidationPattern = @"^[1-9][0-9]*$", ValidationMessage = "Specify a positive value.", Group = "ConversationTokenBudget")]
        public int? ConversationTokenBudget { get; set; }

        /// <summary>
        /// Gets or sets whether the conversation token budget override is cleared.
        /// </summary>
        [CliOption(Required = false, Description = "Clear the conversation token budget override", Group = "ConversationTokenBudget")]
        public bool ClearConversationTokenBudget { get; set; }

        /// <summary>
        /// Gets or sets the replacement reasoning effort hint.
        /// </summary>
        [CliOption(Required = false, Description = "Replacement reasoning effort hint passed to the model",
            AllowedValues = ["None", "Low", "Medium", "High", "ExtraHigh"], Group = "ReasoningEffort")]
        public ReasoningEffort? ReasoningEffort { get; set; }

        /// <summary>
        /// Gets or sets whether the reasoning effort is cleared.
        /// </summary>
        [CliOption(Required = false, Description = "Clear the reasoning effort", Group = "ReasoningEffort")]
        public bool ClearReasoningEffort { get; set; }

        /// <summary>
        /// Gets or sets the replacement reasoning output level.
        /// </summary>
        [CliOption(Required = false, Description = "Replacement reasoning output level returned by the provider",
            AllowedValues = ["None", "Summary", "Full"], Group = "ReasoningOutput")]
        public ReasoningOutput? ReasoningOutput { get; set; }

        /// <summary>
        /// Gets or sets whether the reasoning output level is cleared.
        /// </summary>
        [CliOption(Required = false, Description = "Clear the reasoning output level", Group = "ReasoningOutput")]
        public bool ClearReasoningOutput { get; set; }

        /// <summary>
        /// Gets or sets replacement tool names allowed for this agent type.
        /// </summary>
        [CliOption(Required = false, Description = "Replacement tools that agents of this type are allowed to use",
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore, Group = "AllowedTools")]
        public string[] AllowedTools { get; set; } = [];

        /// <summary>
        /// Gets or sets whether all allowed tools are cleared.
        /// </summary>
        [CliOption(Required = false, Description = "Clear all allowed tools for this agent type", Group = "AllowedTools")]
        public bool ClearAllowedTools { get; set; }

        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.UpdateAgentAsync(path, AgentType, Provider, Model, ConversationTokenBudget, ClearConversationTokenBudget,
                ReasoningEffort, ClearReasoningEffort, ReasoningOutput, ClearReasoningOutput, AllowedTools, ClearAllowedTools, cancellationToken));
    }

    [CliCommand(Name = "remove", Description = "Remove one configured agent role")]
    internal sealed class RemoveCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the agent role to remove.
        /// </summary>
        [CliArgument(Required = true, Description = "Agent role", AllowedValues = ["Pipeline", "Assistant", "Federation"])]
        public AgentType AgentType { get; set; }

        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.RemoveAgentAsync(path, AgentType, cancellationToken));
    }
}
