using System.Net;
using System.Text.RegularExpressions;

using HtmlAgilityPack;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides shared HTML-to-text normalization helpers.
/// </summary>
internal static partial class HtmlHelper
{
    /// <summary>
    /// Extracts normalized plain text from content that may be HTML.
    /// </summary>
    /// <param name="contentType">The source content type.</param>
    /// <param name="content">The source content payload.</param>
    /// <returns>The normalized plain-text content, or <see langword="null"/> when no usable content exists.</returns>
    internal static string? ExtractPlainText(string? contentType, string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        string text = string.Equals(contentType, "html", StringComparison.OrdinalIgnoreCase)
            ? ExtractFromHtml(content)
            : content;

        text = WebUtility.HtmlDecode(text);
        text = CollapseWhitespaceRegex().Replace(text, " ").Trim();
        return text.Length == 0 ? null : text;
    }

    private static string ExtractFromHtml(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var removableNodes = document.DocumentNode.SelectNodes("//script|//style|//noscript");
        if (removableNodes is null)
        {
            return document.DocumentNode.InnerText;
        }

        foreach (var node in removableNodes)
        {
            node.Remove();
        }

        return document.DocumentNode.InnerText;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex CollapseWhitespaceRegex();
}
