using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Clean;

namespace Summerdawn.Evelyn.Services;

/// <summary>
/// Rebuilds the deterministic clean enrichment projection from the raw database.
/// </summary>
public sealed class EnrichmentBuildService(
    IEvelynCleanRepository repository,
    IOptions<EvelynOptions> options,
    ILogger<EnrichmentBuildService> logger)
{
    /// <summary>
    /// Rebuilds the deterministic clean enrichment projection from the configured raw database.
    /// </summary>
    /// <param name="rawDatabasePath">An optional override for the raw database path.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A summary of the rebuild result.</returns>
    public async Task<DeterministicBuildRunResult> RebuildAsync(
        string? rawDatabasePath = null,
        CancellationToken cancellationToken = default)
    {
        string effectiveRawDatabasePath = rawDatabasePath ?? options.Value.Enrichment.RawDatabasePath;
        var snapshot = await repository.LoadRawEnrichmentSnapshotAsync(
            effectiveRawDatabasePath,
            cancellationToken);

        var builder = new DeterministicEnrichmentProjectionBuilder(DateTimeOffset.UtcNow);
        var buildResult = builder.Build(snapshot);

        await repository.ReplaceDeterministicBuildAsync(buildResult.Projection, cancellationToken);

        logger.LogInformation(
            "Rebuilt deterministic enrichment projection from {RawDatabasePath}: {ContactCount} contact(s), {InteractionCount} interaction(s), {SourceProcessingCount} source row(s)",
            effectiveRawDatabasePath,
            buildResult.ContactCount,
            buildResult.InteractionCount,
            buildResult.SourceProcessingCount);

        return buildResult;
    }
}

/// <summary>
/// Represents a deterministic enrichment rebuild summary.
/// </summary>
public sealed record DeterministicBuildRunResult(
    IReadOnlyDictionary<string, int> Stats,
    int ContactCount,
    int InteractionCount,
    int SourceProcessingCount,
    DeterministicBuildResult Projection);

/// <summary>
/// Builds the in-memory deterministic projection before it is written back to the clean database.
/// </summary>
internal sealed class DeterministicEnrichmentProjectionBuilder(DateTimeOffset now)
{
    private static readonly HashSet<string> SelfEmails = new(StringComparer.OrdinalIgnoreCase)
    {
        "me@singularitopian.com",
        "maverick@elemental.ch",
    };

    private static readonly HashSet<string> SelfLinkedInUrls = new(StringComparer.OrdinalIgnoreCase)
    {
        "https://www.linkedin.com/in/singularitopian",
    };

    private static readonly HashSet<string> SelfNameKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "bjorn",
        "bjorn jarisch",
        "bjoern",
        "bjoern jarisch",
        "bjorn oliver jarisch",
        "bjoern oliver jarisch",
        "singularitopian",
    };

    private static readonly HashSet<string> NameStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "ai",
        "atelier",
        "birthday",
        "brunch",
        "burn",
        "call",
        "coaching",
        "coffee",
        "conversation",
        "dinner",
        "drinks",
        "event",
        "intro",
        "lunch",
        "meeting",
        "party",
        "pride",
        "talk",
        "video",
        "wedding",
        "work",
        "zurich",
        "zuerich",
    };

    private static readonly string[] AutomatedAddressPrefixes =
    [
        "no-reply",
        "noreply",
        "do-not-reply",
        "notification",
        "notifications",
        "notify",
        "newsletter",
    ];

    private static readonly IReadOnlyDictionary<string, string> InterestKeywords =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["ai"] = "AI",
            ["artificial intelligence"] = "AI",
            ["machine learning"] = "AI",
            ["ml"] = "AI",
            ["azure"] = "Azure",
            [".net"] = ".NET",
            ["dotnet"] = ".NET",
            ["data science"] = "Data Science",
            ["data engineer"] = "Data Engineering",
            ["data engineering"] = "Data Engineering",
            ["cybersecurity"] = "Cybersecurity",
            ["security"] = "Security",
            ["recruiting"] = "Recruiting",
            ["recruiter"] = "Recruiting",
            ["talent acquisition"] = "Recruiting",
            ["startup"] = "Startups",
            ["startups"] = "Startups",
            ["founder"] = "Startups",
            ["cycling"] = "Cycling",
            ["bike"] = "Cycling",
            ["music"] = "Music",
            ["london"] = "London",
            ["zurich"] = "Zurich",
        };

    private readonly string currentTimestamp = FormatUtc(now);
    private readonly Dictionary<string, WorkingContact> contacts = [];
    private readonly Dictionary<(string IdentityType, string IdentityValue), string> identityIndex = [];
    private readonly Dictionary<string, HashSet<string>> nameIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> fullNameIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> firstNameIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<ContactInteractionReference>> contactInteractions = [];
    private readonly List<CleanSourceProcessingRecord> sourceProcessingRows = [];
    private readonly List<CleanInteractionRecord> interactionRows = [];
    private readonly List<CleanInteractionContactRecord> interactionContactRows = [];
    private readonly Dictionary<string, int> stats = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Builds the clean projection by seeding contacts, matching source data, and deriving summary fields.
    /// </summary>
    public DeterministicBuildRunResult Build(RawEnrichmentSnapshot snapshot)
    {
        // --- Phase 1: seed the working contact graph from raw sources ---
        LoadContacts(snapshot.Contacts);
        LoadLinkedInConnections(snapshot.LinkedInConnections);
        RebuildMatchingIndexes();

        // --- Phase 2: project raw activities into clean interactions ---
        ProcessLinkedInConversations(snapshot.LinkedInMessages);
        ProcessEmailConversations(snapshot.EmailMessages, snapshot.EmailParticipants);
        ProcessCalendarEvents(snapshot.CalendarEvents, snapshot.CalendarAttendees);

        // --- Phase 3: derive contact-level rollups once all interactions are linked ---
        EnrichContacts();

        var projection = new DeterministicBuildResult(
            contacts.Values
                .OrderBy(contact => contact.ContactId, StringComparer.OrdinalIgnoreCase)
                .Select(ToCleanContactRecord)
                .ToArray(),
            contacts.Values
                .SelectMany(contact => contact.Identities.Values)
                .OrderBy(identity => identity.ContactId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(identity => identity.IdentityType, StringComparer.OrdinalIgnoreCase)
                .ThenBy(identity => identity.IdentityValue, StringComparer.OrdinalIgnoreCase)
                .Select(ToCleanContactIdentityRecord)
                .ToArray(),
            contacts.Values
                .SelectMany(contact => contact.Attributes)
                .OrderBy(attribute => attribute.ContactId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(attribute => attribute.AttributeType, StringComparer.OrdinalIgnoreCase)
                .ThenBy(attribute => attribute.AttributeValue, StringComparer.OrdinalIgnoreCase)
                .Select(ToCleanContactAttributeRecord)
                .ToArray(),
            interactionRows
                .OrderBy(interaction => interaction.InteractionId, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            interactionContactRows
                .OrderBy(link => link.InteractionId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(link => link.ContactId, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            sourceProcessingRows
                .OrderBy(row => row.SourceSystem, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.SourceEntityType, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.SourceEntityId, StringComparer.OrdinalIgnoreCase)
                .ToArray());

        return new DeterministicBuildRunResult(
            new Dictionary<string, int>(stats, StringComparer.OrdinalIgnoreCase),
            contacts.Count,
            interactionRows.Count,
            sourceProcessingRows.Count,
            projection);
    }

    /// <summary>
    /// Seeds working contacts from Outlook contacts and preserves their stable identities and tags.
    /// </summary>
    private void LoadContacts(IReadOnlyList<RawContactRecord> rows)
    {
        foreach (var row in rows)
        {
            string? displayName = BestNonEmpty(row.DisplayName, $"{row.GivenName ?? string.Empty} {row.Surname ?? string.Empty}");
            if (displayName is null)
            {
                IncrementStat("contacts_skipped_without_name");
                continue;
            }

            string contactId = $"outlook:{row.ContactId}";
            string[] tags = ParseStringArray(row.CategoriesJson)
                .Select(NormalizeWhitespace)
                .Where(tag => tag.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var contact = new WorkingContact
            {
                ContactId = contactId,
                DisplayName = displayName,
                GivenName = BestNonEmpty(row.GivenName),
                FamilyName = BestNonEmpty(row.Surname),
                PrimaryCompany = BestNonEmpty(row.CompanyName),
                PrimaryTitle = BestNonEmpty(row.JobTitle),
                Category = InferCategory(displayName, row.JobTitle, row.CompanyName, string.Join(" ", tags)),
                LocationText = null,
                Notes = BestNonEmpty(row.PersonalNotes),
                Summary = null,
                StrengthLabel = null,
                StrengthScore = null,
                CreatedAtUtc = currentTimestamp,
                UpdatedAtUtc = currentTimestamp,
            };

            contact.AnalysisNotes.Add($"Seeded from Outlook contact {row.ContactId}.");
            contact.Sources.Add("outlook");

            AddIdentity(
                contact,
                "outlook_contact_id",
                row.ContactId,
                "outlook",
                isPrimary: true,
                confidence: 1.0,
                "Immutable Outlook contact id.");

            foreach (string address in ParseEmailAddresses(row.EmailAddressesJson))
            {
                AddIdentity(
                    contact,
                    "email_address",
                    address,
                    "outlook",
                    isPrimary: false,
                    confidence: 0.95,
                    "Email address from Outlook contact.");
            }

            foreach (string tag in tags)
            {
                AddAttribute(
                    contact,
                    "tag",
                    tag,
                    "stable",
                    0.9,
                    "Outlook contact category.",
                    null,
                    $"Imported from Outlook categories for {displayName}.");
            }

            contacts[contactId] = contact;
            IncrementStat("contacts_seeded_from_outlook");
        }
    }

    /// <summary>
    /// Merges LinkedIn connections into existing contacts when the match is unique, otherwise creates LinkedIn-only contacts.
    /// </summary>
    private void LoadLinkedInConnections(IReadOnlyList<RawLinkedInConnectionRecord> rows)
    {
        RebuildMatchingIndexes();

        foreach (var row in rows)
        {
            string? fullName = BestNonEmpty(row.FullName, $"{row.FirstName ?? string.Empty} {row.LastName ?? string.Empty}");
            if (fullName is null)
            {
                IncrementStat("linkedin_connections_skipped_without_name");
                continue;
            }

            var candidateIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in NameKeys(fullName, $"{row.FirstName ?? string.Empty} {row.LastName ?? string.Empty}"))
            {
                if (nameIndex.TryGetValue(key, out var matches))
                {
                    candidateIds.UnionWith(matches);
                }
            }

            WorkingContact contact;
            if (candidateIds.Count == 1)
            {
                contact = contacts[candidateIds.Single()];
                contact.AnalysisNotes.Add(
                    $"Merged LinkedIn connection {row.ProfileUrl} by unique normalized full-name match on '{fullName}'.");
                IncrementStat("linkedin_connections_merged");
            }
            else
            {
                string contactId = $"linkedin:{Sha1Short(row.ProfileUrl)}";
                contact = new WorkingContact
                {
                    ContactId = contactId,
                    DisplayName = fullName,
                    GivenName = BestNonEmpty(row.FirstName),
                    FamilyName = BestNonEmpty(row.LastName),
                    PrimaryCompany = BestNonEmpty(row.Company),
                    PrimaryTitle = BestNonEmpty(row.Position),
                    Category = InferCategory(fullName, row.Position, row.Company),
                    LocationText = null,
                    Notes = null,
                    Summary = null,
                    StrengthLabel = null,
                    StrengthScore = null,
                    CreatedAtUtc = currentTimestamp,
                    UpdatedAtUtc = currentTimestamp,
                };

                contact.AnalysisNotes.Add($"Created from unmatched LinkedIn connection {row.ProfileUrl}.");
                contact.Sources.Add("linkedin");
                contacts[contactId] = contact;
                IncrementStat("contacts_created_from_linkedin_only");
            }

            contact.PrimaryCompany = BestNonEmpty(contact.PrimaryCompany, row.Company);
            contact.PrimaryTitle = BestNonEmpty(contact.PrimaryTitle, row.Position);
            contact.Category ??= InferCategory(contact.DisplayName, contact.PrimaryTitle, contact.PrimaryCompany);
            contact.Sources.Add("linkedin");

            AddIdentity(
                contact,
                "linkedin_profile_url",
                row.ProfileUrl,
                "linkedin",
                isPrimary: true,
                confidence: 1.0,
                "LinkedIn profile URL from connections export.");

            if (!string.IsNullOrWhiteSpace(row.EmailAddress))
            {
                AddIdentity(
                    contact,
                    "email_address",
                    row.EmailAddress!,
                    "linkedin",
                    isPrimary: false,
                    confidence: 0.75,
                    "Email address from LinkedIn connections export.");
            }
        }
    }

    /// <summary>
    /// Rebuilds the lookup indexes used for deterministic identity and name matching.
    /// </summary>
    private void RebuildMatchingIndexes()
    {
        identityIndex.Clear();
        nameIndex.Clear();
        fullNameIndex.Clear();
        firstNameIndex.Clear();

        var fullNameCandidates = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var firstNameCandidates = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var contact in contacts.Values)
        {
            foreach (var identity in contact.Identities.Values)
            {
                string? lookupKey = IdentityLookupKey(identity.IdentityType, identity.IdentityValue);
                if (lookupKey is not null)
                {
                    identityIndex[(identity.IdentityType, lookupKey)] = contact.ContactId;
                }
            }

            foreach (string key in NameKeys(contact.DisplayName, $"{contact.GivenName ?? string.Empty} {contact.FamilyName ?? string.Empty}"))
            {
                if (!nameIndex.TryGetValue(key, out var nameMatches))
                {
                    nameMatches = [];
                    nameIndex[key] = nameMatches;
                }

                nameMatches.Add(contact.ContactId);

                if (!fullNameCandidates.TryGetValue(key, out var fullNameMatches))
                {
                    fullNameMatches = [];
                    fullNameCandidates[key] = fullNameMatches;
                }

                fullNameMatches.Add(contact.ContactId);

                string firstToken = key.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
                if (firstToken.Length == 0)
                {
                    continue;
                }

                if (!firstNameCandidates.TryGetValue(firstToken, out var firstNameMatches))
                {
                    firstNameMatches = [];
                    firstNameCandidates[firstToken] = firstNameMatches;
                }

                firstNameMatches.Add(contact.ContactId);
            }
        }

        foreach (var (key, matches) in fullNameCandidates.Where(pair => pair.Value.Count == 1))
        {
            fullNameIndex[key] = matches.Single();
        }

        foreach (var (key, matches) in firstNameCandidates.Where(pair => pair.Value.Count == 1))
        {
            firstNameIndex[key] = matches.Single();
        }
    }

    /// <summary>
    /// Matches a person-like source reference to a known contact using the strongest available evidence first.
    /// </summary>
    private MatchResult? MatchContact(string? address, string? displayName, string? profileUrl = null)
    {
        if (IsSelf(address, displayName, profileUrl))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(profileUrl))
        {
            string? lookupKey = IdentityLookupKey("linkedin_profile_url", profileUrl);
            if (lookupKey is not null &&
                identityIndex.TryGetValue(("linkedin_profile_url", lookupKey), out string? contactId) &&
                contactId is not null)
            {
                return new MatchResult(contactId, 1.0, $"Matched LinkedIn profile URL {profileUrl}.");
            }
        }

        if (!string.IsNullOrWhiteSpace(address))
        {
            string? lookupKey = IdentityLookupKey("email_address", address);
            if (lookupKey is not null &&
                identityIndex.TryGetValue(("email_address", lookupKey), out string? contactId) &&
                contactId is not null)
            {
                return new MatchResult(contactId, 0.98, $"Matched email address {address}.");
            }
        }

        if (!string.IsNullOrWhiteSpace(address) && LooksAutomated(address, displayName))
        {
            return null;
        }

        foreach (string key in NameKeys(displayName))
        {
            if (!nameIndex.TryGetValue(key, out var candidateIds) || candidateIds.Count != 1)
            {
                continue;
            }

            string contactId = candidateIds.Single();
            DerivedIdentity? derivedIdentity = null;
            if (!string.IsNullOrWhiteSpace(address) && !LooksAutomated(address, displayName))
            {
                string? lookupKey = IdentityLookupKey("email_address", address);
                if (lookupKey is not null && !identityIndex.ContainsKey(("email_address", lookupKey)))
                {
                    derivedIdentity = new DerivedIdentity(
                        "email_address",
                        address!,
                        "derived",
                        0.7,
                        $"Derived email identity from unique display-name match on '{displayName}'.");
                }
            }

            return new MatchResult(contactId, 0.75, $"Matched unique normalized name '{displayName}'.", derivedIdentity);
        }

        return null;
    }

    /// <summary>
    /// Groups LinkedIn messages into clean conversation interactions and records how each source row was handled.
    /// </summary>
    private void ProcessLinkedInConversations(IReadOnlyList<RawLinkedInMessageRecord> rows)
    {
        foreach (var group in rows.GroupBy(row => row.ConversationId))
        {
            var messages = group.OrderBy(message => message.SentAtUtc, StringComparer.OrdinalIgnoreCase).ToArray();
            var matched = new Dictionary<string, MatchResult>(StringComparer.OrdinalIgnoreCase);
            var externalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // --- Match senders and recipients across the full conversation ---
            foreach (var message in messages)
            {
                var senderMatch = MatchContact(null, message.FromName, message.SenderProfileUrl);
                if (senderMatch is not null)
                {
                    UpsertBestMatch(matched, senderMatch);
                    if (!string.IsNullOrWhiteSpace(message.FromName))
                    {
                        externalNames.Add(message.FromName);
                    }
                }

                string[] recipientUrls = ParseStringArray(message.RecipientProfileUrlsJson);
                if (recipientUrls.Length > 0)
                {
                    foreach (string recipientUrl in recipientUrls)
                    {
                        var match = MatchContact(null, message.ToName, recipientUrl);
                        if (match is null)
                        {
                            continue;
                        }

                        UpsertBestMatch(matched, match);
                        if (!string.IsNullOrWhiteSpace(message.ToName))
                        {
                            externalNames.Add(message.ToName);
                        }
                    }
                }
                else
                {
                    var recipientMatch = MatchContact(null, message.ToName);
                    if (recipientMatch is not null)
                    {
                        UpsertBestMatch(matched, recipientMatch);
                        if (!string.IsNullOrWhiteSpace(message.ToName))
                        {
                            externalNames.Add(message.ToName);
                        }
                    }
                }
            }

            // --- Convert the matched conversation into one clean interaction or discard it with a reason ---
            string? sourceTitle = SummarizeSubjects(messages.Select(message => message.ConversationTitle ?? message.Subject));

            if (matched.Count == 0)
            {
                RecordSourceProcessing(
                    "linkedin",
                    "linkedin_conversation",
                    group.Key,
                    sourceTitle,
                    "discarded",
                    [],
                    "No contact match from LinkedIn profile URLs or names.");
                IncrementStat("linkedin_conversations_discarded");
                continue;
            }

            string namesText = string.Join(", ", externalNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
            string durationText = DescribeDaySpan(messages[0].SentAtUtc, messages[^1].SentAtUtc);
            string messageText = $"{messages.Length} {Pluralize(messages.Length, "message")}";
            string description = sourceTitle is null
                ? $"LinkedIn conversation with {namesText} across {durationText} and {messageText}"
                : $"LinkedIn conversation '{sourceTitle}' with {namesText} across {durationText} and {messageText}";

            var participants = matched.Values
                .Select(match => new InteractionParticipant(match.ContactId, "participant", match.Confidence, match.Evidence))
                .ToArray();

            string analysisNotes = string.Join(" ", matched.Values.Select(match => match.Evidence));

            RegisterInteraction(
                $"linkedin:{group.Key}",
                "linkedin_conversation",
                description,
                null,
                messages[0].SentAtUtc,
                messages[^1].SentAtUtc,
                null,
                "linkedin",
                "linkedin_conversation",
                group.Key,
                Math.Min(0.98, matched.Values.Max(match => match.Confidence)),
                analysisNotes,
                participants);

            RecordSourceProcessing(
                "linkedin",
                "linkedin_conversation",
                group.Key,
                sourceTitle,
                "created",
                matched.Keys,
                analysisNotes);

            IncrementStat("linkedin_conversations_created");
        }
    }

    /// <summary>
    /// Collapses email threads into relationship interactions while filtering out noisy or transactional conversations.
    /// </summary>
    private void ProcessEmailConversations(
        IReadOnlyList<RawEmailMessageRecord> messages,
        IReadOnlyList<RawEmailParticipantRecord> participants)
    {
        var participantsByMessage = participants
            .GroupBy(participant => participant.MessageId)
            .ToDictionary(group => group.Key, group => group.OrderBy(participant => participant.Ordinal).ToArray(), StringComparer.OrdinalIgnoreCase);

        foreach (var group in messages
            .Where(message => !string.IsNullOrWhiteSpace(message.ConversationId))
            .GroupBy(message => message.ConversationId!, StringComparer.OrdinalIgnoreCase))
        {
            var conversationMessages = group
                .OrderBy(message => message.SentAtUtc ?? message.ReceivedAtUtc ?? message.CreatedAtUtc, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var matched = new Dictionary<string, MatchResult>(StringComparer.OrdinalIgnoreCase);
            var evidence = new List<string>();
            var externalPeopleKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var allExternalEntries = new List<(string? Address, string? DisplayName)>();

            // --- Accumulate the non-self participants and keep the strongest match for each contact ---
            foreach (var message in conversationMessages)
            {
                if (!participantsByMessage.TryGetValue(message.MessageId, out var messageParticipants))
                {
                    continue;
                }

                foreach (var participant in messageParticipants)
                {
                    if (IsSelf(participant.Address, participant.DisplayName))
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(participant.Address) && string.IsNullOrWhiteSpace(participant.DisplayName))
                    {
                        continue;
                    }

                    allExternalEntries.Add((participant.Address, participant.DisplayName));

                    string personish = NormalizeName(participant.DisplayName);
                    if (personish.Length == 0 && !string.IsNullOrWhiteSpace(participant.Address))
                    {
                        personish = participant.Address!.Trim().ToLowerInvariant();
                    }

                    if (personish.Length > 0)
                    {
                        externalPeopleKeys.Add(personish);
                    }

                    var match = MatchContact(participant.Address, participant.DisplayName);
                    if (match is null)
                    {
                        continue;
                    }

                    UpsertBestMatch(matched, match);
                    evidence.Add(match.Evidence);
                    MaybeAddDerivedIdentity(match.ContactId, match.DerivedIdentity);
                }
            }

            // --- Apply the POC-style discard rules before creating a clean interaction ---
            string? subject = SummarizeSubjects(conversationMessages.Select(message => message.Subject));

            if (matched.Count == 0)
            {
                RecordSourceProcessing(
                    "microsoft",
                    "email_conversation",
                    group.Key,
                    subject,
                    "discarded",
                    [],
                    "No matched contacts in email participants.");
                IncrementStat("email_conversations_discarded_no_match");
                continue;
            }

            if (externalPeopleKeys.Count > 5)
            {
                RecordSourceProcessing(
                    "microsoft",
                    "email_conversation",
                    group.Key,
                    subject,
                    "discarded",
                    matched.Keys,
                    $"Too many external participants ({externalPeopleKeys.Count}) for a high-confidence relationship interaction.");
                IncrementStat("email_conversations_discarded_too_many_people");
                continue;
            }

            if (allExternalEntries.All(entry => LooksAutomated(entry.Address, entry.DisplayName)))
            {
                RecordSourceProcessing(
                    "microsoft",
                    "email_conversation",
                    group.Key,
                    subject,
                    "discarded",
                    matched.Keys,
                    "Participants look automated or transactional.");
                IncrementStat("email_conversations_discarded_automated");
                continue;
            }

            // --- Persist the surviving thread as a clean interaction with participant evidence ---
            string? startedAt = conversationMessages[0].SentAtUtc ??
                conversationMessages[0].ReceivedAtUtc ??
                conversationMessages[0].CreatedAtUtc;
            string? endedAt = conversationMessages[^1].SentAtUtc ??
                conversationMessages[^1].ReceivedAtUtc ??
                conversationMessages[^1].CreatedAtUtc;

            string durationText = DescribeDaySpan(startedAt, endedAt);
            string messageText = $"{conversationMessages.Length} {Pluralize(conversationMessages.Length, "message")}";
            string description = subject is null
                ? $"Email conversation across {durationText} and {messageText}"
                : $"Email thread '{subject}' across {durationText} and {messageText}";

            string analysisNotes = $"Matched {matched.Count} contact(s) from email participants. " +
                string.Join(" ", evidence.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(note => note, StringComparer.OrdinalIgnoreCase));

            var participantRows = matched.Values
                .Select(match => new InteractionParticipant(match.ContactId, "participant", match.Confidence, match.Evidence))
                .ToArray();

            RegisterInteraction(
                $"email:{group.Key}",
                "email_conversation",
                description,
                null,
                startedAt,
                endedAt,
                null,
                "microsoft",
                "email_conversation",
                group.Key,
                Math.Min(0.95, matched.Values.Max(match => match.Confidence)),
                analysisNotes,
                participantRows);

            RecordSourceProcessing(
                "microsoft",
                "email_conversation",
                group.Key,
                subject,
                "created",
                matched.Keys,
                analysisNotes);

            IncrementStat("email_conversations_created");
        }
    }

    /// <summary>
    /// Projects calendar events into clean interactions using attendee, organizer, and subject-based matching.
    /// </summary>
    private void ProcessCalendarEvents(
        IReadOnlyList<RawCalendarEventRecord> events,
        IReadOnlyList<RawCalendarAttendeeRecord> attendees)
    {
        var attendeesByEvent = attendees
            .GroupBy(attendee => attendee.EventId)
            .ToDictionary(group => group.Key, group => group.OrderBy(attendee => attendee.Ordinal).ToArray(), StringComparer.OrdinalIgnoreCase);

        foreach (var calendarEvent in events.OrderBy(calendarEvent => calendarEvent.StartAtUtc, StringComparer.OrdinalIgnoreCase))
        {
            if (calendarEvent.IsCancelled)
            {
                RecordSourceProcessing(
                    "microsoft",
                    "calendar_event",
                    calendarEvent.EventId,
                    calendarEvent.Subject,
                    "discarded",
                    [],
                    "Calendar event is cancelled.");
                IncrementStat("calendar_events_discarded_cancelled");
                continue;
            }

            // --- Prefer attendee and organizer matches, then fall back to parsing the event subject ---
            var matched = new Dictionary<string, MatchResult>(StringComparer.OrdinalIgnoreCase);
            var evidence = new List<string>();

            var organizerMatch = MatchContact(calendarEvent.OrganizerAddress, calendarEvent.OrganizerName);
            if (organizerMatch is not null)
            {
                matched[organizerMatch.ContactId] = organizerMatch;
                evidence.Add(organizerMatch.Evidence);
                MaybeAddDerivedIdentity(organizerMatch.ContactId, organizerMatch.DerivedIdentity);
            }

            if (attendeesByEvent.TryGetValue(calendarEvent.EventId, out var eventAttendees))
            {
                foreach (var attendee in eventAttendees)
                {
                    var match = MatchContact(attendee.Address, attendee.DisplayName);
                    if (match is null)
                    {
                        continue;
                    }

                    UpsertBestMatch(matched, match);
                    evidence.Add(match.Evidence);
                    MaybeAddDerivedIdentity(match.ContactId, match.DerivedIdentity);
                }
            }

            // --- Either record the mapped event or explain why it was discarded ---
            if (matched.Count == 0)
            {
                foreach (var subjectMatch in MatchContactsFromCalendarSubject(calendarEvent.Subject))
                {
                    matched[subjectMatch.ContactId] = subjectMatch;
                    evidence.Add(subjectMatch.Evidence);
                }
            }

            if (matched.Count == 0)
            {
                RecordSourceProcessing(
                    "microsoft",
                    "calendar_event",
                    calendarEvent.EventId,
                    calendarEvent.Subject,
                    "discarded",
                    [],
                    "No reliable attendee, organizer, or subject-based contact match.");
                IncrementStat("calendar_events_discarded_no_match");
                continue;
            }

            string description = calendarEvent.Subject is null ? "Event" : $"Event '{calendarEvent.Subject}'";
            string? location = BestNonEmpty(calendarEvent.LocationDisplayName);
            string analysisNotes = string.Join(
                " ",
                evidence.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(note => note, StringComparer.OrdinalIgnoreCase));

            var participantRows = matched.Values
                .Select(match => new InteractionParticipant(match.ContactId, "participant", match.Confidence, match.Evidence))
                .ToArray();

            RegisterInteraction(
                $"calendar:{calendarEvent.EventId}",
                "calendar_event",
                description,
                null,
                calendarEvent.StartAtUtc,
                calendarEvent.EndAtUtc,
                location,
                "microsoft",
                "calendar_event",
                calendarEvent.EventId,
                Math.Min(0.95, matched.Values.Max(match => match.Confidence)),
                analysisNotes,
                participantRows);

            RecordSourceProcessing(
                "microsoft",
                "calendar_event",
                calendarEvent.EventId,
                calendarEvent.Subject,
                "created",
                matched.Keys,
                analysisNotes);

            IncrementStat("calendar_events_created");
        }
    }

    /// <summary>
    /// Extracts candidate contacts from event titles when attendee and organizer data are insufficient.
    /// </summary>
    private IReadOnlyList<MatchResult> MatchContactsFromCalendarSubject(string? subject)
    {
        if (string.IsNullOrWhiteSpace(subject))
        {
            return [];
        }

        string subjectText = NormalizedText(subject);
        var found = new Dictionary<string, MatchResult>(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, contactId) in fullNameIndex)
        {
            if (key.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 2)
            {
                continue;
            }

            if ($" {subjectText} ".Contains($" {key} ", StringComparison.OrdinalIgnoreCase) &&
                !SelfNameKeys.Contains(key))
            {
                found[contactId] = new MatchResult(contactId, 0.82, $"Calendar subject contains full name '{key}'.");
            }
        }

        var patterns = new List<string>();
        var matchWith = Regex.Match(subjectText, @"\bwith\s+(.+)$", RegexOptions.IgnoreCase);
        if (matchWith.Success)
        {
            patterns.Add(matchWith.Groups[1].Value);
        }

        foreach (string separator in new[] { " + ", " - ", " & " })
        {
            if (subjectText.Contains(separator, StringComparison.Ordinal))
            {
                patterns.AddRange(subjectText.Split(separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            }
        }

        foreach (string pattern in patterns)
        {
            string[] tokens = pattern
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(token => !NameStopwords.Contains(token))
                .ToArray();

            if (tokens.Length == 0)
            {
                continue;
            }

            string phrase = string.Join(" ", tokens.Take(4));
            if (fullNameIndex.TryGetValue(phrase, out string? contactId) && !SelfNameKeys.Contains(phrase))
            {
                found.TryAdd(contactId, new MatchResult(contactId, 0.78, $"Calendar subject parsed full-name phrase '{phrase}'."));
                continue;
            }

            string firstName = tokens[0];
            if (firstName.Length >= 3 &&
                firstNameIndex.TryGetValue(firstName, out string? firstNameContactId) &&
                !SelfNameKeys.Contains(firstName))
            {
                found.TryAdd(
                    firstNameContactId,
                    new MatchResult(firstNameContactId, 0.62, $"Calendar subject parsed unique first name '{firstName}'."));
            }
        }

        return found.Values.ToArray();
    }

    /// <summary>
    /// Computes contact-level category, strength, interests, and summary fields from the linked interactions.
    /// </summary>
    private void EnrichContacts()
    {
        foreach (var contact in contacts.Values)
        {
            IReadOnlyList<ContactInteractionReference> interactions =
                contactInteractions.TryGetValue(contact.ContactId, out var linkedInteractions)
                    ? linkedInteractions
                    : [];

            // --- Score the contact using breadth, activity, and recency from the deterministic projection ---
            int interactionCount = interactions.Count;
            int sourceCount = contact.Sources.Count;
            int channelCount = interactions.Select(interaction => interaction.InteractionType).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            string? lastInteraction = interactions
                .Where(interaction => interaction.StartedAtUtc is not null)
                .Select(interaction => interaction.StartedAtUtc)
                .OrderByDescending(value => value, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            double recencyBonus = 0.0;
            if (ParseUtcish(lastInteraction) is DateTimeOffset lastInteractionUtc)
            {
                int ageDays = (DateTimeOffset.UtcNow - lastInteractionUtc).Days;
                if (ageDays <= 90)
                {
                    recencyBonus = 0.2;
                }
                else if (ageDays <= 365)
                {
                    recencyBonus = 0.1;
                }
            }

            double score = Math.Min(
                1.0,
                (sourceCount >= 2 ? 0.15 : 0.0) +
                Math.Min(interactionCount, 10) * 0.05 +
                Math.Min(channelCount, 3) * 0.08 +
                recencyBonus);

            string strengthLabel = score >= 0.7
                ? "strong"
                : score >= 0.35
                    ? "medium"
                    : "weak";

            contact.StrengthScore = Math.Round(score, 3);
            contact.StrengthLabel = strengthLabel;
            contact.UpdatedAtUtc = currentTimestamp;

            string? category = contact.Category ?? InferCategory(contact.DisplayName, contact.PrimaryTitle, contact.PrimaryCompany);
            foreach (var attribute in contact.Attributes.Where(attribute => attribute.AttributeType == "tag"))
            {
                category ??= InferCategory(attribute.AttributeValue);
            }

            contact.Category = category;

            // --- Derive lightweight interest tags from profile fragments and repeated interaction themes ---
            var profileFragments = new List<string?>
            {
                contact.DisplayName,
                contact.PrimaryTitle,
                contact.PrimaryCompany,
            };
            profileFragments.AddRange(
                contact.Attributes
                    .Where(attribute => attribute.AttributeType == "tag")
                    .Select(attribute => attribute.AttributeValue));

            string profileHaystack = NormalizedText(string.Join(" ", profileFragments.Where(fragment => !string.IsNullOrWhiteSpace(fragment))));

            foreach (var (keyword, interest) in InterestKeywords)
            {
                bool keywordInProfile = profileHaystack.Contains(keyword, StringComparison.OrdinalIgnoreCase);
                var keywordInteractions = interactions
                    .Where(interaction => NormalizedText($"{interaction.Description} {interaction.Summary}")
                        .Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                bool keepInterest = keywordInProfile ||
                    keywordInteractions.Length >= 2 ||
                    keywordInteractions.Any(interaction =>
                        interaction.InteractionType == "calendar_event" &&
                        NormalizedText(interaction.Description).Contains(keyword, StringComparison.OrdinalIgnoreCase));

                if (!keepInterest)
                {
                    continue;
                }

                AddAttribute(
                    contact,
                    "interest",
                    interest,
                    "transient",
                    keywordInProfile ? 0.7 : 0.55,
                    "Keyword match across profile fields or repeated interaction titles.",
                    null,
                     $"Derived interest '{interest}' from keyword '{keyword}'.");
            }

            // --- Build a compact summary string for the current deterministic view of the contact ---
            string companySuffix = contact.PrimaryCompany is null ? string.Empty : $" at {contact.PrimaryCompany}";
            string title = contact.PrimaryTitle ?? "Contact";
            var summaryBits = new List<string> { title + companySuffix };
            if (interactionCount > 0)
            {
                summaryBits.Add($"{interactionCount} linked interaction(s)");
            }

            if (contact.Category is not null)
            {
                summaryBits.Add($"category={contact.Category}");
            }

            summaryBits.Add($"strength={contact.StrengthLabel}");
            contact.Summary = string.Join(", ", summaryBits);
        }
    }

    private void RegisterInteraction(
        string interactionId,
        string interactionType,
        string? description,
        string? summary,
        string? startedAtUtc,
        string? endedAtUtc,
        string? locationText,
        string sourceSystem,
        string sourceEntityType,
        string sourceEntityId,
        double confidence,
        string analysisNotes,
        IReadOnlyList<InteractionParticipant> participants)
    {
        interactionRows.Add(
            new CleanInteractionRecord(
                interactionId,
                interactionType,
                description,
                summary,
                startedAtUtc,
                endedAtUtc,
                locationText,
                sourceSystem,
                sourceEntityType,
                sourceEntityId,
                confidence,
                analysisNotes,
                currentTimestamp));

        foreach (var participant in participants)
        {
            interactionContactRows.Add(
                new CleanInteractionContactRecord(
                    interactionId,
                    participant.ContactId,
                    participant.Role,
                    participant.Confidence,
                    participant.Evidence));

            if (!contactInteractions.TryGetValue(participant.ContactId, out var linkedInteractions))
            {
                linkedInteractions = [];
                contactInteractions[participant.ContactId] = linkedInteractions;
            }

            linkedInteractions.Add(
                new ContactInteractionReference(
                    interactionId,
                    interactionType,
                    description ?? string.Empty,
                    summary ?? string.Empty,
                    startedAtUtc,
                    participant.Confidence));
        }
    }

    private void RecordSourceProcessing(
        string sourceSystem,
        string entityType,
        string entityId,
        string? sourceTitle,
        string status,
        IEnumerable<string> matchedContactIds,
        string reason)
    {
        sourceProcessingRows.Add(
            new CleanSourceProcessingRecord(
                sourceSystem,
                entityType,
                entityId,
                sourceTitle,
                status,
                currentTimestamp,
                JsonSerializer.Serialize(matchedContactIds.OrderBy(id => id, StringComparer.OrdinalIgnoreCase)),
                reason));
    }

    private void MaybeAddDerivedIdentity(string contactId, DerivedIdentity? derivedIdentity)
    {
        if (derivedIdentity is null)
        {
            return;
        }

        var contact = contacts[contactId];
        AddIdentity(
            contact,
            derivedIdentity.IdentityType,
            derivedIdentity.IdentityValue,
            derivedIdentity.SourceSystem,
            isPrimary: false,
            derivedIdentity.Confidence,
            derivedIdentity.AnalysisNotes);

        string? lookupKey = IdentityLookupKey(derivedIdentity.IdentityType, derivedIdentity.IdentityValue);
        if (lookupKey is not null)
        {
            identityIndex[(derivedIdentity.IdentityType, lookupKey)] = contactId;
        }
    }

    private void AddIdentity(
        WorkingContact contact,
        string identityType,
        string identityValue,
        string sourceSystem,
        bool isPrimary,
        double confidence,
        string analysisNotes)
    {
        string? lookupKey = IdentityLookupKey(identityType, identityValue);
        if (lookupKey is null)
        {
            return;
        }

        var dictKey = (identityType, lookupKey);
        if (contact.Identities.TryGetValue(dictKey, out var existing))
        {
            existing.IsPrimary |= isPrimary;
            existing.Confidence = Math.Max(existing.Confidence ?? 0.0, confidence);
            if (!string.IsNullOrWhiteSpace(analysisNotes) &&
                !(existing.AnalysisNotes?.Contains(analysisNotes, StringComparison.Ordinal) ?? false))
            {
                existing.AnalysisNotes = $"{existing.AnalysisNotes} {analysisNotes}".Trim();
            }

            return;
        }

        contact.Identities[dictKey] = new WorkingIdentity
        {
            ContactId = contact.ContactId,
            IdentityType = identityType,
            IdentityValue = NormalizeWhitespace(identityValue),
            SourceSystem = sourceSystem,
            IsPrimary = isPrimary,
            Confidence = confidence,
            AnalysisNotes = analysisNotes,
        };
    }

    private void AddAttribute(
        WorkingContact contact,
        string attributeType,
        string attributeValue,
        string attributeStatus,
        double confidence,
        string sourceSummary,
        string? sourceInteractionId,
        string analysisNotes)
    {
        string normalizedValue = NormalizeWhitespace(attributeValue);
        if (normalizedValue.Length == 0)
        {
            return;
        }

        bool exists = contact.Attributes.Any(attribute =>
            attribute.AttributeType.Equals(attributeType, StringComparison.OrdinalIgnoreCase) &&
            attribute.AttributeValue.Equals(normalizedValue, StringComparison.OrdinalIgnoreCase) &&
            attribute.AttributeStatus.Equals(attributeStatus, StringComparison.OrdinalIgnoreCase));

        if (exists)
        {
            return;
        }

        contact.Attributes.Add(
            new WorkingAttribute
            {
                ContactId = contact.ContactId,
                AttributeType = attributeType,
                AttributeValue = normalizedValue,
                AttributeStatus = attributeStatus,
                Confidence = confidence,
                SourceSummary = sourceSummary,
                SourceInteractionId = sourceInteractionId,
                ValidFromUtc = null,
                ValidToUtc = null,
                AnalysisNotes = analysisNotes,
            });
    }

    private static void UpsertBestMatch(IDictionary<string, MatchResult> matched, MatchResult candidate)
    {
        if (!matched.TryGetValue(candidate.ContactId, out var current) ||
            candidate.Confidence > current.Confidence)
        {
            matched[candidate.ContactId] = candidate;
        }
    }

    private static CleanContactRecord ToCleanContactRecord(WorkingContact contact) =>
        new(
            contact.ContactId,
            contact.DisplayName,
            contact.GivenName,
            contact.FamilyName,
            contact.PrimaryCompany,
            contact.PrimaryTitle,
            contact.Category,
            contact.StrengthScore,
            contact.StrengthLabel,
            contact.LocationText,
            contact.Summary,
            string.Join(" ", contact.AnalysisNotes),
            contact.CreatedAtUtc,
            contact.UpdatedAtUtc,
            contact.Notes);

    private static CleanContactIdentityRecord ToCleanContactIdentityRecord(WorkingIdentity identity) =>
        new(
            identity.ContactId,
            identity.IdentityType,
            identity.IdentityValue,
            identity.SourceSystem,
            identity.IsPrimary,
            identity.Confidence,
            identity.AnalysisNotes);

    private static CleanContactAttributeRecord ToCleanContactAttributeRecord(WorkingAttribute attribute) =>
        new(
            attribute.ContactId,
            attribute.AttributeType,
            attribute.AttributeValue,
            attribute.AttributeStatus,
            attribute.Confidence,
            attribute.SourceSummary,
            attribute.SourceInteractionId,
            attribute.ValidFromUtc,
            attribute.ValidToUtc,
            attribute.AnalysisNotes);

    private void IncrementStat(string key) =>
        stats[key] = stats.GetValueOrDefault(key, 0) + 1;

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");

    private static string Sha1Short(string value)
    {
        byte[] bytes = SHA1.HashData(Encoding.UTF8.GetBytes(value));
        return System.Convert.ToHexString(bytes).ToLowerInvariant()[..16];
    }

    private static string NormalizeWhitespace(string? value) =>
        value is null ? string.Empty : Regex.Replace(value, @"\s+", " ").Trim();

    private static string StripAccents(string value)
    {
        string normalized = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        foreach (char character in normalized)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character) !=
                System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                builder.Append(character);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string cleaned = StripAccents(value);
        cleaned = Regex.Replace(cleaned, @"\([^)]*\)", " ");
        cleaned = cleaned.Replace("&", " and ", StringComparison.Ordinal);
        cleaned = cleaned.Replace("’", "'", StringComparison.Ordinal);
        cleaned = cleaned.ToLowerInvariant();

        string[] tokens = Regex.Matches(cleaned, "[a-z0-9']+")
            .Select(match => match.Value)
            .Where(token => token is not ("mr" or "mrs" or "ms" or "dr" or "prof" or "phd" or "mba" or "msc" or "bsc"))
            .ToArray();

        return string.Join(" ", tokens);
    }

    private static string[] NameKeys(params string?[] values)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string? value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            string direct = NormalizeName(value);
            if (direct.Length > 0)
            {
                keys.Add(direct);
            }

            if (!value.Contains(',', StringComparison.Ordinal))
            {
                continue;
            }

            string[] parts = value
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2)
            {
                string reversed = NormalizeName($"{parts[1]} {parts[0]}");
                if (reversed.Length > 0)
                {
                    keys.Add(reversed);
                }
            }
        }

        return keys.ToArray();
    }

    private static string CleanSubject(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string result = value.Trim();
        while (true)
        {
            string updated = Regex.Replace(result, @"^(re|fw|fwd|aw|wg)\s*:\s*", string.Empty, RegexOptions.IgnoreCase);
            if (updated == result)
            {
                break;
            }

            result = updated.Trim();
        }

        return NormalizeWhitespace(result);
    }

    private static string[] ParseStringArray(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(value);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return document.RootElement
                .EnumerateArray()
                .Select(element => element.ValueKind == JsonValueKind.String ? NormalizeWhitespace(element.GetString()) : string.Empty)
                .Where(item => item.Length > 0)
                .ToArray();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string[] ParseEmailAddresses(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(value);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var addresses = new List<string>();
            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind == JsonValueKind.String)
                {
                    string normalized = NormalizeWhitespace(element.GetString());
                    if (normalized.Length > 0)
                    {
                        addresses.Add(normalized);
                    }

                    continue;
                }

                if (element.ValueKind == JsonValueKind.Object &&
                    element.TryGetProperty("address", out var addressElement) &&
                    addressElement.ValueKind == JsonValueKind.String)
                {
                    string normalized = NormalizeWhitespace(addressElement.GetString());
                    if (normalized.Length > 0)
                    {
                        addresses.Add(normalized);
                    }
                }
            }

            return addresses.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string? BestNonEmpty(params string?[] values)
    {
        string[] cleaned = values
            .Select(NormalizeWhitespace)
            .Where(value => value.Length > 0)
            .ToArray();

        return cleaned.Length == 0
            ? null
            : cleaned.OrderByDescending(value => value.Length).First();
    }

    private static string? InferCategory(params string?[] texts)
    {
        string haystack = NormalizedText(string.Join(" ", texts.Where(text => !string.IsNullOrWhiteSpace(text))));
        if (haystack.Length == 0)
        {
            return null;
        }

        if (new[] { "recruit", "talent acquisition", "headhunt", "staffing", "sourc" }.Any(term => haystack.Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            return "recruiter";
        }

        if (new[] { "founder", "co founder", "cofounder", "entrepreneur" }.Any(term => haystack.Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            return "founder";
        }

        if (new[] { "investor", "venture capital", "vc", "board of directors" }.Any(term => haystack.Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            return "investor";
        }

        if (new[] { "engineer", "developer", "architect", "cto", "data scientist", "product owner" }.Any(term => haystack.Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            return "builder";
        }

        return null;
    }

    private static bool IsSelf(string? address = null, string? displayName = null, string? profileUrl = null)
    {
        if (!string.IsNullOrWhiteSpace(address) && SelfEmails.Contains(address.Trim()))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(profileUrl) && SelfLinkedInUrls.Contains(profileUrl.Trim()))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(displayName) && SelfNameKeys.Contains(NormalizeName(displayName));
    }

    private static bool LooksAutomated(string? address, string? displayName)
    {
        string normalizedAddress = address?.Trim().ToLowerInvariant() ?? string.Empty;
        string displayNameKey = NormalizeName(displayName);

        if (normalizedAddress.Length > 0)
        {
            string localPart = normalizedAddress.Split('@', 2)[0];
            if (AutomatedAddressPrefixes.Any(prefix => localPart.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return displayNameKey.Contains("newsletter", StringComparison.OrdinalIgnoreCase) ||
            displayNameKey.Contains("notification", StringComparison.OrdinalIgnoreCase) ||
            displayNameKey.Contains("web form", StringComparison.OrdinalIgnoreCase) ||
            displayNameKey.Contains("webform", StringComparison.OrdinalIgnoreCase);
    }

    private static string? SummarizeSubjects(IEnumerable<string?> subjects)
    {
        string[] cleaned = subjects
            .Select(CleanSubject)
            .Where(subject => subject.Length > 0)
            .ToArray();

        if (cleaned.Length == 0)
        {
            return null;
        }

        return cleaned
            .GroupBy(subject => subject, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .ThenByDescending(group => group.Key.Length)
            .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Key)
            .First();
    }

    private static string NormalizedText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string cleaned = StripAccents(value).ToLowerInvariant();
        cleaned = Regex.Replace(cleaned, @"[^a-z0-9\s\.\-]", " ");
        return NormalizeWhitespace(cleaned);
    }

    private static DateTimeOffset? ParseUtcish(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return DateTimeOffset.TryParse(value.Replace("Z", "+00:00", StringComparison.Ordinal), out var parsed)
            ? parsed.ToUniversalTime()
            : null;
    }

    private static string Pluralize(int count, string singular, string? plural = null) =>
        count == 1 ? singular : plural ?? $"{singular}s";

    private static string DescribeDaySpan(string? startedAtUtc, string? endedAtUtc)
    {
        var started = ParseUtcish(startedAtUtc);
        var ended = ParseUtcish(endedAtUtc);

        if (started is null)
        {
            return "unknown duration";
        }

        if (ended is null || ended < started)
        {
            ended = started;
        }

        int dayCount = (ended.Value.Date - started.Value.Date).Days + 1;
        return $"{dayCount} {Pluralize(dayCount, "day")}";
    }

    private static string? IdentityLookupKey(string identityType, string? value)
    {
        string text = NormalizeWhitespace(value);
        if (text.Length == 0)
        {
            return null;
        }

        return identityType is "email_address" or "linkedin_profile_url" or "outlook_contact_id"
            ? text.ToLowerInvariant()
            : text;
    }

    private sealed class WorkingContact
    {
        public required string ContactId { get; init; }

        public required string DisplayName { get; set; }

        public string? GivenName { get; set; }

        public string? FamilyName { get; set; }

        public string? PrimaryCompany { get; set; }

        public string? PrimaryTitle { get; set; }

        public string? Category { get; set; }

        public double? StrengthScore { get; set; }

        public string? StrengthLabel { get; set; }

        public string? LocationText { get; set; }

        public string? Summary { get; set; }

        public string CreatedAtUtc { get; set; } = string.Empty;

        public string UpdatedAtUtc { get; set; } = string.Empty;

        public string? Notes { get; set; }

        public Dictionary<(string IdentityType, string IdentityValue), WorkingIdentity> Identities { get; } = [];

        public List<WorkingAttribute> Attributes { get; } = [];

        public List<string> AnalysisNotes { get; } = [];

        public HashSet<string> Sources { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class WorkingIdentity
    {
        public required string ContactId { get; init; }

        public required string IdentityType { get; init; }

        public required string IdentityValue { get; init; }

        public string? SourceSystem { get; init; }

        public bool IsPrimary { get; set; }

        public double? Confidence { get; set; }

        public string? AnalysisNotes { get; set; }
    }

    private sealed class WorkingAttribute
    {
        public required string ContactId { get; init; }

        public required string AttributeType { get; init; }

        public required string AttributeValue { get; init; }

        public required string AttributeStatus { get; init; }

        public double? Confidence { get; init; }

        public string? SourceSummary { get; init; }

        public string? SourceInteractionId { get; init; }

        public string? ValidFromUtc { get; init; }

        public string? ValidToUtc { get; init; }

        public string? AnalysisNotes { get; init; }
    }

    private sealed record ContactInteractionReference(
        string InteractionId,
        string InteractionType,
        string Description,
        string Summary,
        string? StartedAtUtc,
        double Confidence);

    private sealed record InteractionParticipant(
        string ContactId,
        string Role,
        double Confidence,
        string Evidence);

    private sealed record DerivedIdentity(
        string IdentityType,
        string IdentityValue,
        string SourceSystem,
        double Confidence,
        string AnalysisNotes);

    private sealed record MatchResult(
        string ContactId,
        double Confidence,
        string Evidence,
        DerivedIdentity? DerivedIdentity = null);
}
