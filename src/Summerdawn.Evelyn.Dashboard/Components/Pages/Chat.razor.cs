using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

using Summerdawn.Evelyn.Dashboard.Services;

namespace Summerdawn.Evelyn.Dashboard.Components.Pages;

/// <summary>
/// Coordinates the chat page, including requests, browser interactions, and conversation state.
/// </summary>
public partial class Chat
{
    private readonly List<ConversationState> conversations = [];

    private string inputText = string.Empty;
    private bool isThinking;
    private bool hasStreamingAssistantMessage;
    private bool isReady;
    private bool shouldResizeComposer;
    private int activeConversationIndex;
    private string? errorMessage;
    private IJSObjectReference? storageModule;
    private bool showApiKeyPrompt;
    private string apiKeyInput = string.Empty;
    private bool apiKeyVisible;
    private string? apiKeyStatus;
    private ElementReference messagesElement;
    private CancellationTokenSource? queryCancellation;
    private bool keepScrolledToBottom = true;
    private bool showScrollToBottom;
    private bool shouldScrollAfterRender;
    private ElementReference scrollToBottomButton;
    private ElementReference composerElement;
    private ElementReference composerActionButton;
    private int greetingIndex = Random.Shared.Next(3);
    private static readonly string[] Greetings = ["What would you like to explore?", "What do you want to ask Evelyn?", "Where should we begin?"];

    private string CurrentGreeting => Greetings[greetingIndex];

    private bool IsEmptyConversation => conversations.Count == 0
        || activeConversationIndex < 0
        || activeConversationIndex >= conversations.Count
        || conversations[activeConversationIndex].Messages.Count == 0;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            storageModule = await JSRuntime.InvokeAsync<IJSObjectReference>("import", "./chatState.js");
            await storageModule.InvokeVoidAsync("wireComposer", composerElement, composerActionButton);
            await LoadStateAsync();

            // Restore any previously saved API key from session storage.
            string? storedKey = await storageModule.InvokeAsync<string?>("loadApiKey");
            if (!string.IsNullOrWhiteSpace(storedKey))
            {
                ApiClient.SetApiKey(storedKey);
            }

            // Verify access; if denied, show the API key entry prompt.
            bool canAccess = await ApiClient.CheckAsync();
            if (!canAccess)
            {
                showApiKeyPrompt = true;
                StateHasChanged();
                return;
            }

            isReady = true;
            shouldScrollAfterRender = true;
            StateHasChanged();
            return;
        }

        if (storageModule is not null && shouldResizeComposer)
        {
            shouldResizeComposer = false;
            await storageModule.InvokeVoidAsync("resizeComposer", composerElement);
        }

        if (storageModule is not null && shouldScrollAfterRender && keepScrolledToBottom)
        {
            shouldScrollAfterRender = false;
            await storageModule.InvokeVoidAsync("scrollToBottom", messagesElement);
            showScrollToBottom = false;
            await SetScrollButtonVisibilityAsync(false);
        }
    }

    private async Task HandleMessagesScroll()
    {
        if (storageModule is null)
        {
            return;
        }

        bool isAtBottom = await storageModule.InvokeAsync<bool>("isAtBottom", messagesElement);
        bool shouldShowButton = !isAtBottom;
        if (!isAtBottom)
        {
            shouldScrollAfterRender = false;
            await storageModule.InvokeVoidAsync("cancelPendingScroll", messagesElement);
        }

        if (keepScrolledToBottom != isAtBottom || showScrollToBottom != shouldShowButton)
        {
            keepScrolledToBottom = isAtBottom;
            showScrollToBottom = shouldShowButton;
            await SetScrollButtonVisibilityAsync(shouldShowButton);
        }
    }

    private async Task ScrollToBottomAsync()
    {
        keepScrolledToBottom = true;
        showScrollToBottom = false;
        await SetScrollButtonVisibilityAsync(false);
        if (storageModule is not null)
        {
            await storageModule.InvokeVoidAsync("scrollToBottom", messagesElement, "smooth");
        }
    }

    private async Task SetScrollButtonVisibilityAsync(bool isVisible)
    {
        if (storageModule is not null)
        {
            await storageModule.InvokeVoidAsync("setScrollButtonVisibility", scrollToBottomButton, isVisible);
        }
    }

    private async Task HandleApiKeyKeyDown(KeyboardEventArgs e)
    {
        if (e.Key == "Enter")
        {
            await SaveApiKeyAsync();
        }
    }

    private async Task SaveApiKeyAsync()
    {
        ApiClient.SetApiKey(apiKeyInput);
        bool ok = await ApiClient.CheckAsync();
        if (ok)
        {
            if (storageModule is not null)
            {
                await storageModule.InvokeVoidAsync("saveApiKey", apiKeyInput);
            }

            apiKeyStatus = "saved";
            StateHasChanged();
            await Task.Delay(800);
            showApiKeyPrompt = false;
            isReady = true;
            shouldScrollAfterRender = true;
        }
        else
        {
            ApiClient.SetApiKey(null);
            apiKeyStatus = "incorrect";
        }

        StateHasChanged();
    }

    private async Task SendMessage()
    {
        string question = inputText.Trim();
        if (string.IsNullOrWhiteSpace(question) || isThinking || !isReady)
        {
            return;
        }

        var conversation = GetActiveConversation();
        string? conversationId = conversation.ConversationId;

        inputText = string.Empty;
        shouldResizeComposer = true;
        errorMessage = null;
        conversation.Messages.Add(new ChatActivity { Text = question, IsUser = true });
        isThinking = true;
        hasStreamingAssistantMessage = false;
        queryCancellation = new CancellationTokenSource();
        shouldScrollAfterRender = keepScrolledToBottom;

        // Render the user's message and the initial progress state before waiting on the network.
        StateHasChanged();

        try
        {
            var response = await AskWithFallbackAsync(question, conversation, conversationId, UpdateAgentEventAsync, queryCancellation.Token);
            var targetConversation = GetActiveConversation();
            targetConversation.ConversationId = response.ConversationId;
            if (!hasStreamingAssistantMessage && !string.IsNullOrEmpty(response.Answer))
            {
                targetConversation.Messages.Add(new ChatActivity { Text = response.Answer });
            }

            if (response.ConversationId is null)
            {
                conversations.Add(new ConversationState());
                activeConversationIndex = conversations.Count - 1;
            }

            await SaveStateAsync();
        }
        catch (OperationCanceledException) when (queryCancellation?.IsCancellationRequested == true)
        {
            await SaveStateAsync();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "The agent request failed while generating a response.");
            errorMessage = "Evelyn could not complete that response. Please try again.";
            await SaveStateAsync();
        }
        finally
        {
            isThinking = false;
            queryCancellation?.Dispose();
            queryCancellation = null;
            StateHasChanged();
        }
    }

    private Task StopMessage()
    {
        queryCancellation?.Cancel();
        return Task.CompletedTask;
    }

    private async Task StartNewConversation()
    {
        if (isThinking || !isReady)
        {
            return;
        }

        conversations.Clear();
        activeConversationIndex = 0;
        EnsureDefaultConversation();
        inputText = string.Empty;
        shouldResizeComposer = true;
        greetingIndex = (greetingIndex + 1) % Greetings.Length;
        errorMessage = null;
        keepScrolledToBottom = true;
        showScrollToBottom = false;
        shouldScrollAfterRender = true;
        await SetScrollButtonVisibilityAsync(false);
        await SaveStateAsync();
        StateHasChanged();
    }

    private ConversationState GetActiveConversation()
    {
        if (conversations.Count == 0)
        {
            conversations.Add(new ConversationState());
            activeConversationIndex = 0;
        }
        else if (activeConversationIndex < 0 || activeConversationIndex >= conversations.Count)
        {
            activeConversationIndex = conversations.Count - 1;
        }

        return conversations[activeConversationIndex];
    }

    private async Task<EvelynApiClient.AssistantResponse> AskWithFallbackAsync(string question, ConversationState conversation, string? conversationId,
        Func<EvelynApiClient.AgentStreamEvent, Task> eventHandler, CancellationToken cancellationToken)
    {
        try
        {
            return await ApiClient.AskAgentStreamingAsync(question, conversationId, eventHandler, cancellationToken);
        }
        catch (HttpRequestException ex) when (conversationId is not null && IsExpiredConversationError(ex))
        {
            // Provider-managed conversations can expire independently of browser state. Remove the
            // failed turn and retry it in a fresh conversation so the user does not lose the question.
            RemovePartialAssistantActivities(conversation);
            RemoveUnansweredUserMessage(conversation);
            hasStreamingAssistantMessage = false;

            var freshConversation = new ConversationState();
            conversations.Add(freshConversation);
            activeConversationIndex = conversations.Count - 1;
            freshConversation.Messages.Add(new ChatActivity { Text = question, IsUser = true });
            await SaveStateAsync();

            return await ApiClient.AskAgentStreamingAsync(question, eventHandler: eventHandler, cancellationToken: cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        queryCancellation?.Cancel();
        queryCancellation?.Dispose();
        queryCancellation = null;

        if (storageModule is not null)
        {
            await storageModule.InvokeVoidAsync("unwireComposer", composerElement);
            await storageModule.DisposeAsync();
        }
    }
}
