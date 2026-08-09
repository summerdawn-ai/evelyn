using Summerdawn.Evelyn.App.Models;

namespace Summerdawn.Evelyn.App.Services;

/// <summary>
/// Normalizes and validates user-entered connection settings for the Evelyn API.
/// </summary>
public sealed class ConnectionSettingsValidator
{
    /// <summary>
    /// Creates normalized connection settings from the supplied raw input.
    /// </summary>
    public ConnectionSettings Create(string baseUrl, string? apiKey)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new InvalidOperationException("Enter the API base URL first.");
        }

        if (!Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException("Enter a valid absolute API URL.");
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException("The API URL must start with http:// or https://.");
        }

        string normalizedBaseUrl = uri.AbsoluteUri.EndsWith("/", StringComparison.Ordinal) ? uri.AbsoluteUri : $"{uri.AbsoluteUri}/";
        string? normalizedApiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();
        return new ConnectionSettings(normalizedBaseUrl, normalizedApiKey);
    }
}
