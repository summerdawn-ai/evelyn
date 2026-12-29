import { request } from "./api";
import { escapeHtml, icon } from "./ui";

interface Entry {
    id: string;
    name: string;
    endpointUrl?: string;
    policyText?: string;
    apiKey?: string;
}

class ApiError extends Error {
    constructor(message: string, readonly status: number) {
        super(message);
    }
}

function federation(path: string, method: "DELETE"): Promise<void>;
function federation<T>(path: string, method?: "GET" | "POST" | "PUT", data?: object): Promise<T>;
async function federation(path: string, method = "GET", data?: object): Promise<unknown> {
    const response = await request(`api/federation/${path}`, {
        method, body: JSON.stringify(data),
        headers: data ? { "Content-Type": "application/json" } : {}
    });
    if (!response.ok) {
        const html = /text\/html|application\/xhtml/i.test(response.headers.get("Content-Type") ?? "");
        const detail = response.status >= 500 || html ? "" : (await response.text()).trim();
        throw new ApiError(detail || `The API returned ${response.status} (${response.statusText}).`, response.status);
    }
    return method === "DELETE" ? undefined : response.json();
}

function link(href: string, label: string, symbol: string) {
    return `<a class="icon-control icon-action" href="${href}" aria-label="${label}" title="${label}">${icon(symbol)}</a>`;
}

export async function showSettings(app: HTMLElement, list?: string, id?: string) {
    const peer = list === "peers";
    const item = peer ? "peer" : "grant";
    const create = id?.toLowerCase() === "new";
    const title = id ? `${create ? "Add" : "Edit"} ${peer ? "Peer" : "Grant"}` : list ? peer ? "Peers" : "Grants" : "Settings";
    const back = id ? link(`/settings/${list}`, `Back to ${list}`, "chevron-left")
        : list ? link("/settings", "Back to settings", "chevron-left") : link("/", "Back to chat", "chevron-left");
    const heading = `${back}<h1 tabindex="-1">${title}</h1>`;
    document.title = `${title} | Evelyn`;
    app.innerHTML = `<main class="settings-page">
        ${list && !id ? `<header class="settings-header settings-header-with-action">
            <div class="settings-title-group">${heading}</div>
            ${link(`/settings/${list}/new`, `Add ${item}`, "plus")}
        </header>` : `<header class="settings-header">${heading}</header>`}
        <p class="federation-error" hidden></p>
        <div class="content"><p>Loading ${id ? item : list ?? "settings"}…</p></div>
    </main>`;
    app.querySelector("h1")!.focus();
    const error = app.querySelector<HTMLElement>(".federation-error")!;
    const content = app.querySelector<HTMLElement>(".content")!;
    function report(reason?: unknown, prefix = "") {
        error.hidden = !reason;
        error.textContent = reason ? prefix + (reason instanceof Error ? reason.message : String(reason)) : "";
    }

    async function showCounts() {
        let grants = 0, peers = 0;
        try {
            grants = (await federation<Entry[]>("grants")).length;
            peers = (await federation<Entry[]>("peers")).length;
        } catch (reason) {
            report(reason, "Could not load settings: ");
        }
        content.innerHTML = `<section class="settings-section">
            <h2>Federation</h2>
            <a class="settings-row" href="/settings/grants">
                <span class="settings-row-icon">${icon("arrow-left-right")}</span>
                <span class="settings-row-copy"><strong>Grants</strong>
                    <small>You are sharing with <span>${grants} grant${grants === 1 ? "" : "s"}</span>.</small></span>
                ${icon("chevron-right", "settings-row-chevron")}
            </a>
            <a class="settings-row" href="/settings/peers">
                <span class="settings-row-icon">${icon("users")}</span>
                <span class="settings-row-copy"><strong>Peers</strong>
                    <small>You have access to <span>${peers} peer${peers === 1 ? "" : "s"}</span>.</small></span>
                ${icon("chevron-right", "settings-row-chevron")}
            </a>
        </section>`;
    }

    async function showList() {
        const section = document.createElement("section");
        section.className = "settings-section";
        let entries: Entry[] = [];
        try {
            entries = await federation<Entry[]>(list!);
        } catch (reason) {
            report(reason, `Could not load ${list}: `);
        }
        if (!entries.length) {
            section.innerHTML = `<p>No ${list} are configured.</p>
                <a class="button button--primary settings-primary-link" href="/settings/${list}/new">Add a ${item}</a>`;
        }
        for (const entry of entries) {
            const row = document.createElement("article");
            const name = escapeHtml(entry.name);
            const path = `${list}/${encodeURIComponent(entry.id)}`;
            row.className = "settings-list-row";
            row.innerHTML = `
                <div class="settings-row settings-row-main">
                    <span class="settings-row-copy"><strong>${name}</strong>
                    <small>${peer ? escapeHtml(entry.endpointUrl ?? "") : "Federation endpoint: /api/a2a/federation"}</small></span>
                </div>
                <div class="settings-row-actions">
                    <a class="icon-control icon-action" href="/settings/${path}" aria-label="Edit ${name}" title="Edit">${icon("pencil")}</a>
                    <button class="icon-control icon-action danger-icon" aria-label="Delete ${name}" aria-expanded="false" title="Delete">${icon("trash")}</button>
                </div>`;
            const button = row.querySelector("button")!;
            button.onclick = () => {
                report();
                section.querySelector(".settings-delete-confirmation")?.remove();
                section.querySelector('[aria-expanded="true"]')?.setAttribute("aria-expanded", "false");
                button.setAttribute("aria-expanded", "true");
                row.insertAdjacentHTML("beforeend", `<div class="settings-delete-confirmation" role="group" aria-label="Confirm deleting ${name}">
                    <p>Delete <strong>${name}</strong>? This cannot be undone.</p>
                    <button class="button button--secondary">Cancel</button>
                    <button class="button button--danger">Delete</button>
                </div>`);
                row.querySelector<HTMLButtonElement>(".button--secondary")!.onclick = () => {
                    row.querySelector(".settings-delete-confirmation")!.remove();
                    button.setAttribute("aria-expanded", "false");
                };
                row.querySelector<HTMLButtonElement>(".button--danger")!.onclick = async () => {
                    try {
                        report();
                        await federation(path, "DELETE");
                        await showList();
                    } catch (reason) {
                        report(reason);
                    }
                };
            };
            section.append(row);
        }
        content.replaceChildren(section);
    }

    async function showEditor() {
        const path = create ? list! : `${list}/${encodeURIComponent(decodeURIComponent(id!))}`;
        let entry: Entry | undefined;
        if (!create) {
            try {
                entry = await federation<Entry>(path);
            } catch (reason) {
                report(reason, `Could not load ${item}: `);
            }
        }
        content.innerHTML = `<form class="settings-form">
            <label>Name <input name="displayName"></label>
            ${peer ? `<label>Peer endpoint <input name="endpoint" placeholder="https://example/api/a2a/federation"></label>
                <label>Peer API key <input name="key"></label>`
                : '<label>Policy <textarea name="policy" rows="5"></textarea></label>'}
            <div class="settings-form-actions">
                <a class="button button--secondary" href="/settings/${list}">Cancel</a>
                <button class="button button--primary" type="submit">Save</button>
            </div>
        </form>`;
        const form = content.querySelector("form")!;
        const field = (name: string) => form.elements.namedItem(name) as HTMLInputElement | HTMLTextAreaElement;
        function showKey(key: string) {
            content.querySelector(".api-key-details")?.remove();
            content.insertAdjacentHTML("beforeend", `<section class="api-key-details"><h2>Grant API key</h2>
                <p>Copy this key now. It is shown here after creation.</p><code>${escapeHtml(key)}</code></section>`);
        }
        if (entry) {
            field("displayName").value = entry.name;
            if (peer) {
                field("endpoint").value = entry.endpointUrl ?? "";
                field("key").value = entry.apiKey ?? "";
            } else {
                field("policy").value = entry.policyText ?? "";
                showKey(entry.apiKey ?? "");
            }
        }

        async function submit(skipValidation: boolean) {
            report();
            form.querySelectorAll(".federation-error, .federation-warning, .skip").forEach(el => el.remove());
            const save = form.querySelector("button")!;
            if (save.disabled) return;
            save.disabled = true;
            const name = field("displayName").value;
            const body = peer ? { name, endpointUrl: field("endpoint").value, apiKey: field("key").value, skipValidation }
                : { name, policyText: field("policy").value };
            try {
                const result = await federation<Entry>(path, create ? "POST" : "PUT", body);
                if (!peer && create) showKey(result.apiKey!);
                else location.assign(`/settings/${list}`);
            } catch (reason) {
                if (peer && !skipValidation && reason instanceof ApiError && reason.status === 400) {
                    form.querySelector(".settings-form-actions")!.insertAdjacentHTML("beforebegin", `
                        <p class="federation-error">${escapeHtml(reason.message)}</p>
                        <p class="federation-warning">The peer was not saved. You can save it without validation, but its policy will remain unknown until a later update.</p>
                        <button type="button" class="button button--secondary skip">Save Without Validation</button>`);
                    form.querySelector<HTMLButtonElement>(".skip")!.onclick = () => submit(true);
                } else {
                    report(reason);
                }
            } finally {
                save.disabled = false;
            }
        }
        form.onsubmit = event => {
            event.preventDefault();
            void submit(false);
        };
    }

    if (!list) await showCounts();
    else if (id) await showEditor();
    else await showList();
}
