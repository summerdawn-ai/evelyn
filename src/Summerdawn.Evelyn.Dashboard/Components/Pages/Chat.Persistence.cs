using System.Text.Json;

using Microsoft.JSInterop;

using Summerdawn.Evelyn.Assistant;

namespace Summerdawn.Evelyn.Dashboard.Components.Pages;

public partial class Chat
{
    private sealed class ChatActivity
    {
        public string Kind { get; set; } = MessageActivityKind;

        public string Text { get; set; } = string.Empty;

        public bool IsUser { get; set; }

        public string? MessageId { get; set; }

        public string? ToolCallId { get; set; }

        public string? ToolCallName { get; set; }

        public string? ToolAgentName { get; set; }

        public string? ToolLabel { get; set; }

        public string? ToolArguments { get; set; }

        public string? ToolResult { get; set; }

        public ContactCardResult? ContactCard { get; set; }

        public bool IsComplete { get; set; }
    }

    private sealed record ReasoningSection(string? Title, string Body);

    private sealed class ConversationState
    {
        public string? ConversationId { get; set; }

        public List<ChatActivity> Messages { get; set; } = [];
    }

    private sealed class DashboardState
    {
        public int ActiveConversationIndex { get; set; }

        public List<ConversationState> Conversations { get; set; } = [];
    }

    private const string StorageKey = "summerdawn.evelyn.dashboard.chat-state.v1";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private async Task LoadStateAsync()
    {
        if (storageModule is null)
        {
            EnsureDefaultConversation();
            return;
        }

        string? payload = await storageModule.InvokeAsync<string?>("loadChatState", StorageKey);
        if (string.IsNullOrWhiteSpace(payload))
        {
            EnsureDefaultConversation();
            return;
        }

        try
        {
            var state = JsonSerializer.Deserialize<DashboardState>(payload, JsonOptions);
            conversations.Clear();
            if (state?.Conversations is not null)
            {
                conversations.AddRange(state.Conversations);
            }

            EnsureDefaultConversation();
            activeConversationIndex = Math.Clamp(state?.ActiveConversationIndex ?? 0, 0, conversations.Count - 1);
        }
        catch (JsonException)
        {
            conversations.Clear();
            EnsureDefaultConversation();
        }
    }

    private void EnsureDefaultConversation()
    {
        if (conversations.Count == 0)
        {
            conversations.Add(new ConversationState());
        }

        activeConversationIndex = Math.Clamp(activeConversationIndex, 0, conversations.Count - 1);
    }

    private async Task SaveStateAsync()
    {
        if (storageModule is null)
        {
            return;
        }

        var state = new DashboardState
        {
            ActiveConversationIndex = conversations.Count == 0 ? 0 : Math.Clamp(activeConversationIndex, 0, conversations.Count - 1),
            Conversations = conversations.Select(conversation => new ConversationState
            {
                ConversationId = conversation.ConversationId,
                Messages = conversation.Messages.ToList(),
            }).ToList(),
        };

        await storageModule.InvokeVoidAsync("saveChatState", StorageKey, JsonSerializer.Serialize(state, JsonOptions));
    }
}
