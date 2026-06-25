using System.Text.RegularExpressions;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides heuristics for classifying likely identity-like values.
/// </summary>
public static class IdentityHeuristics
{
    /// <summary>
    /// Determines whether the supplied text looks like an email address rather than a person name.
    /// </summary>
    public static bool LooksLikeEmailAddress(string? value)
    {
        string normalized = NormalizeWhitespace(value) ?? string.Empty;
        return normalized.Length > 0 &&
            normalized.Contains('@', StringComparison.Ordinal) &&
            !normalized.Contains(' ', StringComparison.Ordinal);
    }

    /// <summary>
    /// Determines whether the supplied text looks like a URL rather than a person name.
    /// </summary>
    public static bool LooksLikeUrl(string? value)
    {
        string normalized = NormalizeWhitespace(value) ?? string.Empty;
        return normalized.Length > 0 &&
            Uri.TryCreate(normalized, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    /// <summary>
    /// Determines whether the supplied display text looks like a human name rather than an email address or URL.
    /// </summary>
    public static bool LooksLikeHumanDisplayName(string? value)
    {
        string normalized = NormalizeWhitespace(value) ?? string.Empty;
        if (normalized.Length == 0 || LooksLikeEmailAddress(normalized) || LooksLikeUrl(normalized))
        {
            return false;
        }

        string normalizedName = ConversionHeuristics.NormalizeName(normalized);
        return normalizedName.Length > 0 && Regex.IsMatch(normalizedName, "[a-z]");
    }

    /// <summary>
    /// Determines whether the supplied LLM-suggested contact name is too weak to create a durable contact candidate.
    /// </summary>
    public static bool LooksLikeWeakSuggestedContactName(string? value)
    {
        string normalized = NormalizeWhitespace(value) ?? string.Empty;
        if (!LooksLikeHumanDisplayName(normalized))
        {
            return true;
        }

        string normalizedName = ConversionHeuristics.NormalizeName(normalized);
        if (normalizedName.Length <= 1)
        {
            return true;
        }

        return Regex.IsMatch(normalized, @"^[A-Z]{1,3}\d*$");
    }

    /// <summary>
    /// Determines whether the supplied sender looks like automated mail rather than a person.
    /// </summary>
    public static bool LooksAutomated(string? address, string? displayName)
    {
        string normalizedAddress = address?.Trim().ToLowerInvariant() ?? string.Empty;
        string displayNameKey = ConversionHeuristics.NormalizeName(displayName);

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
}
