using System.CommandLine.Parsing;

using DotMake.CommandLine;

using Summerdawn.Evelyn.Configuration;

using static Summerdawn.Evelyn.Server.CommandValidator;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages named agent providers.
/// </summary>
[CliCommand(Name = "provider", Description = "Manage named agent providers",
    Children = [typeof(ListCommand), typeof(ShowCommand), typeof(AddCommand), typeof(UpdateCommand), typeof(RemoveCommand)])]
internal sealed class ConfigProviderCommand
{
    public void Run(CliContext context) => context.ShowHelp();

    [CliCommand(Name = "list", Description = "List configured agent providers")]
    internal sealed class ListCommand : ConfigCommandBase
    {
        public Task RunAsync(CliContext context) => RunAsync(context, static (handler, path, cancellationToken) => handler.ListProvidersAsync(path, cancellationToken));
    }

    [CliCommand(Name = "show", Description = "Show one configured agent provider")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the provider name to show.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured provider name")]
        public string ProviderName { get; set; } = string.Empty;

        public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) => handler.ShowProviderAsync(path, ProviderName, cancellationToken));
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
        [CliOption(Required = false, Description = "API key required for Chat or Responses providers")]
        public string? ApiKey { get; set; }

        /// <summary>
        /// Gets or sets credential properties for a Foundry project provider.
        /// </summary>
        [CliOption(Required = false, Description = "Credential properties required for FoundryProject as space-separated key:value entries [example: --credential CredentialType:ClientSecretCredential TenantId:<tenant> ClientId:<client> ClientSecret:<secret>]",
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
        public string[] Credential { get; set; } = [];

        public Task<int> RunAsync(CliContext context) => ValidateAndRun(context, Validate, RunAfterValidateAsync);

        private async Task<int> RunAfterValidateAsync(CliContext context)
        {
            await RunAsync(context,
                (handler, path, cancellationToken) => handler.AddProviderAsync(path, ProviderName, Type, BaseUrl, ApiKey, Credential, cancellationToken));
            return 0;
        }

        private static void Validate(CommandResult result)
        {
            var type = result.GetValue<AgentProviderType>("--type");
            ValidateProviderRequirements(result, type);
        }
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
        [CliOption(Required = false, Description = "Replacement API key required when changing to Chat or Responses")]
        public string? ApiKey { get; set; }

        /// <summary>
        /// Gets or sets replacement Foundry credential properties.
        /// </summary>
        [CliOption(Required = false, Description = "Replacement credential properties required when changing to FoundryProject as space-separated key:value entries [example: --credential CredentialType:ClientSecretCredential TenantId:<tenant> ClientId:<client> ClientSecret:<secret>]",
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
        public string[] Credential { get; set; } = [];

        public Task<int> RunAsync(CliContext context) => ValidateAndRun(context, Validate, RunAfterValidateAsync);

        private async Task<int> RunAfterValidateAsync(CliContext context)
        {
            await RunAsync(context,
                (handler, path, cancellationToken) => handler.UpdateProviderAsync(path, ProviderName, Type, BaseUrl, ApiKey, Credential, cancellationToken));
            return 0;
        }

        private static void Validate(CommandResult result) =>
            ValidateProviderRequirements(result, result.GetValue<AgentProviderType?>("--type"));
    }

    [CliCommand(Name = "remove", Description = "Remove one named agent provider")]
    internal sealed class RemoveCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the provider name to remove.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured provider name")]
        public string ProviderName { get; set; } = string.Empty;

        public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, cancellationToken) => handler.RemoveProviderAsync(path, ProviderName, cancellationToken));
    }

    private static void ValidateProviderRequirements(CommandResult result, AgentProviderType? type)
    {
        if (type is AgentProviderType.Chat or AgentProviderType.Responses
            && string.IsNullOrWhiteSpace(result.GetValue<string>("--api-key")))
        {
            result.AddError($"Specify --api-key when --type is {type}.");
        }
        else if (type == AgentProviderType.FoundryProject && result.GetValue<string[]>("--credential") is not { Length: > 0 })
        {
            result.AddError("Specify at least one --credential value when --type is FoundryProject.");
        }
    }
}
