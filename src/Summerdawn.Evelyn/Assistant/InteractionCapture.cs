using System.Text.Json;
using System.Text.RegularExpressions;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Assistant;

/// <summary>
/// Dispatches a narrowly recognized owner report to a turn-local assistant tool.
/// Unrelated questions continue through the normal agent without a write function.
/// </summary>
public sealed partial class InteractionCapture(IDbContextFactory<EvelynDerivedDbContext> contexts, IInteractionWriteAccess access)
{
    /// <summary>
    /// Represents the exact report and candidates offered in a clarification.
    /// </summary>
    public sealed record Pending(string Report, Dictionary<string, string> Candidates);

    /// <summary>
    /// Represents an ordinary reply and optional AG-UI tool activity.
    /// </summary>
    public sealed record Reply(string Answer, Pending? Clarification = null, FunctionCallContent? Call = null, FunctionResultContent? Result = null);

    /// <summary>
    /// Recognizes lunch reports including unsupported variants that require an explicit refusal.
    /// </summary>
    public static bool IsReport(string text) => LunchIntent().IsMatch(text);

    /// <summary>
    /// Looks up one known participant and invokes the tool only after an unambiguous match.
    /// </summary>
    public async Task<Reply?> TryRunAsync(string message, Pending? pending, CancellationToken cancellationToken)
    {
        string text = message.Trim();
        bool report = IsReport(text);
        if (!report && pending is null)
        {
            return null;
        }

        if (!access.IsOwner)
        {
            return new("Only an authenticated owner can record interactions. Nothing was saved.");
        }

        // Never let a paraphrase strip a second participant, qualification, time or opt-out.
        if (report)
        {
            pending = null;
        }
        string original = pending?.Report ?? text;
        var match = LunchReport().Match(original);
        if (!match.Success || text.Length > 160)
        {
            return new("I can only record a simple lunch with one known contact. Nothing was saved.");
        }

        string name = match.Groups[1].Value;
        if (UnsupportedQualifier().IsMatch(name))
        {
            return new("I can't record a qualified lunch report yet. Nothing was saved.");
        }

        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Compare the projected names in managed code for Unicode case matching on SQLite.
        var contacts = await db.Contacts.Select(c => new { c.Id, c.DisplayName, c.GivenName, c.FamilyName }).ToListAsync(cancellationToken);
        var candidates = contacts.Where(c => Same(c.DisplayName, name) || Same(c.GivenName, name) ||
                Same($"{c.GivenName} {c.FamilyName}".Trim(), name) || Same(c.DisplayName?.Split(' ')[0], name))
            .ToDictionary(c => c.Id, c => c.DisplayName ?? $"{c.GivenName} {c.FamilyName}".Trim());
        if (candidates.Count is 0 or > 8 || candidates.Values.Any(string.IsNullOrWhiteSpace))
        {
            return new("I couldn't identify one known contact. Nothing was saved.");
        }

        // A conflicting alias or unresolved participant is insufficient evidence for a known-contact write.
        var aliases = await db.ContactIdentities.Where(i => i.DisplayName != null).Select(i => new { i.ContactId, i.DisplayName }).ToListAsync(cancellationToken);
        if (aliases.Any(i => (Same(i.DisplayName, name) || Same(i.DisplayName?.Split(' ')[0], name)) &&
            (i.ContactId is null || !candidates.ContainsKey(i.ContactId))))
        {
            return new("Another identity also matches that name. Nothing was saved.");
        }

        if (pending is null && candidates.Count > 1)
        {
            if (candidates.Values.Any(label => !label.Contains(' ')) || candidates.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count() != candidates.Count)
            {
                return new("Multiple contacts share a name. I can't safely tell them apart. Nothing was saved.");
            }
            return new($"Which {name}? Please reply with a full name from this list. {string.Join(", ", candidates.Values.Order())}.",
                new(original, candidates));
        }

        // Recheck the candidate snapshot so a renamed, removed or newly ambiguous contact cannot win by default.
        if (pending is not null)
        {
            if (pending.Candidates.Count != candidates.Count || candidates.Any(c => !pending.Candidates.Contains(c)))
            {
                return new("The contact matches changed. Please repeat the full report. Nothing was saved.");
            }
            string reply = text.EndsWith('.') ? text[..^1] : text;
            candidates = candidates.Where(c => Same(c.Value, reply)).ToDictionary();
            if (candidates.Count != 1)
            {
                return new("I couldn't match that reply to one offered contact. Nothing was saved.");
            }
        }

        var (id, displayName) = candidates.Single();
        string evidence = pending is null ? original : $"{original}\n{text}";
        var tool = RecordInteractionTool.Bind(db, access, id, displayName, evidence);
        var call = new FunctionCallContent(Guid.NewGuid().ToString("N"), tool.Name, new Dictionary<string, object?>());
        var receipt = (JsonElement)(await tool.InvokeAsync(cancellationToken: cancellationToken))!;
        await transaction.CommitAsync(cancellationToken);

        string answer = receipt.GetProperty("status").GetString() == "created"
            ? $"Recorded lunch with {displayName} in Evelyn."
            : "I found a possible matching interaction. I didn't add another lunch.";
        return new(answer, Call: call, Result: new FunctionResultContent(call.CallId, receipt));
    }

    private static bool Same(string? left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\b(?:today|yesterday|tomorrow|again|earlier|and|or|only|maybe)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnsupportedQualifier();

    [GeneratedRegex(@"\A(?:please )?(?:I (?:just )?had|record|log|save|track)\b.*\blunch\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex LunchIntent();

    [GeneratedRegex(@"\AI just had lunch with (\p{L}[\p{L}'’-]*(?: \p{L}[\p{L}'’-]*)?)\.?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LunchReport();
}
