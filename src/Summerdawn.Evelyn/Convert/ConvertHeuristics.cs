using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

using SystemConvert = System.Convert;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Centralizes the normalization, matching, and small inference heuristics shared by convert and enrich.
/// </summary>
internal static class ConvertHeuristics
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
    public static string? IdentityLookupKey(string identityType, string? value)
    {
        string text = NormalizeWhitespace(value);
        if (text.Length == 0)
        {
            return null;
        }

        return identityType is "EmailAddress" or "LinkedInProfileUrl" or "OutlookContactId"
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
            if (AutomatedAddressPrefixes.Any(prefix =>
                localPart.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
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
        string normalized = NormalizeWhitespace(displayName);
        if (normalized.Length == 0)
        {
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
    /// Computes a short stable identifier fragment for deterministic derived IDs.
    /// </summary>
    public static string Sha1Short(string value)
    {
        byte[] bytes = SHA1.HashData(Encoding.UTF8.GetBytes(value));
        return SystemConvert.ToHexString(bytes).ToLowerInvariant()[..16];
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
            return dateOnly.ToDateTime(
                TimeOnly.MinValue, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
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
    /// Extracts distinct email addresses from JSON arrays that may contain comma- or semicolon-separated values.
    /// </summary>
    public static string[] ParseEmailAddresses(string? json) => ParseStringArray(json)
        .SelectMany(
            value => value.Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        .Select(value => value.Trim('<', '>', '"', '\''))
        .Where(value => value.Contains('@', StringComparison.Ordinal))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    /// <summary>
    /// Infers a coarse contact category from name, role, and company hints.
    /// </summary>
    public static string? InferCategory(string? displayName, string? title, string? company)
    {
        string combined = $"{NormalizeWhitespace(
            displayName)} {NormalizeWhitespace(title)} {NormalizeWhitespace(company)}";
        if (Regex.IsMatch(combined, @"\b(ventures?|capital|vc|investor|fund|angel)\b", RegexOptions.IgnoreCase))
        {
            return "Investor";
        }

        if (Regex.IsMatch(combined, @"\b(founder|ceo|cto|co-founder|entrepreneur|startup)\b", RegexOptions.IgnoreCase))
        {
            return "Founder";
        }

        if (Regex.IsMatch(combined, @"\b(doctor|dr\.|professor|research|scientist|phd)\b", RegexOptions.IgnoreCase))
        {
            return "Research";
        }

        return null;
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
            string updated = Regex.Replace(
                result,
                @"^(re|fw|fwd|aw|wg)\s*:\s*",
                string.Empty,
                RegexOptions.IgnoreCase);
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
}
