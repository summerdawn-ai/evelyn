import { apiKey, request } from "./api";

export async function authorize(app: HTMLElement) {
    if ((await request("check")).ok) return;

    const overlay = document.createElement("div");
    overlay.className = "api-key-overlay";
    overlay.innerHTML = `
        <form class="api-key-card">
            <div class="api-key-copy">
                <h2>Please enter your API key</h2>
                <p id="api-key-description">Enter the key configured for this Evelyn server to continue.</p>
            </div>
            <div class="api-key-field">
                <label for="api-key-input">API key</label>
                <div class="api-key-input-row">
                    <input id="api-key-input" type="password" aria-describedby="api-key-description"
                           placeholder="Enter your API key" class="api-key-input">
                    <button type="button" class="button button--secondary api-key-toggle">Show</button>
                </div>
            </div>
            <p class="api-key-message" hidden></p>
            <button type="submit" class="button button--primary api-key-save">Save</button>
        </form>`;
    app.prepend(overlay);
    const input = overlay.querySelector("input")!;
    const toggle = overlay.querySelector("button")!;
    const status = overlay.querySelector<HTMLElement>("p.api-key-message")!;
    const save = overlay.querySelector<HTMLButtonElement>(".api-key-save")!;
    toggle.onclick = () => {
        input.type = input.type === "password" ? "text" : "password";
        toggle.textContent = input.type === "password" ? "Show" : "Hide";
    };
    await new Promise<void>(resolve => {
        overlay.querySelector("form")!.onsubmit = async event => {
            event.preventDefault();
            if (save.disabled) return;
            save.disabled = true;
            const key = input.value;
            const ok = await request("check", {}, key).then(r => r.ok, () => false);
            status.className = `api-key-message api-key-message--${ok ? "ok" : "error"}`;
            status.textContent = ok ? "Key saved." : "Key incorrect.";
            status.hidden = false;
            if (ok) {
                sessionStorage.setItem(apiKey, key);
                setTimeout(resolve, 800);
            } else {
                save.disabled = false;
            }
        };
    });
    overlay.remove();
}
