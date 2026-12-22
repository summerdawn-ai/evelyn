using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages external data and enrichment connectors.
/// </summary>
[CliCommand(Name = "connector", Description = "Manage Microsoft and LinkedIn import connectors",
    Children = [typeof(ListCommand), typeof(ShowCommand), typeof(AddCommand), typeof(UpdateCommand), typeof(RemoveCommand)])]
internal sealed class ConfigConnectorCommand
{
    /// <summary>
    /// Shows configuration command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();

    [CliCommand(Name = "list", Description = "List configured connectors")]
    internal sealed class ListCommand : ConfigCommandBase
    {
        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            static (handler, path, cancellationToken) => handler.ListConnectorsAsync(path, cancellationToken));
    }

    [CliCommand(Name = "show", Description = "Show one configured connector")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the connector to show.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured connector name", AllowedValues = ["Microsoft", "LinkedIn"])]
        public string ConnectorName { get; set; } = string.Empty;

        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.ShowConnectorAsync(path, ConnectorName, cancellationToken));
    }

    [CliCommand(Name = "add", Description = "Add one connector", Children = [typeof(MicrosoftCommand), typeof(LinkedInCommand)])]
    internal sealed class AddCommand
    {
        /// <summary>
        /// Shows configuration command help.
        /// </summary>
        public void Run(CliContext context) => context.ShowHelp();

        [CliCommand(Name = "microsoft", Description = "Add the Microsoft connector")]
        internal sealed class MicrosoftCommand : ConfigCommandBase
        {
            /// <summary>
            /// Gets or sets the Microsoft user identifier.
            /// </summary>
            [CliOption(Required = true, Description = "Microsoft user ID or mailbox address to connect",
                ValidationPattern = @"\S", ValidationMessage = "Specify a nonempty value.")]
            public string UserId { get; set; } = string.Empty;

            /// <summary>
            /// Gets or sets the Microsoft authentication properties.
            /// </summary>
            [CliOption(Required = false, Description = "Optional Azure credential properties as KEY=VALUE entries [example: --credential TenantId=<tenant>]",
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
            public string[] Credential { get; set; } = [];

            /// <summary>
            /// Gets or sets the filter selecting which Microsoft resources to import.
            /// </summary>
            [CliOption(Required = false, Description = "Filter the resources to import", AllowedValues = ["Contacts", "Email", "Calendar"],
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
            public string[] Resources { get; set; } = [];

            /// <summary>
            /// Gets or sets the maximum age filter for imported interactions.
            /// </summary>
            [CliOption(Required = false, Description = "Filter interactions by maximum age as an ISO 8601 duration (such as P90D) or timestamp")]
            public string? InteractionMaxAge { get; set; }

            /// <summary>
            /// Runs the configuration command and reports validation errors.
            /// </summary>
            public Task<int> RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) =>
                handler.AddMicrosoftConnectorAsync(path, UserId, Credential, Resources, InteractionMaxAge, cancellationToken));
        }

        [CliCommand(Name = "linkedin", Description = "Add the LinkedIn connector")]
        internal sealed class LinkedInCommand : ConfigCommandBase
        {
            /// <summary>
            /// Gets or sets the LinkedIn user identifier.
            /// </summary>
            [CliOption(Required = true, Description = "LinkedIn user ID to connect",
                ValidationPattern = @"\S", ValidationMessage = "Specify a nonempty value.")]
            public string UserId { get; set; } = string.Empty;

            /// <summary>
            /// Gets or sets the LinkedIn credential properties.
            /// </summary>
            [CliOption(Required = false, Description = "LinkedIn credential as KEY=VALUE entries [example: --credential Type=AccessTokenCredential]",
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
            public string[] Credential { get; set; } = [];

            /// <summary>
            /// Gets or sets the filter selecting which LinkedIn resources to import.
            /// </summary>
            [CliOption(Required = false, Description = "Filter the resources to import", AllowedValues = ["Connections", "Inbox"],
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
            public string[] Resources { get; set; } = [];

            /// <summary>
            /// Gets or sets the maximum age filter for imported interactions.
            /// </summary>
            [CliOption(Required = false, Description = "Filter interactions by maximum age as an ISO 8601 duration (such as P90D) or timestamp")]
            public string? InteractionMaxAge { get; set; }

            /// <summary>
            /// Runs the configuration command and reports validation errors.
            /// </summary>
            public Task<int> RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) =>
                handler.AddLinkedInConnectorAsync(path, UserId, Credential, Resources, InteractionMaxAge, cancellationToken));
        }

    }

    [CliCommand(Name = "update", Description = "Update one connector", Children = [typeof(MicrosoftCommand), typeof(LinkedInCommand)])]
    internal sealed class UpdateCommand
    {
        /// <summary>
        /// Shows configuration command help.
        /// </summary>
        public void Run(CliContext context) => context.ShowHelp();

        [CliCommand(Name = "microsoft", Description = "Update the Microsoft connector")]
        internal sealed class MicrosoftCommand : ConfigCommandBase
        {
            /// <summary>
            /// Gets or sets the replacement Microsoft user identifier.
            /// </summary>
            [CliOption(Required = false, Description = "New Microsoft user ID or mailbox address to connect",
                ValidationPattern = @"\S", ValidationMessage = "Specify a nonempty value.")]
            public string? UserId { get; set; }

            /// <summary>
            /// Gets or sets replacement Microsoft authentication properties.
            /// </summary>
            [CliOption(Required = false, Description = "Optional Azure credential properties as KEY=VALUE entries [example: --credential TenantId=<tenant>]",
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore, Group = "Credential")]
            public string[] Credential { get; set; } = [];

            /// <summary>
            /// Gets or sets whether the Azure credential is cleared.
            /// </summary>
            [CliOption(Required = false, Description = "Clear the Azure credential", Group = "Credential")]
            public bool ClearCredential { get; set; }

            /// <summary>
            /// Gets or sets the filter selecting which Microsoft resources to import.
            /// </summary>
            [CliOption(Required = false, Description = "Filter the resources to import", AllowedValues = ["Contacts", "Email", "Calendar"],
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore, Group = "Resources")]
            public string[] Resources { get; set; } = [];

            /// <summary>
            /// Gets or sets whether the resources filter is cleared.
            /// </summary>
            [CliOption(Required = false, Description = "Clear the resources filter", Group = "Resources")]
            public bool ClearResources { get; set; }

            /// <summary>
            /// Gets or sets the maximum age filter for imported interactions.
            /// </summary>
            [CliOption(Required = false, Description = "Filter interactions by maximum age as an ISO 8601 duration (such as P90D) or timestamp",
                Group = "InteractionMaxAge")]
            public string? InteractionMaxAge { get; set; }

            /// <summary>
            /// Gets or sets whether the maximum interaction age filter is cleared.
            /// </summary>
            [CliOption(Required = false, Description = "Clear the maximum interaction age", Group = "InteractionMaxAge")]
            public bool ClearInteractionMaxAge { get; set; }

            /// <summary>
            /// Runs the configuration command and reports validation errors.
            /// </summary>
            public Task<int> RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) =>
                handler.UpdateMicrosoftConnectorAsync(path, UserId, Credential, ClearCredential, Resources, ClearResources,
                    InteractionMaxAge, ClearInteractionMaxAge, cancellationToken));
        }

        [CliCommand(Name = "linkedin", Description = "Update the LinkedIn connector")]
        internal sealed class LinkedInCommand : ConfigCommandBase
        {
            /// <summary>
            /// Gets or sets the replacement LinkedIn user identifier.
            /// </summary>
            [CliOption(Required = false, Description = "New LinkedIn user ID to connect",
                ValidationPattern = @"\S", ValidationMessage = "Specify a nonempty value.")]
            public string? UserId { get; set; }

            /// <summary>
            /// Gets or sets the LinkedIn credential properties.
            /// </summary>
            [CliOption(Required = false, Description = "LinkedIn credential as KEY=VALUE entries [example: --credential Type=AccessTokenCredential]",
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore, Group = "Credential")]
            public string[] Credential { get; set; } = [];

            /// <summary>
            /// Gets or sets whether the LinkedIn credential is cleared.
            /// </summary>
            [CliOption(Required = false, Description = "Clear the LinkedIn credential", Group = "Credential")]
            public bool ClearCredential { get; set; }

            /// <summary>
            /// Gets or sets the filter selecting which LinkedIn resources to import.
            /// </summary>
            [CliOption(Required = false, Description = "Filter the resources to import", AllowedValues = ["Connections", "Inbox"],
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore, Group = "Resources")]
            public string[] Resources { get; set; } = [];

            /// <summary>
            /// Gets or sets whether the resources filter is cleared.
            /// </summary>
            [CliOption(Required = false, Description = "Clear the resources filter", Group = "Resources")]
            public bool ClearResources { get; set; }

            /// <summary>
            /// Gets or sets the maximum age filter for imported interactions.
            /// </summary>
            [CliOption(Required = false, Description = "Filter interactions by maximum age as an ISO 8601 duration (such as P90D) or timestamp",
                Group = "InteractionMaxAge")]
            public string? InteractionMaxAge { get; set; }

            /// <summary>
            /// Gets or sets whether the maximum interaction age filter is cleared.
            /// </summary>
            [CliOption(Required = false, Description = "Clear the maximum interaction age", Group = "InteractionMaxAge")]
            public bool ClearInteractionMaxAge { get; set; }

            /// <summary>
            /// Runs the configuration command and reports validation errors.
            /// </summary>
            public Task<int> RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) =>
                handler.UpdateLinkedInConnectorAsync(path, UserId, Credential, ClearCredential, Resources, ClearResources, InteractionMaxAge, ClearInteractionMaxAge,
                    cancellationToken));
        }

    }

    [CliCommand(Name = "remove", Description = "Remove one connector")]
    internal sealed class RemoveCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the connector to remove.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured connector name", AllowedValues = ["Microsoft", "LinkedIn"])]
        public string ConnectorName { get; set; } = string.Empty;

        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.RemoveConnectorAsync(path, ConnectorName, cancellationToken));
    }
}
