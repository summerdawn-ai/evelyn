using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages external data and enrichment connectors.
/// </summary>
[CliCommand(Name = "connector", Description = "Manage Microsoft, LinkedIn, and Apify connectors.",
    Children = [typeof(ListCommand), typeof(ShowCommand), typeof(AddCommand), typeof(UpdateCommand), typeof(RemoveCommand)])]
internal sealed class ConfigConnectorCommand
{
    public void Run(CliContext context) => context.ShowHelp();

    [CliCommand(Name = "list", Description = "List configured connectors.")]
    internal sealed class ListCommand : ConfigCommandBase
    {
        public Task RunAsync(CliContext context) => RunAsync(context, static (handler, path, cancellationToken) => handler.ListConnectorsAsync(path, cancellationToken));
    }

    [CliCommand(Name = "show", Description = "Show one configured connector.")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the connector to show.
        /// </summary>
        [CliArgument(Required = true, Description = "Connector name: Microsoft, LinkedIn, or Apify.")]
        public string ConnectorName { get; set; } = string.Empty;

        public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) => handler.ShowConnectorAsync(path, ConnectorName, cancellationToken));
    }

    [CliCommand(Name = "add", Description = "Add one connector.", Children = [typeof(MicrosoftCommand), typeof(LinkedInCommand), typeof(ApifyCommand)])]
    internal sealed class AddCommand
    {
        public void Run(CliContext context) => context.ShowHelp();

        [CliCommand(Name = "microsoft", Description = "Add the Microsoft connector.")]
        internal sealed class MicrosoftCommand : ConfigCommandBase
        {
            /// <summary>
            /// Gets or sets the Microsoft user identifier.
            /// </summary>
            [CliOption(Required = true, Description = "Microsoft user ID or mailbox address to connect.")]
            public string UserId { get; set; } = string.Empty;

            /// <summary>
            /// Gets or sets the Microsoft authentication properties.
            /// </summary>
            [CliOption(Required = true, Description = "Microsoft authentication as space-separated key:value entries. Example: --credential CredentialType:ClientSecretCredential TenantId:<tenant> ClientId:<client> ClientSecret:<secret>.",
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
            public string[] Credential { get; set; } = [];

            /// <summary>
            /// Gets or sets the Microsoft resources to import.
            /// </summary>
            [CliOption(Required = false, Description = "Resources to import: Contacts, Email, and/or Calendar. Use All to select every resource and None to select none.",
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
            public string[] Resources { get; set; } = [];

            /// <summary>
            /// Gets or sets the maximum age of imported interactions.
            /// </summary>
            [CliOption(Required = false, Description = "Maximum interaction age as an ISO 8601 duration (such as P90D) or timestamp; use None for no age limit.")]
            public string? InteractionMaxAge { get; set; }

            public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) =>
                handler.AddMicrosoftConnectorAsync(path, UserId, Credential, Resources, InteractionMaxAge, cancellationToken));
        }

        [CliCommand(Name = "linkedin", Description = "Add the LinkedIn connector.")]
        internal sealed class LinkedInCommand : ConfigCommandBase
        {
            /// <summary>
            /// Gets or sets the LinkedIn user identifier.
            /// </summary>
            [CliOption(Required = true, Description = "LinkedIn user ID to connect.")]
            public string UserId { get; set; } = string.Empty;

            /// <summary>
            /// Gets or sets the LinkedIn access token.
            /// </summary>
            [CliOption(Required = true, Description = "LinkedIn access token used to authenticate requests.")]
            public string AccessToken { get; set; } = string.Empty;

            /// <summary>
            /// Gets or sets the LinkedIn resources to import.
            /// </summary>
            [CliOption(Required = false, Description = "Resources to import: Connections and/or Inbox. Use All to select every resource and None to select none.",
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
            public string[] Resources { get; set; } = [];

            /// <summary>
            /// Gets or sets the maximum age of imported interactions.
            /// </summary>
            [CliOption(Required = false, Description = "Maximum interaction age as an ISO 8601 duration (such as P90D) or timestamp; use None for no age limit.")]
            public string? InteractionMaxAge { get; set; }

            public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) =>
                handler.AddLinkedInConnectorAsync(path, UserId, AccessToken, Resources, InteractionMaxAge, cancellationToken));
        }

        [CliCommand(Name = "apify", Description = "Add the Apify connector.")]
        internal sealed class ApifyCommand : ConfigCommandBase
        {
            /// <summary>
            /// Gets or sets the Apify API key.
            /// </summary>
            [CliOption(Required = true, Description = "Apify API key used to authenticate requests.")]
            public string ApiKey { get; set; } = string.Empty;

            /// <summary>
            /// Gets or sets the Apify API base URL.
            /// </summary>
            [CliOption(Required = false, Description = "Apify API base URL; omit to use the configured default.")]
            public string? BaseUrl { get; set; }

            /// <summary>
            /// Gets or sets the Apify LinkedIn profile actor identifier.
            /// </summary>
            [CliOption(Required = false, Description = "Apify actor identifier to use for LinkedIn profile lookups.")]
            public string? LinkedInProfileActor { get; set; }

            public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) => handler.AddApifyConnectorAsync(path, ApiKey, BaseUrl, LinkedInProfileActor, cancellationToken));
        }
    }

    [CliCommand(Name = "update", Description = "Update one connector.", Children = [typeof(MicrosoftCommand), typeof(LinkedInCommand), typeof(ApifyCommand)])]
    internal sealed class UpdateCommand
    {
        public void Run(CliContext context) => context.ShowHelp();

        [CliCommand(Name = "microsoft", Description = "Update the Microsoft connector.")]
        internal sealed class MicrosoftCommand : ConfigCommandBase
        {
            /// <summary>
            /// Gets or sets the replacement Microsoft user identifier.
            /// </summary>
            [CliOption(Required = false, Description = "New Microsoft user ID or mailbox address to connect.")]
            public string? UserId { get; set; }

            /// <summary>
            /// Gets or sets replacement Microsoft authentication properties.
            /// </summary>
            [CliOption(Required = false, Description = "Replace Microsoft authentication with space-separated key:value entries. Example: --credential CredentialType:ClientSecretCredential TenantId:<tenant> ClientId:<client> ClientSecret:<secret>.",
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
            public string[] Credential { get; set; } = [];

            /// <summary>
            /// Gets or sets the Microsoft resources to import.
            /// </summary>
            [CliOption(Required = false, Description = "Resources to import: Contacts, Email, and/or Calendar. Use All to select every resource and None to select none.",
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
            public string[] Resources { get; set; } = [];

            /// <summary>
            /// Gets or sets the maximum age of imported interactions.
            /// </summary>
            [CliOption(Required = false, Description = "Maximum interaction age as an ISO 8601 duration (such as P90D) or timestamp; use None for no age limit.")]
            public string? InteractionMaxAge { get; set; }

            public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) =>
                handler.UpdateMicrosoftConnectorAsync(path, UserId, Credential, Resources, InteractionMaxAge, cancellationToken));
        }

        [CliCommand(Name = "linkedin", Description = "Update the LinkedIn connector.")]
        internal sealed class LinkedInCommand : ConfigCommandBase
        {
            /// <summary>
            /// Gets or sets the replacement LinkedIn user identifier.
            /// </summary>
            [CliOption(Required = false, Description = "New LinkedIn user ID to connect.")]
            public string? UserId { get; set; }

            /// <summary>
            /// Gets or sets the replacement LinkedIn access token.
            /// </summary>
            [CliOption(Required = false, Description = "New LinkedIn access token used to authenticate requests.")]
            public string? AccessToken { get; set; }

            /// <summary>
            /// Gets or sets the LinkedIn resources to import.
            /// </summary>
            [CliOption(Required = false, Description = "Resources to import: Connections and/or Inbox. Use All to select every resource and None to select none.",
                AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
            public string[] Resources { get; set; } = [];

            /// <summary>
            /// Gets or sets the maximum age of imported interactions.
            /// </summary>
            [CliOption(Required = false, Description = "Maximum interaction age as an ISO 8601 duration (such as P90D) or timestamp; use None for no age limit.")]
            public string? InteractionMaxAge { get; set; }

            public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) =>
                handler.UpdateLinkedInConnectorAsync(path, UserId, AccessToken, Resources, InteractionMaxAge, cancellationToken));
        }

        [CliCommand(Name = "apify", Description = "Update the Apify connector.")]
        internal sealed class ApifyCommand : ConfigCommandBase
        {
            /// <summary>
            /// Gets or sets the replacement Apify API key.
            /// </summary>
            [CliOption(Required = false, Description = "New Apify API key used to authenticate requests.")]
            public string? ApiKey { get; set; }

            /// <summary>
            /// Gets or sets the replacement Apify API base URL.
            /// </summary>
            [CliOption(Required = false, Description = "New Apify API base URL.")]
            public string? BaseUrl { get; set; }

            /// <summary>
            /// Gets or sets the replacement Apify LinkedIn profile actor identifier.
            /// </summary>
            [CliOption(Required = false, Description = "New Apify actor identifier for LinkedIn profile lookups.")]
            public string? LinkedInProfileActor { get; set; }

            public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) => handler.UpdateApifyConnectorAsync(path, ApiKey, BaseUrl, LinkedInProfileActor, cancellationToken));
        }
    }

    [CliCommand(Name = "remove", Description = "Remove one connector.")]
    internal sealed class RemoveCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the connector to remove.
        /// </summary>
        [CliArgument(Required = true, Description = "Connector name: Microsoft, LinkedIn, or Apify.")]
        public string ConnectorName { get; set; } = string.Empty;

        public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) => handler.RemoveConnectorAsync(path, ConnectorName, cancellationToken));
    }
}
