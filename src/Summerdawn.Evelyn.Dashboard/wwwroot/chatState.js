export function loadChatState(key) {
    return window.localStorage.getItem(key);
}

export function saveChatState(key, value) {
    window.localStorage.setItem(key, value);
}

export function loadApiKey() {
    return window.sessionStorage.getItem('summerdawn.evelyn.api-key');
}

export function saveApiKey(key) {
    window.sessionStorage.setItem('summerdawn.evelyn.api-key', key);
}