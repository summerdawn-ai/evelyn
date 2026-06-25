using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn;

/// <summary>
/// Applies deterministic, provider-aware conversion filters before participant identities are created.
/// </summary>
public sealed class InteractionFilter(IUserIdentityHelper userIdentityHelper) : IInteractionFilter
{
    private const int LargeAudienceEmailThreshold = 20;
    private static readonly string[] TransactionalEmailSubjectMarkers =
    [
        "account security",
        "credit received",
        "delivered notification",
        "email address has been changed",
        "has been packed",
        "has been partially refunded",
        "order confirmation",
        "order delivered",
        "order shipped",
        "out-for-delivery",
        "out for delivery",
        "payment receipt",
        "tracking number",
    ];

    /// <inheritdoc />
    public InteractionFilterResult Evaluate(InteractionFilterCandidate candidate)
    {
        var result = candidate.InteractionType switch
        {
            InteractionType.EmailConversation => DetectSelfOnlyEmailConversation(candidate)
                ?? DetectTransactionalEmailConversation(candidate)
                ?? DetectAutomatedEmailConversation(candidate)
                ?? DetectLargeAudienceEmailConversation(candidate),
            InteractionType.LinkedInConversation => DetectSponsoredLinkedInConversation(candidate)
                ?? DetectAnonymousLinkedInConversation(candidate),
            _ => null,
        };

        return result ?? InteractionFilterResult.Keep;
    }

    /// <inheritdoc />
    public IReadOnlyList<InteractionFilterParticipant> GetMeaningfulParticipants(InteractionFilterCandidate candidate) => candidate.Participants
        .Where(participant => !IsBlankParticipant(participant))
        .Where(participant => !IsUserParticipant(participant))
        .Where(participant => !IsAutomatedParticipant(participant))
        .Where(participant => !IsAnonymousLinkedInParticipant(candidate.InteractionType, participant))
        .ToArray();

    /// <summary>
    /// Detects alias-to-alias email threads that never involve an external participant.
    /// </summary>
    private InteractionFilterResult? DetectSelfOnlyEmailConversation(InteractionFilterCandidate candidate)
    {
        if (candidate.InteractionType != InteractionType.EmailConversation)
        {
            return null;
        }

        var visibleParticipants = candidate.Participants
            .Where(participant => !IsBlankParticipant(participant))
            .ToArray();
        if (visibleParticipants.Length == 0)
        {
            return null;
        }

        return visibleParticipants.All(IsUserParticipant)
            ? InteractionFilterResult.Filter("Every observed email participant matches the configured user identities.")
            : null;
    }

    /// <summary>
    /// Detects email threads that only contain automated senders or recipients once self aliases are removed.
    /// </summary>
    private InteractionFilterResult? DetectAutomatedEmailConversation(InteractionFilterCandidate candidate)
    {
        if (candidate.InteractionType != InteractionType.EmailConversation)
        {
            return null;
        }

        var nonSelfParticipants = candidate.Participants
            .Where(participant => !IsBlankParticipant(participant))
            .Where(participant => !IsUserParticipant(participant))
            .ToArray();
        if (nonSelfParticipants.Length == 0)
        {
            return null;
        }

        return nonSelfParticipants.All(IsAutomatedParticipant)
            ? InteractionFilterResult.Filter("The email conversation only contains automated participants after removing the configured user identities.")
            : null;
    }

    /// <summary>
    /// Detects transactional system mail that does not look like person-to-person communication even when
    /// the sender address itself is not an obvious <c>noreply</c> mailbox.
    /// </summary>
    private InteractionFilterResult? DetectTransactionalEmailConversation(InteractionFilterCandidate candidate)
    {
        if (candidate.InteractionType != InteractionType.EmailConversation)
        {
            return null;
        }

        string normalizedTitle = ConversionHeuristics.NormalizeText(candidate.Title);
        if (!TransactionalEmailSubjectMarkers.Any(marker => normalizedTitle.Contains(marker, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var nonSelfSenders = candidate.Participants
            .Where(participant => participant.IsSender)
            .Where(participant => !IsBlankParticipant(participant))
            .Where(participant => !IsUserParticipant(participant))
            .ToArray();
        if (nonSelfSenders.Length == 0)
        {
            return null;
        }

        return nonSelfSenders.All(participant => IsAutomatedParticipant(participant) || LooksLikeSingleTokenBrandLabel(participant.Name))
            ? InteractionFilterResult.Filter("The email conversation looks like transactional system mail based on its subject and non-person sender labels.")
            : null;
    }

    /// <summary>
    /// Detects newsletter-like email threads whose audience size is large enough that enrichment is not useful.
    /// </summary>
    private InteractionFilterResult? DetectLargeAudienceEmailConversation(InteractionFilterCandidate candidate)
    {
        if (candidate.InteractionType != InteractionType.EmailConversation)
        {
            return null;
        }

        int distinctMeaningfulParticipants = GetMeaningfulParticipants(candidate)
            .Select(GetParticipantKey)
            .Where(key => key.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        return distinctMeaningfulParticipants > LargeAudienceEmailThreshold
            ? InteractionFilterResult.Filter($"The email conversation has {distinctMeaningfulParticipants} distinct meaningful participants, which looks like a broadcast or newsletter thread.")
            : null;
    }

    /// <summary>
    /// Detects LinkedIn exports that only expose the anonymous <c>LinkedIn Member</c> placeholder.
    /// </summary>
    private InteractionFilterResult? DetectAnonymousLinkedInConversation(InteractionFilterCandidate candidate)
    {
        if (candidate.InteractionType != InteractionType.LinkedInConversation)
        {
            return null;
        }

        var nonSelfParticipants = candidate.Participants
            .Where(participant => !IsBlankParticipant(participant))
            .Where(participant => !IsUserParticipant(participant))
            .ToArray();
        if (nonSelfParticipants.Length == 0)
        {
            return null;
        }

        return nonSelfParticipants.All(participant => IsAnonymousLinkedInParticipant(candidate.InteractionType, participant))
            ? InteractionFilterResult.Filter("The LinkedIn conversation only exposes anonymous 'LinkedIn Member' placeholder participants.")
            : null;
    }

    /// <summary>
    /// Detects LinkedIn inbox threads that the export marks as sponsored rather than interpersonal.
    /// </summary>
    private static InteractionFilterResult? DetectSponsoredLinkedInConversation(InteractionFilterCandidate candidate)
    {
        if (candidate.InteractionType != InteractionType.LinkedInConversation)
        {
            return null;
        }

        string title = ConversionHeuristics.NormalizeText(candidate.Title);
        return title.Contains("sponsored conversation", StringComparison.OrdinalIgnoreCase)
            ? InteractionFilterResult.Filter("The LinkedIn conversation is marked as a sponsored conversation.")
            : null;
    }

    /// <summary>
    /// Detects blank participant shells so they never count as meaningful evidence.
    /// </summary>
    private static bool IsBlankParticipant(InteractionFilterParticipant participant) =>
        (ConversionHeuristics.NormalizeWhitespace(participant.Address) ?? string.Empty).Length == 0
        && (ConversionHeuristics.NormalizeWhitespace(participant.Name) ?? string.Empty).Length == 0
        && (ConversionHeuristics.NormalizeWhitespace(participant.LinkedInProfileUrl) ?? string.Empty).Length == 0;

    /// <summary>
    /// Detects configured self aliases and the one hard-coded LinkedIn self URL that is not yet configurable.
    /// </summary>
    private bool IsUserParticipant(InteractionFilterParticipant participant) =>
        userIdentityHelper.IsUserEmail(participant.Address)
        || userIdentityHelper.IsUserName(participant.Name)
        || (!string.IsNullOrWhiteSpace(participant.LinkedInProfileUrl) && ConversionHeuristics.IsSelf(profileUrl: participant.LinkedInProfileUrl));

    /// <summary>
    /// Detects obviously automated email identities so they do not become contacts or interaction evidence.
    /// </summary>
    private static bool IsAutomatedParticipant(InteractionFilterParticipant participant) =>
        ConversionHeuristics.LooksAutomated(participant.Address, participant.Name);

    /// <summary>
    /// Detects the LinkedIn placeholder identity that has no stable profile URL and no usable human name.
    /// </summary>
    private static bool IsAnonymousLinkedInParticipant(InteractionType interactionType, InteractionFilterParticipant participant) =>
        interactionType == InteractionType.LinkedInConversation
        && (ConversionHeuristics.NormalizeWhitespace(participant.LinkedInProfileUrl) ?? string.Empty).Length == 0
        && string.Equals(ConversionHeuristics.NormalizeName(participant.Name), "linkedin member", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Detects a single-token brand-like label such as GitHub or Temu rather than a full personal name.
    /// </summary>
    private static bool LooksLikeSingleTokenBrandLabel(string? value)
    {
        string normalizedName = ConversionHeuristics.NormalizeName(value);
        if (normalizedName.Length == 0)
        {
            return false;
        }

        string[] tokens = normalizedName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return tokens.Length == 1 && !normalizedName.Contains('\'', StringComparison.Ordinal);
    }

    /// <summary>
    /// Builds the stable participant key used for distinct counts and deterministic grouping.
    /// </summary>
    private static string GetParticipantKey(InteractionFilterParticipant participant)
    {
        string address = (ConversionHeuristics.NormalizeWhitespace(participant.Address) ?? string.Empty).ToLowerInvariant();
        string url = (ConversionHeuristics.NormalizeWhitespace(participant.LinkedInProfileUrl) ?? string.Empty).ToLowerInvariant();
        string name = ConversionHeuristics.NormalizeName(participant.Name);

        if (address.Length > 0)
        {
            return $"email:{address}";
        }

        if (url.Length > 0)
        {
            return $"linkedin:{url}";
        }

        return name.Length == 0 ? string.Empty : $"name:{name}";
    }
}
