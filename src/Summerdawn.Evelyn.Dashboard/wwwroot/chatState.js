export function loadChatState(key) {
    return window.localStorage.getItem(key);
}

export function saveChatState(key, value) {
    window.localStorage.setItem(key, value);
}