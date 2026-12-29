import DOMPurify from "dompurify";
import { marked } from "marked";
import type { Activity } from "./activity";
import { escapeHtml } from "./ui";

function markdown(text: string) {
    return DOMPurify.sanitize(marked.parse(text, { async: false }), {
        USE_PROFILES: { html: true },
        FORBID_TAGS: ["style", "form", "button", "textarea", "select"],
        FORBID_ATTR: ["style", "id", "name", "class"],
    });
}

function sections(text: string) {
    const parts: { title: string; body: string }[] = [];
    let title = "";
    let body: string[] = [];
    function flush() {
        const content = body.join("\n").trim();
        if (title || content) parts.push({ title: title || "Thinking", body: content });
        body = [];
    }
    for (const line of text.split(/\r\n?|\n/)) {
        const heading = /^(?:\*\*(.+)\*\*|__(.+)__|#+(.*))$/.exec(line.trim());
        if (heading) {
            flush();
            title = (heading[1] ?? heading[2] ?? heading[3]).trim();
        } else {
            body.push(line);
        }
    }
    flush();
    return parts;
}

export function renderActivity(activity: Activity, element: HTMLElement) {
    if (activity.kind === "tool") {
        element.className = "agent-activity tool-activity";
        element.innerHTML = '<span class="tool-status"></span>';
        element.firstElementChild!.textContent = activity.toolResult ?? activity.toolLabel ?? "Working on it";
    } else if (activity.kind === "reasoning") {
        // Keep expanded sections open when more reasoning arrives.
        element.style.display = "contents";
        const expanded = Array.from(element.children, child => child.hasAttribute("open"));
        element.innerHTML = sections(activity.text).map(({ title, body }, i) => `
            <details class="agent-activity reasoning-activity" ${expanded[i] ? "open" : ""}>
                <summary><span>${escapeHtml(title)}</span></summary>
                ${body ? `<div class="reasoning-content">${markdown(body)}</div>` : ""}
            </details>`).join("");
    } else {
        element.className = `message ${activity.isUser ? "user" : "agent"}`;
        if (activity.messageId) element.dataset.messageId = activity.messageId;
        const content = activity.isUser ? `<span>${escapeHtml(activity.text)}</span>` : markdown(activity.text);
        element.innerHTML = `<div class="bubble">${content}</div>`;
    }
}
