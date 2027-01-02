import { apiKey, request } from "./api";
import { template } from "./ui";

export async function authorize(app: HTMLElement) {
    if ((await request("check")).ok) return;

    const overlay = template("access");
    app.prepend(overlay);
    const input = overlay.querySelector<HTMLInputElement>("#api-key-input")!;
    const toggle = overlay.querySelector<HTMLButtonElement>(".api-key-toggle")!;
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
