using DotMake.CommandLine;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Defines the root command and flat development-only command surface for Evelyn.
/// </summary>
[CliCommand(Description = "Evelyn Developer CLI", ShortFormAutoGenerate = CliNameAutoGenerate.None)]
internal sealed class RootCommand
{
    /// <summary>
    /// Shows the root command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();

    /// <summary>
    /// Creates the raw database.
    /// </summary>
    [CliCommand(Name = "create-db-raw", Description = "Create the raw Evelyn database and fail if it already exists. Args: [path].")]
    internal sealed class CreateRawDatabaseCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.CreateRawDbAsync(arguments, cancellationToken));

    /// <summary>
    /// Creates the derived database.
    /// </summary>
    [CliCommand(Name = "create-db-derived", Description = "Create the derived Evelyn database and fail if it already exists. Args: [path].")]
    internal sealed class CreateDerivedDatabaseCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.CreateDerivedDbAsync(arguments, cancellationToken));

    /// <summary>
    /// Creates the shared database.
    /// </summary>
    [CliCommand(Name = "create-db-shared", Description = "Create the shared Evelyn database and fail if it already exists. Args: [path].")]
    internal sealed class CreateSharedDatabaseCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.CreateSharedDbAsync(arguments, cancellationToken));

    /// <summary>
    /// Creates the application database.
    /// </summary>
    [CliCommand(Name = "create-db-app", Description = "Create the Evelyn application database and fail if it already exists. Args: [path].")]
    internal sealed class CreateApplicationDatabaseCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.CreateAppDbAsync(arguments, cancellationToken));

    /// <summary>
    /// Lists federation grants.
    /// </summary>
    [CliCommand(Name = "federation-list-grants", Description = "List federation grants without API keys. Args: none.")]
    internal sealed class ListFederationGrantsCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.ListFederationGrantsAsync(arguments, cancellationToken));

    /// <summary>
    /// Creates a federation grant.
    /// </summary>
    [CliCommand(Name = "federation-create-grant", Description = "Create a federation grant and print its API key. Args: <name> <policy>.")]
    internal sealed class CreateFederationGrantCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.CreateFederationGrantAsync(arguments, cancellationToken));

    /// <summary>
    /// Gets a federation grant.
    /// </summary>
    [CliCommand(Name = "federation-get-grant", Description = "Get a federation grant including its API key. Args: <id>.")]
    internal sealed class GetFederationGrantCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.GetFederationGrantAsync(arguments, cancellationToken));

    /// <summary>
    /// Updates a federation grant.
    /// </summary>
    [CliCommand(Name = "federation-update-grant", Description = "Update a federation grant without rotating its API key. Args: <id> <name> <policy>.")]
    internal sealed class UpdateFederationGrantCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.UpdateFederationGrantAsync(arguments, cancellationToken));

    /// <summary>
    /// Deletes a federation grant.
    /// </summary>
    [CliCommand(Name = "federation-delete-grant", Description = "Delete a federation grant. Args: <id>.")]
    internal sealed class DeleteFederationGrantCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.DeleteFederationGrantAsync(arguments, cancellationToken));

    /// <summary>
    /// Lists federation peers.
    /// </summary>
    [CliCommand(Name = "federation-list-peers", Description = "List federation peers without API keys. Args: none.")]
    internal sealed class ListFederationPeersCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.ListFederationPeersAsync(arguments, cancellationToken));

    /// <summary>
    /// Creates a federation peer.
    /// </summary>
    [CliCommand(Name = "federation-create-peer", Description = "Create a federation peer. Args: <name> <endpoint-url> <api-key> [skip-validation].")]
    internal sealed class CreateFederationPeerCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.CreateFederationPeerAsync(arguments, cancellationToken));

    /// <summary>
    /// Updates a federation peer.
    /// </summary>
    [CliCommand(Name = "federation-update-peer", Description = "Update a federation peer. Args: <id> <name> <endpoint-url> <api-key> [skip-validation].")]
    internal sealed class UpdateFederationPeerCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.UpdateFederationPeerAsync(arguments, cancellationToken));

    /// <summary>
    /// Deletes a federation peer.
    /// </summary>
    [CliCommand(Name = "federation-delete-peer", Description = "Delete a federation peer. Args: <id>.")]
    internal sealed class DeleteFederationPeerCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.DeleteFederationPeerAsync(arguments, cancellationToken));

    /// <summary>
    /// Runs a full LinkedIn import.
    /// </summary>
    [CliCommand(Name = "import-linkedin", Description = "Import one LinkedIn resource directly into raw.db. Args: <connections|inbox>.")]
    internal sealed class ImportLinkedInCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.ImportLinkedInAsync(arguments, cancellationToken));

    /// <summary>
    /// Resumes a LinkedIn import.
    /// </summary>
    [CliCommand(Name = "import-linkedin-resume", Description = "Resume a LinkedIn import from the latest or specified run. Args: <connections|inbox> [resume-run-id].")]
    internal sealed class ResumeLinkedInImportCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.ImportLinkedInResumeAsync(arguments, cancellationToken));

    /// <summary>
    /// Runs an incremental LinkedIn import.
    /// </summary>
    [CliCommand(Name = "import-linkedin-incremental", Description = "Import one LinkedIn inbox incrementally from the latest completed run. Args: <inbox> [from-timestamp-utc].")]
    internal sealed class ImportLinkedInIncrementalCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.ImportLinkedInIncrementalAsync(arguments, cancellationToken));

    /// <summary>
    /// Runs a full Microsoft import.
    /// </summary>
    [CliCommand(Name = "import-microsoft", Description = "Import one Microsoft resource directly into raw.db. Args: <contacts|email|calendar> [filter] [select] [start-date-time-utc] [end-date-time-utc]. Calendar defaults to a 20-year window ending today UTC when no start/end override is provided.")]
    internal sealed class ImportMicrosoftCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.ImportMicrosoftAsync(arguments, cancellationToken));

    /// <summary>
    /// Resumes a Microsoft import.
    /// </summary>
    [CliCommand(Name = "import-microsoft-resume", Description = "Resume a Microsoft import from the latest or specified run. Args: <contacts|email|calendar> [resume-run-id].")]
    internal sealed class ResumeMicrosoftImportCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.ImportMicrosoftResumeAsync(arguments, cancellationToken));

    /// <summary>
    /// Runs an incremental Microsoft import.
    /// </summary>
    [CliCommand(Name = "import-microsoft-incremental", Description = "Import Microsoft data incrementally from the latest completed run. Args: <contacts|email|calendar> [from-timestamp-utc].")]
    internal sealed class ImportMicrosoftIncrementalCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.ImportMicrosoftIncrementalAsync(arguments, cancellationToken));

    /// <summary>
    /// Runs the complete conversion.
    /// </summary>
    [CliCommand(Name = "convert", Description = "Run conversion from the raw database into the derived database. Args: none.")]
    internal sealed class ConvertCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.ConvertAsync(arguments, cancellationToken));

    /// <summary>
    /// Runs one Microsoft conversion.
    /// </summary>
    [CliCommand(Name = "convert-microsoft", Description = "Run one Microsoft conversion resource into the derived database. Args: <contacts|email|calendar>.")]
    internal sealed class ConvertMicrosoftCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.ConvertMicrosoftAsync(arguments, cancellationToken));

    /// <summary>
    /// Runs one LinkedIn conversion.
    /// </summary>
    [CliCommand(Name = "convert-linkedin", Description = "Run one LinkedIn conversion resource into the derived database. Args: <connections|inbox>.")]
    internal sealed class ConvertLinkedInCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.ConvertLinkedInAsync(arguments, cancellationToken));

    /// <summary>
    /// Enriches derived interactions.
    /// </summary>
    [CliCommand(Name = "enrich-interactions", Description = "Run refinement on derived interactions. Args: none.")]
    internal sealed class EnrichInteractionsCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.EnrichInteractionsAsync(arguments, cancellationToken));

    /// <summary>
    /// Enriches one derived interaction.
    /// </summary>
    [CliCommand(Name = "enrich-interaction", Description = "Run refinement for one derived interaction id. Args: <interaction-id>.")]
    internal sealed class EnrichInteractionCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.EnrichInteractionAsync(arguments, cancellationToken));

    /// <summary>
    /// Enriches derived contacts.
    /// </summary>
    [CliCommand(Name = "enrich-contacts", Description = "Run refinement on derived contacts. Args: none.")]
    internal sealed class EnrichContactsCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.EnrichContactsAsync(arguments, cancellationToken));

    /// <summary>
    /// Enriches one derived contact.
    /// </summary>
    [CliCommand(Name = "enrich-contact", Description = "Run refinement for one derived contact id. Args: <contact-id>.")]
    internal sealed class EnrichContactCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.EnrichContactAsync(arguments, cancellationToken));

    /// <summary>
    /// Deduplicates derived contacts.
    /// </summary>
    [CliCommand(Name = "deduplicate-contacts", Description = "Run contact deduplication on unresolved derived identities. Args: none.")]
    internal sealed class DeduplicateContactsCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.DeduplicateContactsAsync(arguments, cancellationToken));

    /// <summary>
    /// Deduplicates one unresolved contact identity.
    /// </summary>
    [CliCommand(Name = "deduplicate-contact", Description = "Run contact deduplication for one unresolved derived identity id. Args: <identity-id>.")]
    internal sealed class DeduplicateContactCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.DeduplicateContactAsync(arguments, cancellationToken));

    /// <summary>
    /// Runs contact attribution and rollup.
    /// </summary>
    [CliCommand(Name = "rollup-contacts", Description = "Run contact attribution and contact rollup on eligible contacts. Args: none.")]
    internal sealed class RollupContactsCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.RollupContactsAsync(arguments, cancellationToken));

    /// <summary>
    /// Attributes one derived contact.
    /// </summary>
    [CliCommand(Name = "attribute-contact", Description = "Run contact attribution for one derived contact id. Args: <contact-id>.")]
    internal sealed class AttributeContactCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.AttributeContactAsync(arguments, cancellationToken));

    /// <summary>
    /// Rolls up one derived contact.
    /// </summary>
    [CliCommand(Name = "rollup-contact", Description = "Run contact rollup for one derived contact id. Args: <contact-id>.")]
    internal sealed class RollupContactCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.RollupContactAsync(arguments, cancellationToken));

    /// <summary>
    /// Loads one LinkedIn profile.
    /// </summary>
    [CliCommand(Name = "load-linkedin-profile", Description = "Load one LinkedIn profile through the cache-backed profile client and print the result as JSON. Args: <profile-url>.")]
    internal sealed class LoadLinkedInProfileCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.LoadLinkedInProfileAsync(arguments, cancellationToken));

    /// <summary>
    /// Sends a message to the assistant.
    /// </summary>
    [CliCommand(Name = "assistant", Description = "Send a message to the Evelyn assistant agent and print the response. Args: <question> [conversationId].")]
    internal sealed class AssistantCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.AssistantAsync(arguments, cancellationToken));

    /// <summary>
    /// Runs a configured agent.
    /// </summary>
    [CliCommand(Name = "run-agent", Description = "Run any configured agent by key against a prompt and print the response. Args: <agent-key> <prompt...>.")]
    internal sealed class RunAgentCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.RunAgentAsync(arguments, cancellationToken));

    /// <summary>
    /// Reports database and refinement status.
    /// </summary>
    [CliCommand(Name = "status", Description = "Report status information such as database sizes and refinement queue counts. Args: [refresh-seconds].")]
    internal sealed class StatusCommand() : ArgumentsCommandBase(static (handler, arguments, cancellationToken) => handler.GetStatusAsync(arguments, cancellationToken), disableLogging: true);
}
