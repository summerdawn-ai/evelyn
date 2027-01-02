import type { AgentEvent } from "./api";

// Keep the v1 JSON names and nullable IDs written by the WebAssembly client.
export interface Activity {
    kind: "message" | "reasoning" | "tool";
    text: string;
    isUser?: boolean;
    isComplete?: boolean;
    messageId?: string | null;
    toolCallId?: string | null;
    toolCallName?: string;
    toolAgentName?: string;
    toolLabel?: string;
    toolArguments?: string;
    toolResult?: string;
}

export interface Conversation {
    conversationId?: string | null;
    messages: Activity[];
}

const storage = "summerdawn.evelyn.dashboard.chat-state.v1";

export function emptyState() {
    return { activeConversationIndex: 0, conversations: [{ messages: [] } as Conversation] };
}

export function restore() {
    try {
        const state: ReturnType<typeof emptyState> = JSON.parse(localStorage.getItem(storage) ?? "null");
        if (Array.isArray(state?.conversations) && state.conversations.length &&
            state.conversations.every(c => Array.isArray(c.messages) && c.messages.every(m => typeof m.text === "string"))) {
            const index = Number.isInteger(state.activeConversationIndex) ? state.activeConversationIndex : 0;
            state.activeConversationIndex = Math.min(state.conversations.length - 1, Math.max(0, index));
            return state;
        }
    } catch {
        // Malformed or inaccessible browser storage should not prevent a new chat.
    }
    return emptyState();
}

export function save(state: ReturnType<typeof emptyState>) {
    localStorage.setItem(storage, JSON.stringify(state));
}

const queries = new Set(["query_database", "query_database_deduplication", "query_database_attribution", "query_database_federation"]);
const grants = new Set(["list_federation_grants", "create_federation_grant", "update_federation_grant", "delete_federation_grant"]);

function parseContent(content: unknown) {
    try {
        // Tool results may arrive as objects, JSON strings or JSON-encoded strings.
        while (typeof content === "string") content = JSON.parse(content);
        if (content && typeof content === "object") return content as Record<string, unknown>;
    } catch {
        // An argument delta may still be incomplete.
    }
}

function toolLabel(tool: Activity) {
    if (queries.has(tool.toolCallName ?? "")) return "Checking the database...";
    if (tool.toolCallName !== "ask_another_agent") return "Working on it";
    const name = parseContent(tool.toolArguments)?.agentName;
    if (typeof name === "string" && name.trim()) tool.toolAgentName = name;
    return tool.toolAgentName ? `Asking ${tool.toolAgentName}...` : "Asking another agent";
}

function resultLabel(tool: Activity, content: unknown) {
    const name = tool.toolCallName ?? "";
    if (queries.has(name)) return "Got database results";
    if (name === "ask_another_agent") {
        const failed = content == null || (typeof content === "string" && (!content.trim() || /^\s*error:/i.test(content)));
        return `${failed ? "Failed to get" : "Got"} response from ${tool.toolAgentName || "another agent"}`;
    }
    if (name !== "list_federation_peers" && !grants.has(name)) return "Completed";
    const operation = parseContent(content)?.operation;
    if (name === "list_federation_peers") {
        if (operation === undefined) return "Peer listing failed";
        return operation === "listed" ? "Sharing peers listed" : "Peer listing completed";
    }
    switch (operation) {
        case undefined: return "Grant operation failed";
        case "listed": return "Share grants retrieved";
        case "created": return "Share grant created";
        case "updated": return "Share grant updated";
        case "deleted": return "Share grant deleted";
        default: return "Share grant operation completed";
    }
}

function updateTool(messages: Activity[], event: AgentEvent) {
    if (event.type === "TOOL_CALL_START") {
        const tool: Activity = {
            kind: "tool", text: "", toolCallId: event.toolCallId, toolCallName: event.toolCallName,
            toolArguments: typeof event.content === "string" ? event.content : JSON.stringify(event.content)
        };
        tool.toolLabel = toolLabel(tool);
        messages.push(tool);
        return tool;
    }
    const tool = messages.findLast(m => m.kind === "tool" && m.toolCallId === event.toolCallId);
    if (!tool) return;
    switch (event.type) {
        case "TOOL_CALL_ARGS":
            tool.toolArguments = (tool.toolArguments ?? "") + (event.delta ?? "");
            tool.toolLabel = toolLabel(tool);
            break;
        case "TOOL_CALL_RESULT":
            tool.toolResult = resultLabel(tool, event.content);
            tool.isComplete = true;
            break;
        case "TOOL_CALL_END":
            tool.isComplete = true;
            break;
    }
    return tool;
}

// Return just the activity affected by this delta so long histories stay untouched.
export function update(chat: Conversation, event: AgentEvent) {
    if (event.threadId?.trim()) chat.conversationId = event.threadId;
    const messages = chat.messages;
    if (event.type.startsWith("TOOL_CALL_")) return updateTool(messages, event);
    if (event.type === "REASONING_END") {
        for (const m of messages) if (m.kind === "reasoning") m.isComplete = true;
        return;
    }

    const match = /^(TEXT|REASONING)_MESSAGE_(START|CONTENT|END)$/.exec(event.type);
    if (!match) return;
    const kind = match[1] === "TEXT" ? "message" : "reasoning";
    const action = match[2];
    let activity = messages.findLast(m => m.kind === kind && !m.isUser &&
        (event.messageId ? m.messageId === event.messageId : action !== "START") &&
        (!m.isComplete || (kind === "message" && event.messageId)));
    if (action === "END") {
        if (activity) activity.isComplete = true;
        return;
    }
    if (!activity) {
        activity = { kind, messageId: event.messageId, text: "" };
        messages.push(activity);
    }
    if (action === "CONTENT") activity.text += event.delta ?? "";
    return activity;
}
