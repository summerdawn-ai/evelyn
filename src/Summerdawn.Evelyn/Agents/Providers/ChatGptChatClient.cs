using System.ClientModel;
using System.ClientModel.Primitives;
using System.Runtime.CompilerServices;
using System.Text.Json;

using Microsoft.Extensions.AI;

using OpenAI.Responses;

namespace Summerdawn.Evelyn.Agents;

#pragma warning disable OPENAI001 // The SDK's Responses bridge is experimental.

/// <summary>
/// Converts agent messages and tools into ChatGPT Responses requests and streams the results back to the agent.
/// </summary>
internal sealed class ChatGptChatClient(string providerName, string model, ResponsesClient client) : IChatClient
{
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        // Plan requests always stream, even when the caller expects one complete response.
        var updates = new List<ChatResponseUpdate>();
        await foreach (var update in GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            updates.Add(update);
        }
        return updates.ToChatResponse();
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var request = CreateRequest(messages, options);
        await using var stream = await StartStreamAsync(request, cancellationToken);
        bool completed = false;
        await foreach (var update in stream.AsChatResponseUpdatesAsync(request, cancellationToken))
        {
            // The SDK can surface an error as chat content or only in the underlying Responses event.
            if (update.Contents.OfType<ErrorContent>().FirstOrDefault() is { } error)
            {
                throw new InvalidOperationException($"ChatGPT error {error.ErrorCode}: {error.Message}");
            }
            if (update.RawRepresentation is StreamingResponseFailedUpdate { Response.Error: { } failure })
            {
                throw new InvalidOperationException($"ChatGPT error {failure.Code}: {failure.Message}");
            }

            // A terminal event can lack error details. Fail the turn before yielding a partial response as complete.
            if (update.RawRepresentation is StreamingResponseFailedUpdate or StreamingResponseIncompleteUpdate)
            {
                throw new InvalidOperationException("The ChatGPT response failed or was incomplete.");
            }
            completed |= update.RawRepresentation is StreamingResponseCompletedUpdate;

            // Evelyn replays local history on the next turn. Never expose an SDK continuation ID to the agent.
            update.ConversationId = null;
            yield return update;
        }

        // A closed stream can mean a dropped connection. Only a completion event makes this turn safe to save.
        if (!completed)
        {
            throw new InvalidOperationException("The ChatGPT stream ended without response.completed.");
        }
    }

    /// <summary>
    /// Starts a streaming Responses request and translates session and plan-limit failures into actionable errors.
    /// </summary>
    private async Task<AsyncStreamingResult<StreamingResponseUpdate>> StartStreamAsync(CreateResponseOptions request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await client.CreateResponseStreamingAsync(request, cancellationToken);
        }
        catch (ClientResultException exception) when (exception.Status == 429)
        {
            var headers = exception.GetRawResponse()?.Headers;
            string retry = headers?.TryGetValue("Retry-After", out string? value) == true ? $" Retry-After: {value}." : string.Empty;
            throw new InvalidOperationException($"ChatGPT usage limit reached.{retry} Check https://chatgpt.com/settings/usage. {exception.Message}", exception);
        }
        catch (ClientResultException exception) when (exception.Status == 401)
        {
            throw new InvalidOperationException($"ChatGPT rejected the session. Run 'evelyn login provider {providerName}' again.", exception);
        }
    }

#pragma warning disable SCME0001 // The SDK has no typed namespace for non-deferred functions or their replay.
    /// <summary>
    /// Builds a stateless ChatGPT request from the conversation history, agent options and available tools.
    /// </summary>
    private CreateResponseOptions CreateRequest(IEnumerable<ChatMessage> messages, ChatOptions? options)
    {
        var request = new CreateResponseOptions { Model = model, Instructions = options?.Instructions, StoredOutputEnabled = false, StreamingEnabled = true };

        // Leave the model's defaults intact unless the caller requested an effort level or a reasoning summary.
        if (options?.Reasoning is { } reasoning && (reasoning.Effort.HasValue || reasoning.Output is ReasoningOutput.Summary or ReasoningOutput.Full))
        {
            request.ReasoningOptions = new ResponseReasoningOptions
            {
                ReasoningEffortLevel = reasoning.Effort switch
                {
                    ReasoningEffort.None => ResponseReasoningEffortLevel.None,
                    ReasoningEffort.Low => ResponseReasoningEffortLevel.Low,
                    ReasoningEffort.Medium => ResponseReasoningEffortLevel.Medium,
                    ReasoningEffort.High => ResponseReasoningEffortLevel.High,
                    ReasoningEffort.ExtraHigh => ResponseReasoningEffortLevel.ExtraHigh,
                    _ => (ResponseReasoningEffortLevel?)null
                },
                ReasoningSummaryVerbosity = reasoning.Output switch
                {
                    ReasoningOutput.Summary => ResponseReasoningSummaryVerbosity.Auto,
                    ReasoningOutput.Full => ResponseReasoningSummaryVerbosity.Detailed,
                    _ => (ResponseReasoningSummaryVerbosity?)null
                }
            };
        }
        if (options?.ResponseFormat is { } format)
        {
            request.TextOptions = new ResponseTextOptions { TextFormat = format.AsOpenAIResponseTextFormat(options) };
        }

        // ChatGPT expects system instructions in developer messages.
        var input = messages.Select(message => message.Role == ChatRole.System ? new ChatMessage(new ChatRole("developer"), message.Text) : message);
        foreach (var item in input.AsOpenAIResponseItems(options))
        {
            // The SDK preserves the call ID but loses the tool namespace. Restore it to match the declaration on replay.
            if (item is FunctionCallResponseItem call)
            {
                call.Patch.Set("$.namespace"u8, "evelyn");
            }
            request.InputItems.Add(item);
        }

        var tools = options?.Tools;
        if (tools is not { Count: > 0 })
        {
            return request;
        }

        // Group local functions under Evelyn's namespace. A hosted-only request needs no namespace.
        var functions = tools.OfType<AIFunctionDeclaration>()
            .Select(tool => ModelReaderWriter.Write(tool.AsOpenAIResponseTool()).ToObjectFromJson<JsonElement>()).ToArray();
        var declarations = new List<object>();
        if (functions.Length > 0)
        {
            declarations.Add(new { type = "namespace", name = "evelyn", description = "Evelyn tools", tools = functions });
        }

        // OpenAI executes web search itself, so its declaration stays outside the local function namespace.
        if (tools.OfType<HostedWebSearchTool>().Any())
        {
            declarations.Add(new { type = "web_search" });
        }

        request.Patch.Set("$.tools"u8, BinaryData.FromObjectAsJson(declarations));
        return request;
    }
#pragma warning restore SCME0001

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose()
    {
        // The provider registry owns the shared HTTP client.
    }
}
