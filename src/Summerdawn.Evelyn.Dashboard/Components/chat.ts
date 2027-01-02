import { ask } from "./api";
import { authorize } from "./access";
import { emptyState, restore, save, update, type Activity } from "./activity";
import { createActivity, renderActivity } from "./messages";
import { template } from "./ui";

const greetings = ["What would you like to explore?", "What do you want to ask Evelyn?", "Where should we begin?"];

export async function showChat(app: HTMLElement) {
    const container = template("chat");
    app.replaceChildren(container);
    const messages = container.querySelector<HTMLElement>(".chat-messages")!;
    const input = container.querySelector("textarea")!;
    const reset = container.querySelector<HTMLButtonElement>("[data-action=new-chat]")!;
    const action = container.querySelector<HTMLButtonElement>(".composer-action-button")!;
    const scroll = container.querySelector<HTMLButtonElement>(".scroll-to-bottom-button")!;
    const indicator = template("working");
    const error = template("chat-error");
    const arrow = scroll.querySelector("svg")!;
    const progress = template("scroll-working");

    let state = restore();
    let greeting = Math.floor(Math.random() * greetings.length);
    let controller: AbortController | undefined;
    let follow = true;
    const elements = new WeakMap<Activity, HTMLElement>();

    function render(activity: Activity, before: Element | null = null) {
        let element = elements.get(activity);
        if (!element) {
            element = createActivity(activity);
            elements.set(activity, element);
            messages.insertBefore(element, before);
        }
        renderActivity(activity, element);
    }

    function renderHistory() {
        messages.replaceChildren();
        const empty = !state.conversations[state.activeConversationIndex].messages.length;
        container.classList.toggle("is-empty", empty);
        if (empty) {
            const welcome = template("empty-chat");
            welcome.querySelector("h1")!.textContent = greetings[greeting];
            messages.append(welcome);
        }
        state.conversations.forEach((chat, index) => {
            if (index) messages.append(template("divider"));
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
        action.querySelector("use")!.setAttribute("href", busy ? "#square" : "#send");
        scroll.replaceChildren(busy ? progress : arrow);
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
