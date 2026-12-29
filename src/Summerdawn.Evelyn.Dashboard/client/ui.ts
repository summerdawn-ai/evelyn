export function icon(id: string, extraClass = "") {
    return `<svg class="dashboard-icon ${extraClass}" viewBox="0 0 24 24" aria-hidden="true" focusable="false">
        <use href="#${id}"></use></svg>`;
}

export function escapeHtml(value: string) {
    return value.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;").replaceAll('"', "&quot;");
}
