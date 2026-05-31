using System.Text;
using System.Text.Json;

using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Clean;

namespace Summerdawn.Evelyn.Services;

/// <summary>
/// Runs the LLM-based interaction-summary enrichment pass.
/// </summary>
public sealed class InteractionEnrichmentService(
    IAIAgentFactory factory,
    IEvelynCleanRepository repository,
    IServiceProvider services,
    IOptions<EvelynOptions> options,
    ILogger<InteractionEnrichmentService> logger) : IDisposable
{
    private const string SourceMethod = "llm";
    private const string ProgressAttributeType = "llm_enriched";
    private const int MaxEmailMessages = 10;
    private const int MaxEmailCharactersPerMessage = 255;
    private const int MaxLinkedInMessages = 8;
    private const int MaxLinkedInCharactersPerMessage = 300;

    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.InteractionEnrichment, services));
    private bool disposed;

    /// <summary>
    /// Enriches clean interactions with summaries and reusable topic tags.
    /// </summary>
    /// <param name="rawDatabasePath">An optional override for the raw database path.</param>
    /// <param name="interactionTypes">The interaction types to enrich.</param>
    /// <param name="limit">The maximum number of interactions to enrich.</param>
    /// <param name="dryRun">When true, only prepares prompts and does not persist results.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A summary of the enrichment run.</returns>
    public async Task<InteractionEnrichmentRunResult> EnrichAsync(
        string? rawDatabasePath = null,
        IReadOnlyCollection<string>? interactionTypes = null,
        int? limit = null,
        bool dryRun = false,
        CancellationToken cancellationToken = default)
    {
        string effectiveRawDatabasePath = rawDatabasePath ?? options.Value.Enrichment.RawDatabasePath;
        var effectiveInteractionTypes = interactionTypes is { Count: > 0 }
            ? interactionTypes
            : new[] { "email_conversation", "linkedin_conversation", "calendar_event" };

        var candidates =
            await repository.LoadInteractionEnrichmentCandidatesAsync(
                effectiveInteractionTypes,
                limit,
                cancellationToken);

        // --- Dry runs stop after prompt construction so the caller can inspect the exact agent inputs ---
        if (dryRun)
        {
            var prompts = new List<InteractionPromptPreview>(candidates.Count);
            foreach (var candidate in candidates)
            {
                var source = await repository.LoadInteractionEnrichmentSourceAsync(
                    effectiveRawDatabasePath,
                    candidate.InteractionType,
                    candidate.SourceEntityId,
                    cancellationToken);

                prompts.Add(new InteractionPromptPreview(candidate.InteractionId, BuildUserPrompt(candidate, source)));
            }

            return new InteractionEnrichmentRunResult(0, 0, 0, prompts);
        }

        var agent = await agentLazy.Value;
        int processed = 0;
        int skipped = 0;
        int errors = 0;
        var previews = new List<InteractionPromptPreview>();

        // --- Live runs fetch the raw source context, invoke the agent, and persist usable results ---
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var source = await repository.LoadInteractionEnrichmentSourceAsync(
                effectiveRawDatabasePath,
                candidate.InteractionType,
                candidate.SourceEntityId,
                cancellationToken);

            string prompt = BuildUserPrompt(candidate, source);
            previews.Add(new InteractionPromptPreview(candidate.InteractionId, prompt));

            var session = await agent.CreateSessionAsync(cancellationToken);
            string response = (await agent.RunAsync(prompt, session, options: null, cancellationToken)).Text ?? string.Empty;
            var payload = TryParsePayload(response);

            if (payload is null || (payload.Summary is null && payload.Topics.Count == 0))
            {
                errors++;
                logger.LogWarning("Interaction enrichment returned no usable payload for {InteractionId}", candidate.InteractionId);
                continue;
            }

            await repository.SaveInteractionEnrichmentAsync(
                new InteractionEnrichmentResult(
                    candidate.InteractionId,
                    payload.Summary,
                    payload.Topics,
                    SourceMethod,
                    ProgressAttributeType,
                    DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")),
                cancellationToken);

            processed++;
        }

        logger.LogInformation(
            "Interaction enrichment completed: processed={Processed}, skipped={Skipped}, errors={Errors}",
            processed,
            skipped,
            errors);

        return new InteractionEnrichmentRunResult(processed, skipped, errors, previews);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        if (agentLazy.IsValueCreated && agentLazy.Value.IsCompletedSuccessfully)
        {
            (agentLazy.Value.Result as IDisposable)?.Dispose();
        }
    }

    /// <summary>
    /// Parses the agent response into the constrained enrichment payload expected by the repository.
    /// </summary>
    private static InteractionEnrichmentPayload? TryParsePayload(string rawResponse)
    {
        string trimmed = rawResponse.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            string[] chunks = trimmed.Split("```", StringSplitOptions.RemoveEmptyEntries);
            trimmed = chunks.Length == 0 ? trimmed : chunks[0];
            if (trimmed.StartsWith("json", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed[4..].Trim();
            }
        }

        try
        {
            using var document = JsonDocument.Parse(trimmed);
            var root = document.RootElement;
            string? summary = root.TryGetProperty("summary", out var summaryElement) &&
                summaryElement.ValueKind == JsonValueKind.String
                ? summaryElement.GetString()?.Trim()
                : null;

            var topics = new List<string>();
            if (root.TryGetProperty("topics", out var topicsElement) &&
                topicsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var topicElement in topicsElement.EnumerateArray())
                {
                    if (topicElement.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    string? topic = topicElement.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(topic) &&
                        !topics.Contains(topic, StringComparer.OrdinalIgnoreCase))
                    {
                        topics.Add(topic);
                    }
                }
            }

            return new InteractionEnrichmentPayload(
                string.IsNullOrWhiteSpace(summary) ? null : summary,
                topics);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Builds a compact, human-readable prompt from the clean interaction row plus selected raw source details.
    /// </summary>
    private static string BuildUserPrompt(
        InteractionEnrichmentCandidate candidate,
        InteractionEnrichmentSource source)
    {
        // --- Normalize how people are referred to before composing the prompt body ---
        var promptNames = new List<string?>();
        promptNames.AddRange(candidate.ParticipantNames);
        promptNames.Add(source.OrganizerName);
        promptNames.AddRange(source.EmailMessages.Select(message => message.SenderName ?? message.FromName));
        promptNames.AddRange(source.LinkedInMessages.Select(message => message.FromName));

        var displayNameMap = BuildDisplayNameMap(promptNames);
        string[] displayParticipants = candidate.ParticipantNames
            .Select(name => PreferredDisplayName(name, displayNameMap))
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        string displayOrganizer = PreferredDisplayName(source.OrganizerName, displayNameMap);

        var builder = new StringBuilder();

        // --- Write the common interaction metadata shared by all source types ---
        builder.AppendLine($"Interaction type: {candidate.InteractionType.Replace('_', ' ')}");
        if (displayParticipants.Length > 0)
        {
            builder.AppendLine($"Participants: {string.Join(", ", displayParticipants)}");
            if (displayParticipants.Length == 1)
            {
                builder.AppendLine($"Primary counterpart: {displayParticipants[0]}");
            }
        }

        builder.AppendLine($"Date range: {FormatDateRange(candidate.StartedAtUtc, candidate.EndedAtUtc)}");
        if (!string.IsNullOrWhiteSpace(candidate.Description))
        {
            builder.AppendLine($"Existing description: {candidate.Description}");
        }

        builder.AppendLine("Name preference: Use first names in the summary unless a surname is required to avoid confusion.");

        // --- Append the source-type-specific evidence that the agent should summarize ---
        if (candidate.InteractionType == "email_conversation")
        {
            string? direction = InferDirection(
                SelectEmailMessagesForPrompt(source.EmailMessages),
                candidate.ParticipantNames,
                static message => message.SenderName ?? message.FromName);
            if (direction is not null)
            {
                builder.AppendLine($"Direction: {direction}");
            }

            if (!string.IsNullOrWhiteSpace(source.Subject))
            {
                builder.AppendLine($"Subject: {source.Subject}");
            }

            var messages = SelectEmailMessagesForPrompt(source.EmailMessages);
            if (messages.Count > 0)
            {
                builder.AppendLine($"Message count: {source.EmailMessages.Count}");
                builder.AppendLine("Messages:");
                foreach (var message in messages)
                {
                    string sender = PreferredDisplayName(message.SenderName ?? message.FromName, displayNameMap);
                    string preview = (message.BodyPreview ?? message.BodyContent ?? string.Empty).Trim();
                    if (preview.Length == 0)
                    {
                        continue;
                    }

                    if (preview.Length > MaxEmailCharactersPerMessage)
                    {
                        preview = preview[..MaxEmailCharactersPerMessage];
                    }

                    builder.AppendLine($"  - {sender}: {preview}");
                }
            }
        }
        else if (candidate.InteractionType == "linkedin_conversation")
        {
            string? direction = InferDirection(source.LinkedInMessages, candidate.ParticipantNames, static message => message.FromName);
            if (direction is not null)
            {
                builder.AppendLine($"Direction: {direction}");
            }

            if (!string.IsNullOrWhiteSpace(source.Subject))
            {
                builder.AppendLine($"Subject: {source.Subject}");
            }

            if (source.LinkedInMessages.Count > 0)
            {
                builder.AppendLine($"Message count: {source.LinkedInMessages.Count}");
                builder.AppendLine("Messages:");
                foreach (var message in source.LinkedInMessages.Take(MaxLinkedInMessages))
                {
                    string sender = PreferredDisplayName(message.FromName, displayNameMap);
                    string content = (message.Content ?? string.Empty).Trim();
                    if (content.Length == 0)
                    {
                        continue;
                    }

                    if (content.Length > MaxLinkedInCharactersPerMessage)
                    {
                        content = content[..MaxLinkedInCharactersPerMessage];
                    }

                    builder.AppendLine($"  - {sender}: {content}");
                }
            }
        }
        else if (candidate.InteractionType == "calendar_event")
        {
            string? userRole = InferCalendarUserRole(source.OrganizerName, candidate.ParticipantNames);
            if (userRole is not null)
            {
                builder.AppendLine($"User role: {userRole}");
            }

            if (displayOrganizer.Length > 0)
            {
                builder.AppendLine($"Organizer: {displayOrganizer}");
            }

            if (!string.IsNullOrWhiteSpace(source.Subject))
            {
                builder.AppendLine($"Title: {source.Subject}");
            }

            if (!string.IsNullOrWhiteSpace(source.LocationText ?? candidate.LocationText))
            {
                builder.AppendLine($"Location: {source.LocationText ?? candidate.LocationText}");
            }

            string preview = (source.Body ?? string.Empty).Trim();
            if (preview.Length > 0)
            {
                builder.AppendLine($"Preview: {preview[..Math.Min(preview.Length, MaxEmailCharactersPerMessage)]}");
            }
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Chooses a representative subset of email messages so long threads still fit into the prompt budget.
    /// </summary>
    private static IReadOnlyList<RawEmailMessageRecord> SelectEmailMessagesForPrompt(IReadOnlyList<RawEmailMessageRecord> messages)
    {
        if (messages.Count <= MaxEmailMessages * 2)
        {
            return messages;
        }

        var selected = new List<RawEmailMessageRecord>(MaxEmailMessages * 2);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var message in messages.Take(MaxEmailMessages).Concat(messages.TakeLast(MaxEmailMessages)))
        {
            string key = message.BodyPreview ?? message.BodyContent ?? message.MessageId;
            if (seen.Add(key))
            {
                selected.Add(message);
            }
        }

        return selected;
    }

    private static string FormatDateRange(string? startedAtUtc, string? endedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(startedAtUtc))
        {
            return "unknown date";
        }

        if (string.IsNullOrWhiteSpace(endedAtUtc) || endedAtUtc == startedAtUtc)
        {
            return startedAtUtc[..Math.Min(10, startedAtUtc.Length)];
        }

        return $"{startedAtUtc[..Math.Min(10, startedAtUtc.Length)]} to {endedAtUtc[..Math.Min(10, endedAtUtc.Length)]}";
    }

    /// <summary>
    /// Infers whether the conversation reads as incoming, outgoing, or mixed from the visible sender names.
    /// </summary>
    private static string? InferDirection<TMessage>(
        IEnumerable<TMessage> messages,
        IReadOnlyList<string> participantNames,
        Func<TMessage, string?> senderSelector)
    {
        bool participantSent = false;
        bool userSent = false;

        foreach (var message in messages)
        {
            string? senderName = senderSelector(message);
            if (string.IsNullOrWhiteSpace(senderName))
            {
                continue;
            }

            if (NamesOverlap(senderName, participantNames))
            {
                participantSent = true;
            }
            else
            {
                userSent = true;
            }
        }

        return participantSent && userSent
            ? "mixed"
            : participantSent
                ? "incoming"
                : userSent
                    ? "outgoing"
                    : null;
    }

    private static string? InferCalendarUserRole(string? organizerName, IReadOnlyList<string> participantNames) =>
        string.IsNullOrWhiteSpace(organizerName)
            ? null
            : NamesOverlap(organizerName, participantNames)
                ? "invitee"
                : "organizer";

    /// <summary>
    /// Builds the preferred display form for each known name so prompts use first names when they are unambiguous.
    /// </summary>
    private static Dictionary<string, string> BuildDisplayNameMap(IEnumerable<string?> names)
    {
        var firstNameCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var uniqueNames = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string? name in names)
        {
            string clean = string.Join(" ", (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (clean.Length == 0)
            {
                continue;
            }

            string normalized = NormalizeName(clean);
            if (!seen.Add(normalized))
            {
                continue;
            }

            uniqueNames.Add(clean);
            string firstName = ExtractFirstName(clean);
            if (firstName.Length > 0)
            {
                firstNameCounts[firstName] = firstNameCounts.GetValueOrDefault(firstName, 0) + 1;
            }
        }

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in uniqueNames)
        {
            string firstName = ExtractFirstName(name);
            string display = firstName.Length == 0 || firstNameCounts.GetValueOrDefault(firstName, 0) > 1
                ? name
                : firstName;
            map[NormalizeName(name)] = display;
        }

        return map;
    }

    private static string PreferredDisplayName(string? name, IReadOnlyDictionary<string, string> displayNameMap)
    {
        string clean = string.Join(" ", (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length == 0)
        {
            return string.Empty;
        }

        return displayNameMap.TryGetValue(NormalizeName(clean), out string? preferred)
            ? preferred
            : ExtractFirstName(clean) is { Length: > 0 } firstName
                ? firstName
                : clean;
    }

    /// <summary>
    /// Determines whether two name sets likely refer to the same person after lightweight normalization.
    /// </summary>
    private static bool NamesOverlap(string? name, IEnumerable<string> candidateNames)
    {
        var nameKeys = BuildNameKeys(name);
        if (nameKeys.Count == 0)
        {
            return false;
        }

        var candidateKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string candidate in candidateNames)
        {
            candidateKeys.UnionWith(BuildNameKeys(candidate));
        }

        return nameKeys.Overlaps(candidateKeys);
    }

    private static HashSet<string> BuildNameKeys(string? name)
    {
        string normalized = NormalizeName(name);
        if (normalized.Length == 0)
        {
            return [];
        }

        string[] tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { normalized };
        if (tokens.Length > 0)
        {
            keys.Add(tokens[0]);
            keys.Add(tokens[^1]);
        }

        return keys;
    }

    private static string ExtractFirstName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string compact = string.Join(" ", value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (compact.Contains(',', StringComparison.Ordinal))
        {
            string afterComma = compact.Split(',', 2)[1].Trim();
            if (afterComma.Length > 0)
            {
                return afterComma.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            }
        }

        return compact.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
    }

    private static string NormalizeName(string? value) =>
        value is null
            ? string.Empty
            : string.Join(" ", value.Replace(",", " ", StringComparison.Ordinal)
                .ToLowerInvariant()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private sealed record InteractionEnrichmentPayload(string? Summary, IReadOnlyList<string> Topics);
}

/// <summary>
/// Represents an interaction enrichment run summary.
/// </summary>
public sealed record InteractionEnrichmentRunResult(
    int Processed,
    int Skipped,
    int Errors,
    IReadOnlyList<InteractionPromptPreview> PreparedPrompts);

/// <summary>
/// Represents a prepared prompt for a clean interaction.
/// </summary>
public sealed record InteractionPromptPreview(string InteractionId, string Prompt);
