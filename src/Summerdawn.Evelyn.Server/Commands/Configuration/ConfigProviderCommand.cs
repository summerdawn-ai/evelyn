using DotMake.CommandLine;

using Summerdawn.Evelyn.Agents;


namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages named agent providers.
/// </summary>
[CliCommand(Name = "provider", Description = "Manage named agent providers",
    Children = [typeof(ListCommand), typeof(ShowCommand), typeof(AddCommand), typeof(UpdateCommand), typeof(RemoveCommand)])]
internal sealed class ConfigProviderCommand
{
    /// <summary>
    /// Shows configuration command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();

    [CliCommand(Name = "list", Description = "List configured agent providers")]
    internal sealed class ListCommand : ConfigCommandBase
    {
        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            static (handler, path, cancellationToken) => handler.ListProvidersAsync(path, cancellationToken));
    }

    [CliCommand(Name = "show", Description = "Show one configured agent provider")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the provider name to show.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured provider name")]
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.ShowProviderAsync(path, ProviderName, cancellationToken));
    }

    [CliCommand(Name = "add", Description = "Add one named agent provider")]
    internal sealed class AddCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the new provider name.
        /// </summary>
        [CliArgument(Required = true, Description = "Name to assign to the provider")]
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the provider type.
        /// </summary>
        [CliOption(Required = true, Description = "Provider type", AllowedValues = ["Chat", "Responses", "FoundryProject"])]
        public AgentProviderType Type { get; set; }

        /// <summary>
        /// Gets or sets the provider endpoint.
        /// </summary>
        [CliOption(Required = true, Description = "Base URL of the provider API or Foundry project endpoint",
            ValidationPattern = @"(?i)^https?://[^/?#\s]+(?:[/?#]\S*)?$", ValidationMessage = "Specify an absolute HTTP or HTTPS URL.")]
        public string BaseUrl { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the API key for chat or responses providers.
        /// </summary>
        [CliOption(Required = false, Description = "API key required for Chat or Responses providers",
            ValidationPattern = @"\S", ValidationMessage = "Specify a nonempty value.")]
        public string? ApiKey { get; set; }

        /// <summary>
        /// Gets or sets credential properties for a Foundry project provider.
        /// </summary>
        [CliOption(Required = false, Description = "Azure credential properties for FoundryProject as KEY=VALUE entries "
            + "[example: --credential CredentialType=ClientSecretCredential TenantId=<tenant> ClientId=<client> ClientSecret=<secret>]",
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
        public string[] Credential { get; set; } = [];

        /// <summary>
        /// Gets or sets the provider-hosted tool names.
        /// </summary>
        [CliOption(Required = false, Description = "Provider-hosted tool names to expose; defaults to none", AllowedValues = ["web_search"],
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
        public string[] Tools { get; set; } = [];

        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.AddProviderAsync(path, ProviderName, Type, BaseUrl, ApiKey, Credential, Tools, cancellationToken));
    }

    [CliCommand(Name = "update", Description = "Update one named agent provider")]
    internal sealed class UpdateCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the provider name to update.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured provider name")]
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the replacement provider type.
        /// </summary>
        [CliOption(Required = false, Description = "Replacement provider type", AllowedValues = ["Chat", "Responses", "FoundryProject"])]
        public AgentProviderType? Type { get; set; }

        /// <summary>
        /// Gets or sets the replacement provider endpoint.
        /// </summary>
        [CliOption(Required = false, Description = "New base URL of the provider API or Foundry project endpoint",
            ValidationPattern = @"(?i)^https?://[^/?#\s]+(?:[/?#]\S*)?$", ValidationMessage = "Specify an absolute HTTP or HTTPS URL.")]
        public string? BaseUrl { get; set; }

        /// <summary>
        /// Gets or sets the replacement API key.
        /// </summary>
        [CliOption(Required = false, Description = "Replacement API key required when changing to Chat or Responses",
            ValidationPattern = @"\S", ValidationMessage = "Specify a nonempty value.", Group = "ApiKey")]
        public string? ApiKey { get; set; }

        /// <summary>
        /// Gets or sets whether the API key is cleared.
        /// </summary>
        [CliOption(Required = false, Description = "Clear the API key", Group = "ApiKey")]
        public bool ClearApiKey { get; set; }

        /// <summary>
        /// Gets or sets replacement Foundry credential properties.
        /// </summary>
        [CliOption(Required = false, Description = "Azure credential properties for FoundryProject as KEY=VALUE entries "
            + "[example: --credential CredentialType=ClientSecretCredential TenantId=<tenant> ClientId=<client> ClientSecret=<secret>]",
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore, Group = "Credential")]
        public string[] Credential { get; set; } = [];

        /// <summary>
        /// Gets or sets whether the Azure credential is cleared.
        /// </summary>
        [CliOption(Required = false, Description = "Clear the Azure credential", Group = "Credential")]
        public bool ClearCredential { get; set; }

        /// <summary>
        /// Gets or sets replacement provider-hosted tool names.
        /// </summary>
        [CliOption(Required = false, Description = "Replace provider-hosted tool names", AllowedValues = ["web_search"],
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore, Group = "Tools")]
        public string[] Tools { get; set; } = [];

        /// <summary>
        /// Gets or sets whether all provider-hosted tools are cleared.
        /// </summary>
        [CliOption(Required = false, Description = "Clear all provider-hosted tools", Group = "Tools")]
        public bool ClearTools { get; set; }

        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.UpdateProviderAsync(path, ProviderName, Type, BaseUrl, ApiKey, ClearApiKey,
                Credential, ClearCredential, Tools, ClearTools, cancellationToken));
    }

    [CliCommand(Name = "remove", Description = "Remove one named agent provider")]
    internal sealed class RemoveCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the provider name to remove.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured provider name")]
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.RemoveProviderAsync(path, ProviderName, cancellationToken));
    }
}
