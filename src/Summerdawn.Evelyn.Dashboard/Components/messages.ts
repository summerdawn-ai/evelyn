import DOMPurify from "dompurify";
import { marked } from "marked";
import type { Activity } from "./activity";
import { template } from "./ui";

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

export function createActivity(activity: Activity) {
    if (activity.kind === "tool") return template("tool");
    if (activity.kind === "reasoning") {
        const group = document.createElement("div");
        group.style.display = "contents";
        return group;
    }
    return template(activity.isUser ? "user" : "agent");
}

export function renderActivity(activity: Activity, element: HTMLElement) {
    if (activity.kind === "tool") {
        element.querySelector(".tool-status")!.textContent = activity.toolResult ?? activity.toolLabel ?? "Working on it";
    } else if (activity.kind === "reasoning") {
        // Keep expanded sections open when more reasoning arrives.
        const parts = sections(activity.text).map(({ title, body }, i) => {
            const part = template<HTMLDetailsElement>("reasoning");
            part.open = element.children[i]?.hasAttribute("open") ?? false;
            part.querySelector("summary span")!.textContent = title;
            const content = part.querySelector(".reasoning-content")!;
            if (body) content.innerHTML = markdown(body);
            else content.remove();
            return part;
        });
        element.replaceChildren(...parts);
    } else {
        if (activity.messageId) element.dataset.messageId = activity.messageId;
        if (activity.isUser) element.querySelector(".bubble span")!.textContent = activity.text;
        else element.querySelector(".bubble")!.innerHTML = markdown(activity.text);
    }
}
