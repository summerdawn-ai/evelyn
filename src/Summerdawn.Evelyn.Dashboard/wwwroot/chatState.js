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

const composerListeners = new WeakMap();

export function wireComposer(textarea, actionButton) {
    if (!textarea || !actionButton || composerListeners.has(textarea)) {
        return;
    }

    const resize = () => {
        textarea.style.height = 'auto';
        const style = getComputedStyle(textarea);
        const lineHeight = Number.parseFloat(style.lineHeight);
        const verticalPadding = Number.parseFloat(style.paddingTop) + Number.parseFloat(style.paddingBottom);
        const maximumHeight = lineHeight * 6 + verticalPadding;
        textarea.style.height = `${Math.min(textarea.scrollHeight, maximumHeight)}px`;
        textarea.style.overflowY = textarea.scrollHeight > maximumHeight ? 'auto' : 'hidden';
    };
    const handleKeyDown = event => {
        if (event.key !== 'Enter' || event.shiftKey || event.isComposing || event.keyCode === 229) {
            return;
        }

        event.preventDefault();
        actionButton.click();
    };

    textarea.addEventListener('input', resize);
    textarea.addEventListener('keydown', handleKeyDown);
    composerListeners.set(textarea, { resize, handleKeyDown });
    resize();
}

export function resizeComposer(textarea) {
    const listeners = textarea ? composerListeners.get(textarea) : null;
    listeners?.resize();
}

export function unwireComposer(textarea) {
    const listeners = textarea ? composerListeners.get(textarea) : null;
    if (!listeners) {
        return;
    }

    textarea.removeEventListener('input', listeners.resize);
    textarea.removeEventListener('keydown', listeners.handleKeyDown);
    composerListeners.delete(textarea);
}