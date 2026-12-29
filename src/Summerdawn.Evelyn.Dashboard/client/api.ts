const config = await (await fetch("/appsettings.json")).json();
const base = new URL(config.Api.BaseUrl || "/", document.baseURI);

export function request(path: string, options: RequestInit = {}) {
    const headers = new Headers(options.headers);
    const key = sessionStorage.getItem("summerdawn.evelyn.api-key");
    if (key) headers.set("X-Api-Key", key);
    return fetch(new URL(path, base), { ...options, headers });
}

export async function* ask(question: string, threadId: string, signal: AbortSignal) {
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
                    if (event.type === "RUN_ERROR") throw new Error("Agent run failed");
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
