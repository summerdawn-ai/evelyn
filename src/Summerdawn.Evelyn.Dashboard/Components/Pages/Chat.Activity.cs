using System.Text;
using System.Text.Json;

using Markdig;

using Summerdawn.Evelyn.Assistant;
using Summerdawn.Evelyn.Dashboard.Services;

namespace Summerdawn.Evelyn.Dashboard.Components.Pages;

public partial class Chat
{
    private const string MessageActivityKind = "message";
    private const string ToolActivityKind = "tool";
    private const string ReasoningActivityKind = "reasoning";

    private static readonly MarkdownPipeline MarkdownPipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();

    private async Task UpdateAgentEventAsync(EvelynApiClient.AgentStreamEvent streamEvent)
    {
        var conversation = GetActiveConversation();
        if (!string.IsNullOrWhiteSpace(streamEvent.ThreadId))
        {
            conversation.ConversationId = streamEvent.ThreadId;
        }

        switch (streamEvent.Type)
        {
            case "TEXT_MESSAGE_START":
                GetAssistantActivity(conversation, streamEvent.MessageId);
                break;
            case "TEXT_MESSAGE_END":
                MarkAssistantActivityComplete(conversation, streamEvent.MessageId);
                break;
            case "TOOL_CALL_START":
                AddToolActivity(conversation, streamEvent);
                break;
            case "TOOL_CALL_END":
                MarkToolActivityComplete(conversation, streamEvent.ToolCallId);
                break;
            case "TOOL_CALL_ARGS":
                UpdateToolActivityArguments(conversation, streamEvent);
                break;
            case "TOOL_CALL_RESULT":
                UpdateToolActivityResult(conversation, streamEvent);
                break;
            case "REASONING_START":
                break;
            case "REASONING_MESSAGE_START":
                StartReasoningActivity(conversation, streamEvent.MessageId);
                break;
            case "REASONING_MESSAGE_CONTENT" when !string.IsNullOrEmpty(streamEvent.Delta):
                AppendReasoningText(conversation, streamEvent.MessageId, streamEvent.Delta);
                break;
            case "REASONING_MESSAGE_END":
                MarkReasoningActivityComplete(conversation, streamEvent.MessageId);
                break;
            case "REASONING_END":
                MarkOpenReasoningActivitiesComplete(conversation);
                break;
            case "TEXT_MESSAGE_CONTENT" when !string.IsNullOrEmpty(streamEvent.Delta):
                AppendAssistantText(conversation, streamEvent.MessageId, streamEvent.Delta);
                break;
            case "RUN_ERROR":
                Logger.LogError("The agent run failed with code {ErrorCode} and message {ErrorMessage}.", streamEvent.Code, streamEvent.Message);
                errorMessage = "Evelyn could not complete that response. Please try again.";
                break;
        }

        shouldScrollAfterRender = keepScrolledToBottom;
        await InvokeAsync(StateHasChanged);
    }

    private static ChatActivity GetAssistantActivity(ConversationState conversation, string? messageId)
    {
        if (!string.IsNullOrWhiteSpace(messageId))
        {
            var existing = conversation.Messages.LastOrDefault(activity =>
                !activity.IsUser
                && activity.Kind == MessageActivityKind
                && activity.MessageId == messageId);
            if (existing is not null)
            {
                return existing;
            }
        }

        var activity = new ChatActivity
        {
            Kind = MessageActivityKind,
            MessageId = messageId,
        };
        conversation.Messages.Add(activity);
        return activity;
    }

    private static void AppendAssistantText(ConversationState conversation, string? messageId, string delta)
    {
        var activity = GetAssistantActivity(conversation, messageId);
        activity.Text += delta;
    }

    private static ChatActivity StartReasoningActivity(ConversationState conversation, string? messageId)
    {
        if (!string.IsNullOrWhiteSpace(messageId))
        {
            var existing = conversation.Messages.LastOrDefault(activity =>
                activity.Kind == ReasoningActivityKind
                && activity.MessageId == messageId
                && !activity.IsComplete);
            if (existing is not null)
            {
                return existing;
            }
        }

        var activity = new ChatActivity
        {
            Kind = ReasoningActivityKind,
            MessageId = messageId,
        };
        conversation.Messages.Add(activity);
        return activity;
    }

    private static ChatActivity GetCurrentReasoningActivity(ConversationState conversation, string? messageId)
    {
        var existing = string.IsNullOrWhiteSpace(messageId)
            ? conversation.Messages.LastOrDefault(activity => activity.Kind == ReasoningActivityKind && !activity.IsComplete)
            : conversation.Messages.LastOrDefault(activity =>
                activity.Kind == ReasoningActivityKind
                && activity.MessageId == messageId
                && !activity.IsComplete);

        return existing ?? StartReasoningActivity(conversation, messageId);
    }

    private static void AppendReasoningText(ConversationState conversation, string? messageId, string delta)
    {
        var activity = GetCurrentReasoningActivity(conversation, messageId);
        activity.Text += delta;
    }

    private static IReadOnlyList<ReasoningSection> SplitReasoningSections(string text)
    {
        var sections = new List<ReasoningSection>();
        string? title = null;
        var body = new StringBuilder();

        foreach (string line in text.Split(['\r', '\n']))
        {
            string? lineTitle = ExtractReasoningTitle(line.Trim());
            if (lineTitle is not null)
            {
                AddReasoningSection(sections, title, body);
                title = lineTitle;
                body.Clear();
                continue;
            }

            if (body.Length > 0)
            {
                body.Append('\n');
            }

            body.Append(line);
        }

        AddReasoningSection(sections, title, body);
        return sections;
    }

    private static void AddReasoningSection(List<ReasoningSection> sections, string? title, StringBuilder body)
    {
        string bodyText = body.ToString().Trim();
        if (title is not null || bodyText.Length > 0)
        {
            sections.Add(new ReasoningSection(title, bodyText));
        }
    }

    private static string? ExtractReasoningTitle(string line)
    {
        if (line.StartsWith("**", StringComparison.Ordinal) && line.EndsWith("**", StringComparison.Ordinal) && line.Length > 4)
        {
            return line[2..^2].Trim();
        }

        if (line.StartsWith("__", StringComparison.Ordinal) && line.EndsWith("__", StringComparison.Ordinal) && line.Length > 4)
        {
            return line[2..^2].Trim();
        }

        if (line.StartsWith('#'))
        {
            return line.TrimStart('#').Trim();
        }

        return null;
    }

    private static void MarkReasoningActivityComplete(ConversationState conversation, string? messageId)
    {
        var activity = string.IsNullOrWhiteSpace(messageId)
            ? conversation.Messages.LastOrDefault(candidate =>
                candidate.Kind == ReasoningActivityKind && !candidate.IsComplete)
            : FindActivity(conversation, ReasoningActivityKind, messageId);
        if (activity is not null)
        {
            activity.IsComplete = true;
        }
    }

    private static void MarkOpenReasoningActivitiesComplete(ConversationState conversation)
    {
        foreach (var activity in conversation.Messages.Where(activity =>
            activity.Kind == ReasoningActivityKind && !activity.IsComplete))
        {
            activity.IsComplete = true;
        }
    }

    private static void MarkAssistantActivityComplete(ConversationState conversation, string? messageId)
    {
        var activity = FindActivity(conversation, MessageActivityKind, messageId);
        if (activity is not null)
        {
            activity.IsComplete = true;
        }
    }

    private void AddToolActivity(ConversationState conversation, EvelynApiClient.AgentStreamEvent streamEvent)
    {
        // A replayed call must not reserve a second card slot. IDs can be reused in a later turn.
        if (streamEvent.ToolCallName is "get_contact_card" && !string.IsNullOrWhiteSpace(streamEvent.ToolCallId)
            && conversation.Messages.FindLastIndex(activity => activity.ToolCallId == streamEvent.ToolCallId)
                > conversation.Messages.FindLastIndex(activity => activity.IsUser))
        {
            return;
        }

        conversation.Messages.Add(new ChatActivity
        {
            Kind = ToolActivityKind,
            ToolCallId = streamEvent.ToolCallId,
            ToolCallName = streamEvent.ToolCallName,
            ToolAgentName = TryGetToolArgument(streamEvent.Content, "agentName"),
            ToolLabel = GetToolLabel(streamEvent.ToolCallName, streamEvent.Content),
            ToolArguments = streamEvent.Content,
        });
    }

    private static string GetToolLabel(string? toolCallName, string? content)
    {
        if (IsQueryDatabaseTool(toolCallName))
        {
            return "Checking the database...";
        }

        if (toolCallName is "get_contact_card")
        {
            return "Getting contact details...";
        }

        if (toolCallName is "ask_another_agent")
        {
            string? agentName = TryGetToolArgument(content, "agentName");
            return string.IsNullOrWhiteSpace(agentName)
                ? "Asking another agent"
                : $"Asking {agentName}...";
        }

        return "Working on it";
    }

    private static void UpdateToolActivityArguments(ConversationState conversation, EvelynApiClient.AgentStreamEvent streamEvent)
    {
        var activity = FindActivity(conversation, ToolActivityKind, streamEvent.ToolCallId);
        if (activity is null || string.IsNullOrEmpty(streamEvent.Delta))
        {
            return;
        }

        activity.ToolArguments += streamEvent.Delta;
        if (activity.ToolCallName is "ask_another_agent")
        {
            string? agentName = TryGetToolArgument(activity.ToolArguments, "agentName");
            if (!string.IsNullOrWhiteSpace(agentName))
            {
                activity.ToolAgentName = agentName;
                activity.ToolLabel = $"Asking {agentName}...";
            }
        }
    }

    private static string? TryGetToolArgument(string? content, string argumentName)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(content);
            return document.RootElement.TryGetProperty(argumentName, out var value)
                ? value.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void MarkToolActivityComplete(ConversationState conversation, string? toolCallId)
    {
        var activity = FindActivity(conversation, ToolActivityKind, toolCallId);
        if (activity is not null)
        {
            activity.IsComplete = true;
        }
    }

    private static void UpdateToolActivityResult(ConversationState conversation, EvelynApiClient.AgentStreamEvent streamEvent)
    {
        var activity = FindActivity(conversation, ToolActivityKind, streamEvent.ToolCallId);
        if (activity is not null)
        {
            if (activity.ToolCallName is "get_contact_card")
            {
                // Replace the status in its original slot, even if other calls have since completed.
                if (!string.IsNullOrWhiteSpace(streamEvent.ToolCallId))
                {
                    activity.ContactCard ??= ReadContactCard(streamEvent.Content);
                }

                activity.ToolResult = activity.ContactCard is null ? "Contact details unavailable" : null;
                activity.IsComplete = true;
                return;
            }

            activity.ToolResult = IsQueryDatabaseTool(activity.ToolCallName)
                ? "Got database results"
                : activity.ToolCallName is "ask_another_agent"
                    ? GetExternalToolResultLabel(activity, streamEvent.Content)
                    : IsFederationTool(activity.ToolCallName)
                    ? GetFederationToolResultLabel(activity.ToolCallName, streamEvent.Content)
                    : "Completed";
            activity.IsComplete = true;
        }
    }

    private static ContactCardResult? ReadContactCard(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        try
        {
            var card = JsonSerializer.Deserialize<ContactCardResult>(content, JsonOptions);
            return string.IsNullOrWhiteSpace(card?.ContactId) ? null : card;
        }
        catch (JsonException)
        {
            // A failed tool can return plain text. Never display its raw payload.
            return null;
        }
    }

    private static bool IsQueryDatabaseTool(string? toolCallName) => toolCallName is "query_database"
        or "query_database_deduplication"
        or "query_database_attribution"
        or "query_database_federation";

    private static bool IsFederationTool(string? toolCallName) => toolCallName is "list_federation_peers"
        or "list_federation_grants"
        or "create_federation_grant"
        or "update_federation_grant"
        or "delete_federation_grant";

    private static string GetFederationToolResultLabel(string? toolCallName, string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return IsPeerListingTool(toolCallName) ? "Peer listing failed" : "Grant operation failed";
        }

        try
        {
            using var document = JsonDocument.Parse(content);
            return GetFederationToolResultLabel(toolCallName, document.RootElement);
        }
        catch (JsonException)
        {
            return IsPeerListingTool(toolCallName) ? "Peer listing failed" : "Grant operation failed";
        }
    }

    private static string GetFederationToolResultLabel(string? toolCallName, JsonElement content)
    {
        if (content.ValueKind == JsonValueKind.String)
        {
            string? nestedContent = content.GetString();
            if (string.IsNullOrWhiteSpace(nestedContent))
            {
                return IsPeerListingTool(toolCallName) ? "Peer listing failed" : "Grant operation failed";
            }

            try
            {
                using var nestedDocument = JsonDocument.Parse(nestedContent);
                return GetFederationToolResultLabel(toolCallName, nestedDocument.RootElement);
            }
            catch (JsonException)
            {
                return IsPeerListingTool(toolCallName) ? "Peer listing failed" : "Grant operation failed";
            }
        }

        if (content.ValueKind != JsonValueKind.Object || !content.TryGetProperty("operation", out var operationElement))
        {
            return IsPeerListingTool(toolCallName) ? "Peer listing failed" : "Grant operation failed";
        }

        if (IsPeerListingTool(toolCallName))
        {
            return operationElement.ValueKind == JsonValueKind.String && operationElement.GetString() == "listed"
                ? "Sharing peers listed"
                : "Peer listing completed";
        }

        return (operationElement.ValueKind == JsonValueKind.String ? operationElement.GetString() : null) switch
        {
            "listed" => "Share grants retrieved",
            "created" => "Share grant created",
            "updated" => "Share grant updated",
            "deleted" => "Share grant deleted",
            _ => "Share grant operation completed",
        };
    }

    private static bool IsPeerListingTool(string? toolCallName) => toolCallName is "list_federation_peers";

    private static string GetExternalToolResultLabel(ChatActivity activity, string? content)
    {
        string agentDescription = string.IsNullOrWhiteSpace(activity.ToolAgentName)
            ? "another agent"
            : activity.ToolAgentName;

        return IsFailedToolResult(content)
            ? $"Failed to get response from {agentDescription}"
            : $"Got response from {agentDescription}";
    }

    private static bool IsFailedToolResult(string? content)
        => string.IsNullOrWhiteSpace(content)
            || content.TrimStart().StartsWith("Error:", StringComparison.OrdinalIgnoreCase);

    private static ChatActivity? FindActivity(ConversationState conversation, string kind, string? id)
        => conversation.Messages.LastOrDefault(activity =>
            activity.Kind == kind
            && ((kind == MessageActivityKind && activity.MessageId == id)
                || (kind == ToolActivityKind && activity.ToolCallId == id)
                || (kind == ReasoningActivityKind && activity.MessageId == id)));

    private static void RemovePartialAssistantActivities(ConversationState conversation)
    {
        int lastUserIndex = conversation.Messages.FindLastIndex(activity => activity.IsUser);
        if (lastUserIndex >= 0 && lastUserIndex < conversation.Messages.Count - 1)
        {
            conversation.Messages.RemoveRange(lastUserIndex + 1, conversation.Messages.Count - lastUserIndex - 1);
        }
    }

    private static void RemoveUnansweredUserMessage(ConversationState conversation)
    {
        if (conversation.Messages.Count == 0)
        {
            return;
        }

        int lastMessageIndex = conversation.Messages.Count - 1;
        if (!conversation.Messages[lastMessageIndex].IsUser)
        {
            return;
        }

        conversation.Messages.RemoveAt(lastMessageIndex);
    }

    private static string RenderMarkdown(string text)
        => Markdown.ToHtml(text, MarkdownPipeline);

}
