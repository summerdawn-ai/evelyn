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

export function isAtBottom(element, threshold = 24) {
    if (!element) {
        return true;
    }

    return element.scrollHeight - element.scrollTop - element.clientHeight <= threshold;
}

export function scrollToBottom(element, behavior = 'auto') {
    if (!element) {
        return;
    }

    cancelPendingScroll(element);

    element.scrollTo({
        top: element.scrollHeight,
        behavior
    });

    if (behavior === 'auto') {
        const frame = requestAnimationFrame(() => {
            pendingScrollFrames.delete(element);
            element.scrollTop = element.scrollHeight;
        });
        pendingScrollFrames.set(element, frame);
    }
}

const pendingScrollFrames = new WeakMap();

export function cancelPendingScroll(element) {
    if (!element) {
        return;
    }

    const frame = pendingScrollFrames.get(element);
    if (frame !== undefined) {
        cancelAnimationFrame(frame);
        pendingScrollFrames.delete(element);
    }
}

export function setScrollButtonVisibility(element, isVisible) {
    if (!element) {
        return;
    }

    element.classList.toggle('is-hidden', !isVisible);
    element.setAttribute('aria-hidden', isVisible ? 'false' : 'true');
}