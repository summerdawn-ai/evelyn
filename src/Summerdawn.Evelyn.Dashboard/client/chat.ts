import { ask } from "./api";
import { authorize } from "./access";
import { emptyState, restore, save, update, type Activity } from "./activity";
import { renderActivity } from "./messages";
import { icon } from "./ui";

const greetings = ["What would you like to explore?", "What do you want to ask Evelyn?", "Where should we begin?"];
const dots = '<span class="activity-dot">.</span>'.repeat(3);

export async function showChat(app: HTMLElement) {
    app.innerHTML = `
        <div class="chat-container">
            <header class="chat-header" aria-label="Chat actions">
                <button class="icon-control icon-button" disabled aria-label="New conversation" title="New conversation">
                    ${icon("message-square-plus")}
                </button>
                <a class="icon-control icon-button" href="/settings" aria-label="Settings" title="Settings">${icon("settings")}</a>
            </header>
            <div class="chat-messages-shell">
                <div class="chat-messages"></div>
                <button class="icon-control scroll-to-bottom-button is-hidden" aria-label="Scroll to latest" title="Scroll to latest">
                    ${icon("arrow-down")}
                </button>
            </div>
            <div class="chat-input-area">
                <textarea placeholder="Ask Evelyn" rows="1" aria-label="Ask Evelyn" disabled></textarea>
                <button class="icon-control composer-action-button" disabled aria-label="Send message" title="Send message">${icon("send")}</button>
            </div>
        </div>`;
    const container = app.querySelector<HTMLElement>(".chat-container")!;
    const messages = app.querySelector<HTMLElement>(".chat-messages")!;
    const input = app.querySelector("textarea")!;
    const reset = app.querySelector("button")!;
    const action = app.querySelector<HTMLButtonElement>(".composer-action-button")!;
    const scroll = app.querySelector<HTMLButtonElement>(".scroll-to-bottom-button")!;
    const indicator = document.createElement("div");
    indicator.className = "activity-indicator";
    indicator.setAttribute("role", "status");
    indicator.ariaLabel = "Working";
    indicator.innerHTML = dots;
    const error = document.createElement("div");
    error.className = "agent-activity error-activity";
    error.setAttribute("role", "alert");
    error.innerHTML = "<span>Evelyn could not complete that response. Please try again.</span>";

    let state = restore();
    let greeting = Math.floor(Math.random() * greetings.length);
    let controller: AbortController | undefined;
    let follow = true;
    const elements = new WeakMap<Activity, HTMLElement>();

    function render(activity: Activity, before: Element | null = null) {
        let element = elements.get(activity);
        if (!element) {
            element = document.createElement("div");
            elements.set(activity, element);
            messages.insertBefore(element, before);
        }
        renderActivity(activity, element);
    }

    function renderHistory() {
        messages.replaceChildren();
        const empty = !state.conversations[state.activeConversationIndex].messages.length;
        container.classList.toggle("is-empty", empty);
        if (empty) messages.innerHTML = `<div class="empty-state"><h1>${greetings[greeting]}</h1></div>`;
        state.conversations.forEach((chat, index) => {
            if (index) messages.insertAdjacentHTML("beforeend", '<div class="conversation-divider"><span>New conversation</span></div>');
            for (const activity of chat.messages) render(activity);
        });
        messages.scrollTop = messages.scrollHeight;
    }

    function trackScroll() {
        follow = messages.scrollHeight - messages.scrollTop - messages.clientHeight <= 24;
        scroll.classList.toggle("is-hidden", follow);
        scroll.ariaHidden = String(follow);
    }
    messages.onscroll = trackScroll;
    messages.addEventListener("toggle", trackScroll, true);
    scroll.onclick = () => messages.scrollTo({ top: messages.scrollHeight, behavior: "smooth" });

    function resize() {
        input.style.height = "auto";
        const style = getComputedStyle(input);
        const maximum = parseFloat(style.lineHeight) * 6 + parseFloat(style.paddingTop) + parseFloat(style.paddingBottom);
        input.style.height = `${Math.min(input.scrollHeight, maximum)}px`;
        input.style.overflowY = input.scrollHeight > maximum ? "auto" : "hidden";
        action.disabled = !controller && !input.value.trim();
    }

    function updateComposer() {
        const busy = !!controller;
        input.disabled = reset.disabled = busy;
        action.classList.toggle("is-stop", busy);
        action.title = action.ariaLabel = busy ? "Stop response" : "Send message";
        action.innerHTML = icon(busy ? "square" : "send");
        scroll.innerHTML = busy
            ? `<span class="scroll-activity-indicator" aria-hidden="true">${'<span class="scroll-activity-dot"></span>'.repeat(3)}</span>`
            : icon("arrow-down");
        resize();
    }

    renderHistory();
    resize();
    try {
        await authorize(app);
    } catch {
        messages.append(error);
        return;
    }
    updateComposer();
    trackScroll();
    reset.onclick = () => {
        state = emptyState();
        greeting = (greeting + 1) % greetings.length;
        input.value = "";
        resize();
        renderHistory();
        trackScroll();
        save(state);
    };
    input.oninput = resize;
    input.onkeydown = event => {
        if (event.key === "Enter" && !event.shiftKey && !event.isComposing && event.keyCode !== 229) {
            event.preventDefault();
            action.click();
        }
    };
    window.addEventListener("pagehide", () => controller?.abort());

    action.onclick = async () => {
        if (controller) {
            controller.abort();
            return;
        }
        const question = input.value.trim();
        if (!question) return;
        const chat = state.conversations[state.activeConversationIndex];
        chat.conversationId ??= crypto.randomUUID();
        const message: Activity = { kind: "message", isUser: true, text: question };
        chat.messages.push(message);
        input.value = "";
        controller = new AbortController();
        updateComposer();
        container.classList.remove("is-empty");
        messages.querySelector(".empty-state")?.remove();
        error.remove();
        render(message);
        messages.append(indicator);
        if (follow) messages.scrollTop = messages.scrollHeight;

        try {
            for await (const event of ask(question, chat.conversationId, controller.signal)) {
                const activity = update(chat, event);
                if (activity) render(activity, indicator);
                if (follow) messages.scrollTop = messages.scrollHeight;
            }
        } catch {
            if (!controller.signal.aborted) messages.append(error);
        } finally {
            indicator.remove();
            controller = undefined;
            updateComposer();
            if (follow) messages.scrollTop = messages.scrollHeight;
            save(state);
        }
    };
}
