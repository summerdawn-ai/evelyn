using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages named agent providers.
/// </summary>
[CliCommand(Name = "provider", Description = "Manage named agent providers.",
    Children = [typeof(ListCommand), typeof(ShowCommand), typeof(AddCommand), typeof(UpdateCommand), typeof(RemoveCommand)])]
internal sealed class ConfigProviderCommand
{
    public void Run(CliContext context) => context.ShowHelp();

    [CliCommand(Name = "list", Description = "List configured agent providers.")]
    internal sealed class ListCommand : ConfigCommandBase
    {
        public Task RunAsync(CliContext context) => RunAsync(context, static (handler, path, cancellationToken) => handler.ListProvidersAsync(path, cancellationToken));
    }

    [CliCommand(Name = "show", Description = "Show one configured agent provider.")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the provider name to show.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured provider name.")]
        public string ProviderName { get; set; } = string.Empty;

        public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) => handler.ShowProviderAsync(path, ProviderName, cancellationToken));
    }

    [CliCommand(Name = "add", Description = "Add one named agent provider.")]
    internal sealed class AddCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the new provider name.
        /// </summary>
        [CliArgument(Required = true, Description = "Name to assign to the provider.")]
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the provider type.
        /// </summary>
        [CliOption(Required = true, Description = "Provider type: chat, responses, or foundry-project.")]
        public string Type { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the provider endpoint.
        /// </summary>
        [CliOption(Required = true, Description = "Base URL of the provider API or Foundry project endpoint.")]
        public string BaseUrl { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the API key for chat or responses providers.
        /// </summary>
        [CliOption(Required = false, Description = "API key for a chat or responses provider.")]
        public string? ApiKey { get; set; }

        /// <summary>
        /// Gets or sets credential properties for a Foundry project provider.
        /// </summary>
        [CliOption(Required = false, Description = "Credential properties for a Foundry project provider as space-separated key:value entries. Example: --credential CredentialType:ClientSecretCredential TenantId:<tenant> ClientId:<client> ClientSecret:<secret>.",
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
        public string[] Credential { get; set; } = [];

        /// <summary>
        /// Gets or sets the maximum concurrent provider sessions.
        /// </summary>
        [CliOption(Required = false, Description = "Maximum number of concurrent sessions for this provider.")]
        public int? MaxConcurrentSessions { get; set; }

        public Task RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.AddProviderAsync(path, ProviderName, Type, BaseUrl, ApiKey, Credential, MaxConcurrentSessions, cancellationToken));
    }

    [CliCommand(Name = "update", Description = "Update one named agent provider.")]
    internal sealed class UpdateCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the provider name to update.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured provider name.")]
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the replacement provider type.
        /// </summary>
        [CliOption(Required = false, Description = "New provider type: chat, responses, or foundry-project.")]
        public string? Type { get; set; }

        /// <summary>
        /// Gets or sets the replacement provider endpoint.
        /// </summary>
        [CliOption(Required = false, Description = "New base URL of the provider API or Foundry project endpoint.")]
        public string? BaseUrl { get; set; }

        /// <summary>
        /// Gets or sets the replacement API key.
        /// </summary>
        [CliOption(Required = false, Description = "New API key for a chat or responses provider.")]
        public string? ApiKey { get; set; }

        /// <summary>
        /// Gets or sets replacement Foundry credential properties.
        /// </summary>
        [CliOption(Required = false, Description = "New set of credential properties for a Foundry project provider as space-separated key:value entries. Example: --credential CredentialType:ClientSecretCredential TenantId:<tenant> ClientId:<client> ClientSecret:<secret>.",
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
        public string[] Credential { get; set; } = [];

        /// <summary>
        /// Gets or sets the replacement concurrency limit.
        /// </summary>
        [CliOption(Required = false, Description = "New maximum number of concurrent sessions for this provider.")]
        public int? MaxConcurrentSessions { get; set; }

        public Task RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.UpdateProviderAsync(path, ProviderName, Type, BaseUrl, ApiKey, Credential, MaxConcurrentSessions, cancellationToken));
    }

    [CliCommand(Name = "remove", Description = "Remove one named agent provider.")]
    internal sealed class RemoveCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the provider name to remove.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured provider name.")]
        public string ProviderName { get; set; } = string.Empty;

        public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) => handler.RemoveProviderAsync(path, ProviderName, cancellationToken));
    }
}
