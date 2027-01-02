import { request } from "./api";
import { template } from "./ui";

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

export async function showSettings(app: HTMLElement, list?: string, id?: string) {
    const peer = list === "peers";
    const item = peer ? "peer" : "grant";
    const create = id?.toLowerCase() === "new";
    const title = id ? `${create ? "Add" : "Edit"} ${peer ? "Peer" : "Grant"}` : list ? peer ? "Peers" : "Grants" : "Settings";
    const page = template("settings-page");
    const back = page.querySelector<HTMLAnchorElement>("[data-action=back]")!;
    back.href = id ? `/settings/${list}` : list ? "/settings" : "/";
    back.title = back.ariaLabel = `Back to ${id ? list : list ? "settings" : "chat"}`;
    const add = page.querySelector<HTMLAnchorElement>("[data-action=add]")!;
    if (list && !id) {
        page.querySelector("header")!.classList.add("settings-header-with-action");
        add.href = `/settings/${list}/new`;
        add.title = add.ariaLabel = `Add ${item}`;
    } else {
        add.remove();
    }
    const heading = page.querySelector("h1")!;
    heading.textContent = title;
    document.title = `${title} | Evelyn`;
    const error = page.querySelector<HTMLElement>(".federation-error")!;
    const content = page.querySelector<HTMLElement>(".content")!;
    content.querySelector("p")!.textContent = `Loading ${id ? item : list ?? "settings"}…`;
    app.replaceChildren(page);
    heading.focus();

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
        const links = template("settings-links");
        links.querySelector(".grant-count")!.textContent = `${grants} grant${grants === 1 ? "" : "s"}`;
        links.querySelector(".peer-count")!.textContent = `${peers} peer${peers === 1 ? "" : "s"}`;
        content.replaceChildren(links);
    }

    async function showList() {
        const section = template("settings-list");
        let entries: Entry[] = [];
        try {
            entries = await federation<Entry[]>(list!);
        } catch (reason) {
            report(reason, `Could not load ${list}: `);
        }
        if (entries.length) {
            section.replaceChildren();
        } else {
            section.querySelector("p")!.textContent = `No ${list} are configured.`;
            const link = section.querySelector<HTMLAnchorElement>(".settings-primary-link")!;
            link.textContent = `Add a ${item}`;
            link.href = add.href;
        }
        for (const entry of entries) {
            const row = template("settings-row");
            const path = `${list}/${encodeURIComponent(entry.id)}`;
            row.querySelector("strong")!.textContent = entry.name;
            if (peer) row.querySelector("small")!.textContent = entry.endpointUrl ?? "";
            const edit = row.querySelector<HTMLAnchorElement>("[data-action=edit]")!;
            edit.href = `/settings/${path}`;
            edit.ariaLabel = `Edit ${entry.name}`;
            const button = row.querySelector<HTMLButtonElement>("[data-action=delete]")!;
            button.ariaLabel = `Delete ${entry.name}`;
            button.onclick = () => {
                report();
                section.querySelector(".settings-delete-confirmation")?.remove();
                section.querySelector('[aria-expanded="true"]')?.setAttribute("aria-expanded", "false");
                button.setAttribute("aria-expanded", "true");
                const confirmation = template("confirm-delete");
                confirmation.ariaLabel = `Confirm deleting ${entry.name}`;
                confirmation.querySelector("strong")!.textContent = entry.name;
                row.append(confirmation);
                confirmation.querySelector<HTMLButtonElement>(".button--secondary")!.onclick = () => {
                    confirmation.remove();
                    button.setAttribute("aria-expanded", "false");
                };
                confirmation.querySelector<HTMLButtonElement>(".button--danger")!.onclick = async () => {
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
        const form = template<HTMLFormElement>("settings-editor");
        form.querySelectorAll(peer ? "[data-grant]" : "[data-peer]").forEach(label => label.remove());
        form.querySelector<HTMLAnchorElement>("[data-action=cancel]")!.href = back.href;
        content.replaceChildren(form);
        const field = (name: string) => form.elements.namedItem(name) as HTMLInputElement | HTMLTextAreaElement;
        function showKey(key: string) {
            content.querySelector(".api-key-details")?.remove();
            const details = template("grant-key");
            details.querySelector("code")!.textContent = key;
            content.append(details);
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

        const save = form.querySelector<HTMLButtonElement>("button[type=submit]")!;
        async function submit(skipValidation: boolean) {
            report();
            form.querySelector(".peer-validation")?.remove();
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
                    const warning = template("peer-validation");
                    warning.querySelector(".federation-error")!.textContent = reason.message;
                    warning.querySelector<HTMLButtonElement>("[data-action=skip-validation]")!.onclick = () => submit(true);
                    form.querySelector(".settings-form-actions")!.before(warning);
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
