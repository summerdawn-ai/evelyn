using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Plans how email conversation windows should merge against existing derived windows.
/// </summary>
public static class EmailConversationExtender
{
    private static readonly TimeSpan DefaultMaximumGap = TimeSpan.FromDays(7);

    /// <summary>
    /// Represents one persisted email conversation window in the current planning set.
    /// </summary>
    public sealed class ExistingConversationWindow(string interactionId, string conversationId, DateTimeOffset startedAtUtc, DateTimeOffset endedAtUtc, string sourceReference)
    {
        /// <summary>
        /// Gets the derived interaction id for the existing window.
        /// </summary>
        public string InteractionId { get; } = interactionId;

        /// <summary>
        /// Gets the raw conversation id that owns the window.
        /// </summary>
        public string ConversationId { get; } = conversationId;

        /// <summary>
        /// Gets or sets the first timestamp in the window.
        /// </summary>
        public DateTimeOffset StartedAtUtc { get; set; } = startedAtUtc;

        /// <summary>
        /// Gets or sets the last timestamp in the window.
        /// </summary>
        public DateTimeOffset EndedAtUtc { get; set; } = endedAtUtc;

        /// <summary>
        /// Gets or sets the canonical source reference for the window.
        /// </summary>
        public string SourceReference { get; set; } = sourceReference;
    }

    /// <summary>
    /// Describes the outcome of planning a conversation window.
    /// </summary>
    public sealed record ConversationPlan(ConversationPlanStatus Status, ExistingConversationWindow? Target, SplitEmailConversation? Window);

    /// <summary>
    /// Specifies the action taken for an incoming conversation window.
    /// </summary>
    public enum ConversationPlanStatus
    {
        Create,
        Update,
        Skip,
    }

    /// <summary>
    /// Creates an existing-window snapshot from a persisted interaction.
    /// </summary>
    public static ExistingConversationWindow? TryCreateExistingWindow(InteractionEntity interaction)
    {
        var parsed = SourceReferenceCodec.TryParse(interaction.SourceKind, interaction.SourceReference);
        if (parsed?.ConversationId is null)
        {
            return null;
        }

        var startedAtUtc = ConversionHeuristics.ParseUtcish(parsed.First ?? interaction.StartedAtUtc);
        var endedAtUtc = ConversionHeuristics.ParseUtcish(parsed.Last ?? interaction.EndedAtUtc);
        if (startedAtUtc is null || endedAtUtc is null)
        {
            return null;
        }

        return new ExistingConversationWindow(interaction.Id, parsed.ConversationId, startedAtUtc.Value, endedAtUtc.Value, interaction.SourceReference);
    }

    /// <summary>
    /// Creates an existing-window snapshot from a converted interaction.
    /// </summary>
    public static ExistingConversationWindow CreateExistingWindow(InteractionEntity interaction)
    {
        var startedAtUtc = ConversionHeuristics.ParseUtcish(interaction.StartedAtUtc) ?? throw new InvalidOperationException("Converted email conversations must include a start timestamp.");
        var endedAtUtc = ConversionHeuristics.ParseUtcish(interaction.EndedAtUtc) ?? throw new InvalidOperationException("Converted email conversations must include an end timestamp.");
        var parsed = SourceReferenceCodec.TryParse(interaction.SourceKind, interaction.SourceReference);
        string conversationId = parsed?.ConversationId ?? throw new InvalidOperationException("Converted email conversations must include a conversation id in the source reference.");

        return new ExistingConversationWindow(interaction.Id, conversationId, startedAtUtc, endedAtUtc, interaction.SourceReference);
    }

    /// <summary>
    /// Plans whether the incoming window should create, update, or skip an existing derived interaction.
    /// </summary>
    public static ConversationPlan PlanConversation(SplitEmailConversation conversation, IReadOnlyList<ExistingConversationWindow> existingWindows, TimeSpan? maximumGap = null)
    {
        var effectiveMaximumGap = maximumGap ?? DefaultMaximumGap;
        var newStart = ConversionHeuristics.ParseUtcish(conversation.StartedAtUtc);
        var newEnd = ConversionHeuristics.ParseUtcish(conversation.EndedAtUtc);
        if (newStart is null || newEnd is null)
        {
            // If the incoming window bounds are unparsable, pass the window through unchanged instead of trying to guess how it should merge.
            return new ConversationPlan(ConversationPlanStatus.Create, null, conversation);
        }

        var sameConversation = existingWindows
            .Where(item => string.Equals(item.ConversationId, conversation.ConversationId, StringComparison.Ordinal))
            .OrderBy(item => item.StartedAtUtc)
            .ToList();

        if (sameConversation.Any(item => item.StartedAtUtc == newStart && item.EndedAtUtc == newEnd))
        {
            return new ConversationPlan(ConversationPlanStatus.Skip, null, null);
        }

        var target = sameConversation
            .Where(item => item.StartedAtUtc <= newStart.Value)
            .Where(item => item.EndedAtUtc >= newStart.Value - effectiveMaximumGap)
            .OrderByDescending(item => item.StartedAtUtc)
            .FirstOrDefault();

        var adjustedStart = newStart.Value;
        var adjustedEnd = newEnd.Value;
        if (target is not null)
        {
            adjustedStart = target.StartedAtUtc;
            adjustedEnd = adjustedEnd > target.EndedAtUtc ? adjustedEnd : target.EndedAtUtc;
        }

        var nextLater = sameConversation
            .Where(item => !ReferenceEquals(item, target))
            .Where(item => item.StartedAtUtc > adjustedStart)
            .OrderBy(item => item.StartedAtUtc)
            .FirstOrDefault();
        if (nextLater is not null && nextLater.StartedAtUtc <= adjustedEnd)
        {
            adjustedEnd = nextLater.StartedAtUtc.AddTicks(-1);
        }

        var adjustedWindow = RebuildWindow(conversation, adjustedStart, adjustedEnd);
        if (target is not null && adjustedWindow is not null && target.StartedAtUtc == ConversionHeuristics.ParseUtcish(adjustedWindow.StartedAtUtc)
            && target.EndedAtUtc == ConversionHeuristics.ParseUtcish(adjustedWindow.EndedAtUtc))
        {
            return new ConversationPlan(ConversationPlanStatus.Skip, null, null);
        }

        return adjustedWindow is null
            ? new ConversationPlan(ConversationPlanStatus.Skip, target, null)
            : new ConversationPlan(target is null ? ConversationPlanStatus.Create : ConversationPlanStatus.Update, target, adjustedWindow);
    }

    private static SplitEmailConversation? RebuildWindow(SplitEmailConversation conversation, DateTimeOffset adjustedStart, DateTimeOffset adjustedEnd)
    {
        if (adjustedEnd < adjustedStart)
        {
            return null;
        }

        var filteredMessages = conversation.Messages
            .Where(
                message =>
                {
                    var timestamp = ConversionHeuristics.ParseUtcish(GetSortTimestamp(message));
                    return timestamp is not null && timestamp.Value >= adjustedStart && timestamp.Value <= adjustedEnd;
                })
            .ToArray();
        if (filteredMessages.Length == 0)
        {
            return null;
        }

        string startedAtUtc = adjustedStart.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ");
        string endedAtUtc = adjustedEnd.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ");
        return new SplitEmailConversation(conversation.ConversationId, conversation.WindowSequence, SourceReferenceCodec.EmailConversation(conversation.ConversationId, startedAtUtc, endedAtUtc), startedAtUtc, endedAtUtc, filteredMessages);
    }

    private static string? GetSortTimestamp(EmailMessageRecord message) =>
        message.SentAtUtc ?? message.ReceivedAtUtc ?? message.CreatedAtUtc;
}
