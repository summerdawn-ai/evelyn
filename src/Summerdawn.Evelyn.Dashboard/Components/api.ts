export const apiKey = "summerdawn.evelyn.api-key";

function isLoopback(host: string) {
    return host === "localhost" || host === "[::1]" || host.startsWith("127.") && /^127[.][0-9.]+$/.test(host);
}

const config = await (await fetch("/appsettings.json")).json();
const configured = new URL(config.Api.BaseUrl.trim() || "/", document.baseURI);
// Never send a public tunnel's requests or API key to the visitor's local development server.
const base = isLoopback(configured.hostname) && !isLoopback(location.hostname) ? document.baseURI : configured;

export function request(path: string, options: RequestInit = {}, key = sessionStorage.getItem(apiKey)) {
    const headers = new Headers(options.headers);
    if (key?.trim()) headers.set("X-Api-Key", key);
    return fetch(new URL(path, base), { ...options, headers });
}

export interface AgentEvent {
    type: string;
    threadId?: string;
    messageId?: string;
    delta?: string;
    toolCallId?: string;
    toolCallName?: string;
    content?: unknown;
}

export async function* ask(question: string, threadId: string, signal: AbortSignal): AsyncGenerator<AgentEvent> {
    const response = await request("api/agent", {
        method: "POST", signal,
        headers: { "Content-Type": "application/json", Accept: "text/event-stream" },
        body: JSON.stringify({
            threadId, runId: crypto.randomUUID(),
            messages: [{ id: crypto.randomUUID(), role: "user", content: question }]
        })
    });
    if (!response.ok || !response.body) throw new Error("Agent request failed");

    // Buffer incomplete UTF-8 sequences and SSE lines across network reads.
    const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
    let pending = "";
    const data: string[] = [];
    let finished = false;
    try {
        while (true) {
            const { done, value } = await reader.read();
            const lines = (pending + (value ?? "") + (done ? "\n\n" : "")).split(/\r?\n/);
            pending = lines.pop()!;
            for (const line of lines) {
                if (line.startsWith("data:")) data.push(line.slice(5).trimStart());
                if (!line && data.length) {
                    const event = JSON.parse(data.join("\n"));
                    data.length = 0;
                    if (event.type === "RUN_ERROR") {
                        yield event;
                        throw new Error("Agent run failed");
                    }
                    if (event.type === "RUN_FINISHED") finished = true;
                    yield event;
                }
            }
            if (done) break;
        }
        if (!finished) throw new Error("Incomplete agent response");
    } finally {
        await reader.cancel();
    }
}
