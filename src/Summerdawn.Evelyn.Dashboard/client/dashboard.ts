import "./dashboard.css";
import { ask, request } from "./api";

const app = document.querySelector("#app")!;
const key = "summerdawn.evelyn.dashboard.chat-state.v1";
const state = JSON.parse(localStorage.getItem(key) ?? "null") ??
    { activeConversationIndex: 0, conversations: [{ messages: [] }] };
const chat = state.conversations[state.activeConversationIndex];

if (location.pathname === "/settings") {
    const peers = await (await request("api/federation/peers")).json();
    app.innerHTML = '<h1>Settings</h1><a href="/">Chat</a>';
    app.append(` Peers: ${peers.length}`);
} else if ((await request("check")).ok) {
    app.innerHTML = '<a href="/settings">Settings</a><h1>Chat</h1><section></section><textarea aria-label="Ask Evelyn"></textarea><button>Send</button>';
    const input = document.querySelector("textarea")!;
    const messages = document.querySelector("section")!;
    const render = () => messages.innerText = chat.messages.map((m: { text: string }) => m.text).join("\n");
    render();
    document.querySelector("button")!.onclick = async () => {
        if (!input.value.trim() || input.disabled) return;
        input.disabled = true;
        const question = input.value;
        const answer = { kind: "message", text: "", isUser: false };
        chat.messages.push({ kind: "message", text: question, isUser: true }, answer);
        input.value = "";
        render();
        try {
            chat.conversationId ??= crypto.randomUUID();
            for await (const event of ask(question, chat.conversationId, new AbortController().signal)) {
                if (event.threadId) chat.conversationId = event.threadId;
                if (event.type === "TEXT_MESSAGE_CONTENT") {
                    answer.text += event.delta;
                    render();
                }
            }
            localStorage.setItem(key, JSON.stringify(state));
        } catch {
            app.append("Agent request failed");
        } finally {
            input.disabled = false;
        }
    };
}
