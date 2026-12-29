import "./dashboard.css";
import icons from "../wwwroot/icons.svg";
import { showChat } from "./chat";
import { showSettings } from "./settings";

const app = document.querySelector<HTMLElement>("#app")!;
document.body.insertAdjacentHTML("afterbegin", `<div hidden>${icons}</div>`);

// A page restored from the back-forward cache may predate an edit or a new conversation.
window.addEventListener("pageshow", event => {
    if (event.persisted) location.reload();
});

const path = location.pathname.replace(/\/+$/, "");
const settings = /^\/settings(?:\/(peers|grants)(?:\/([^/]+))?)?$/i.exec(path);
if (!path || path.toLowerCase() === "/index.html") {
    await showChat(app);
} else if (settings) {
    await showSettings(app, settings[1]?.toLowerCase(), settings[2]);
} else {
    app.textContent = "Page not found.";
}
