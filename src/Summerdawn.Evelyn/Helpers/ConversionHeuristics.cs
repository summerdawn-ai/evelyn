using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides the normalization, matching, and small inference heuristics shared by conversion and refinement.
/// </summary>
internal static class ConversionHeuristics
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

    internal static readonly HashSet<string> NameStopwords = new(StringComparer.OrdinalIgnoreCase)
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

    private static readonly HashSet<string> PostNominalSuffixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "ba",
        "bsc",
        "cfa",
        "drsc",
        "ica",
        "ma",
        "mba",
        "md",
        "mrics",
        "msc",
        "phd",
    };

    /// <summary>
    /// Collapses repeated whitespace and trims the result for stable text comparisons.
    /// </summary>
    public static string NormalizeWhitespace(string? value) =>
        value is null ? string.Empty : Regex.Replace(value, @"\s+", " ").Trim();

    /// <summary>
    /// Normalizes free text for loose phrase matching while preserving word
    /// boundaries better than name normalization alone.
    /// </summary>
    public static string NormalizeText(string? value) =>
        NormalizeName(value).Replace('\'', ' ');

    /// <summary>
    /// Determines whether the supplied text looks like an email address rather than a person name.
    /// </summary>
    public static bool LooksLikeEmailAddress(string? value)
    {
        string normalized = NormalizeWhitespace(value);
        return normalized.Length > 0 &&
            normalized.Contains('@', StringComparison.Ordinal) &&
            !normalized.Contains(' ', StringComparison.Ordinal);
    }

    /// <summary>
    /// Determines whether the supplied text looks like a URL rather than a person name.
    /// </summary>
    public static bool LooksLikeUrl(string? value)
    {
        string normalized = NormalizeWhitespace(value);
        return normalized.Length > 0 &&
            Uri.TryCreate(normalized, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    /// <summary>
    /// Normalizes a human name by removing accents, titles, punctuation noise, and inconsistent whitespace.
    /// </summary>
    public static string NormalizeName(string? value)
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

    /// <summary>
    /// Determines whether the supplied display text looks like a human name rather than an email address or URL.
    /// </summary>
    public static bool LooksLikeHumanDisplayName(string? value)
    {
        string normalized = NormalizeWhitespace(value);
        if (normalized.Length == 0 || LooksLikeEmailAddress(normalized) || LooksLikeUrl(normalized))
        {
            return false;
        }

        string normalizedName = NormalizeName(normalized);
        return normalizedName.Length > 0 && Regex.IsMatch(normalizedName, "[a-z]");
    }

    /// <summary>
    /// Determines whether the supplied display text looks like a multi-part human name suitable for deterministic matching.
    /// </summary>
    public static bool LooksLikeFullName(string? value) =>
        LooksLikeHumanDisplayName(value) && NormalizeName(value).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2;

    /// <summary>
    /// Chooses the stored display name for a provisional dedup-needed contact created from refinement evidence.
    /// </summary>
    public static string NormalizeDedupDisplayName(string? displayName)
    {
        string? candidate = TrimWrappingQuotes(displayName);
        return LooksLikeHumanDisplayName(candidate) ? NormalizeWhitespace(candidate) : string.Empty;
    }

    /// <summary>
    /// Removes common trailing credentials from LinkedIn-export display names while preserving real surname commas.
    /// </summary>
    public static string? CleanLinkedInDisplayName(string? value)
    {
        string normalized = NormalizeWhitespace(value);
        if (normalized.Length == 0)
        {
            return null;
        }

        normalized = NormalizeWhitespace(Regex.Replace(normalized, @"\([^)]*\)", " "));
        string[] segments = normalized
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return null;
        }

        var keptSegments = new List<string> { segments[0] };
        foreach (string segment in segments.Skip(1))
        {
            if (IsPostNominalSuffix(segment))
            {
                continue;
            }

            keptSegments.Add(segment);
        }

        string cleaned = NormalizeWhitespace(string.Join(", ", keptSegments).Trim(',', ' '));
        return cleaned.Length == 0 ? null : cleaned;
    }

    /// <summary>
    /// Determines whether the supplied LLM-suggested contact name is too weak to create a durable contact candidate.
    /// </summary>
    public static bool LooksLikeWeakSuggestedContactName(string? value)
    {
        string normalized = NormalizeWhitespace(value);
        if (!LooksLikeHumanDisplayName(normalized))
        {
            return true;
        }

        string normalizedName = NormalizeName(normalized);
        if (normalizedName.Length <= 1)
        {
            return true;
        }

        return Regex.IsMatch(normalized, @"^[A-Z]{1,3}\d*$");
    }

    /// <summary>
    /// Expands candidate names into normalized lookup keys, including reversed comma-separated forms.
    /// </summary>
    public static string[] NameKeys(params string?[] values)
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

            string[] parts = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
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

    /// <summary>
    /// Produces the normalized value used to index deterministic contact identities by kind.
    /// </summary>
    public static string? IdentityLookupKey(ContactIdentityType identityType, string? value)
    {
        string text = NormalizeWhitespace(value);
        if (text.Length == 0)
        {
            return null;
        }

        return identityType is ContactIdentityType.EmailAddress or ContactIdentityType.LinkedInProfileUrl or ContactIdentityType.OutlookContactId
            ? text.ToLowerInvariant()
            : text;
    }

    /// <summary>
    /// Detects whether a participant reference points back to the user rather than an external contact.
    /// </summary>
    public static bool IsSelf(string? address = null, string? displayName = null, string? profileUrl = null)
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

    /// <summary>
    /// Detects obvious machine-generated senders so they do not become contacts or participation evidence.
    /// </summary>
    public static bool LooksAutomated(string? address, string? displayName)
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

    /// <summary>
    /// Picks the dominant cleaned subject line across a thread-like set of source records.
    /// </summary>
    public static string? SummarizeSubjects(IEnumerable<string?> subjects)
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

    /// <summary>
    /// Parses loose UTC-like timestamps used throughout the raw exports and normalizes them to UTC.
    /// </summary>
    public static DateTimeOffset? ParseUtcish(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return DateTimeOffset.TryParse(value.Replace("Z", "+00:00", StringComparison.Ordinal), out var parsed)
            ? parsed.ToUniversalTime()
            : null;
    }

    /// <summary>
    /// Converts an interaction date range into a short human-readable span in days.
    /// </summary>
    public static string DescribeDaySpan(string? startedAtUtc, string? endedAtUtc)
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

    /// <summary>
    /// Selects the singular or plural word form for a count.
    /// </summary>
    public static string Pluralize(int count, string singular, string? plural = null) =>
        count == 1 ? singular : plural ?? $"{singular}s";

    /// <summary>
    /// Returns the longest non-empty normalized string from a set of candidates.
    /// </summary>
    public static string? BestNonEmpty(params string?[] values)
    {
        string[] cleaned = values
            .Select(NormalizeWhitespace)
            .Where(value => value.Length > 0)
            .ToArray();

        return cleaned.Length == 0 ? null : cleaned.OrderByDescending(value => value.Length).First();
    }

    /// <summary>
    /// Splits a display name into a first token and remaining tail for provisional contact seeding.
    /// </summary>
    public static (string? GivenName, string? FamilyName) SplitDisplayName(string? displayName)
    {
        string normalized = NormalizeWhitespace(TrimWrappingQuotes(displayName));
        if (!LooksLikeHumanDisplayName(normalized))
        {
            return (null, null);
        }

        if (normalized.Contains(',', StringComparison.Ordinal))
        {
            string[] commaParts = normalized.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (commaParts.Length == 2 && commaParts[0].Length > 0 && commaParts[1].Length > 0)
            {
                return (commaParts[1], commaParts[0]);
            }

            return (null, null);
        }

        string[] parts = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1)
        {
            return (parts[0], null);
        }

        return (parts[0], string.Join(' ', parts.Skip(1)));
    }

    /// <summary>
    /// Normalizes a date-only or date-time string to a UTC-midnight timestamp when possible.
    /// </summary>
    public static string? NormalizeDateToUtcMidnight(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateOnly))
        {
            return dateOnly.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        var parsed = ParseUtcish(value);
        return parsed?.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Parses a JSON string array and returns distinct non-empty normalized entries.
    /// </summary>
    public static string[] ParseStringArray(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) is { Length: > 0 } values
                ? values
                    .Select(NormalizeWhitespace)
                    .Where(value => value.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// Extracts distinct email addresses from raw contact payloads.
    /// </summary>
    /// <remarks>
    /// Outlook contact imports persist Graph's raw <c>emailAddresses</c> payload, which is an array of
    /// objects with an <c>address</c> property rather than a plain string array. Keep support for both
    /// shapes so imported raw data and test fixtures convert consistently.
    /// </remarks>
    public static string[] ParseEmailAddresses(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind == JsonValueKind.String)
                {
                    AddEmailSegments(addresses, element.GetString());
                    continue;
                }

                if (element.ValueKind == JsonValueKind.Object
                    && element.TryGetProperty("address", out var addressProperty)
                    && addressProperty.ValueKind == JsonValueKind.String)
                {
                    AddEmailSegments(addresses, addressProperty.GetString());
                }
            }
        }
        catch (JsonException)
        {
            return [];
        }

        return addresses.ToArray();
    }

    /// <summary>
    /// Removes reply/forward prefixes and normalizes whitespace before subject comparison.
    /// </summary>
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

    /// <summary>
    /// Removes diacritics so name matching remains stable across export variants.
    /// </summary>
    private static string StripAccents(string value)
    {
        string normalized = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        foreach (char character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(character);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Determines whether a comma-delimited trailing segment is a credential rather than part of the actual family name.
    /// </summary>
    private static bool IsPostNominalSuffix(string value) =>
        PostNominalSuffixes.Contains(Regex.Replace(StripAccents(value).ToLowerInvariant(), "[^a-z0-9]", string.Empty));

    /// <summary>
    /// Adds one or more normalized email-address segments to the stable result set.
    /// </summary>
    private static void AddEmailSegments(HashSet<string> addresses, string? value)
    {
        foreach (string segment in NormalizeWhitespace(value)
                     .Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                     .Select(part => part.Trim('<', '>', '"', '\'')))
        {
            if (segment.Contains('@', StringComparison.Ordinal))
            {
                addresses.Add(segment);
            }
        }
    }

    /// <summary>
    /// Removes wrapping single or double quotes from a display name when the quotes are part of the source formatting.
    /// </summary>
    private static string? TrimWrappingQuotes(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        string trimmed = value.Trim();
        return trimmed.Length >= 2 &&
            ((trimmed[0] == '\'' && trimmed[^1] == '\'') || (trimmed[0] == '"' && trimmed[^1] == '"'))
            ? trimmed[1..^1].Trim()
            : trimmed;
    }
}
