(() => {
    "use strict";

    const root = document.getElementById("cookieConsent");
    if (!root) return;

    const banner = document.getElementById("cookieBanner");
    const modal = document.getElementById("cookieModal");
    const icon = document.getElementById("cookieIcon");
    const form = document.getElementById("cookieConsentToken");
    const policyVersion = form.elements.namedItem("PolicyVersion").value;
    const switches = Array.from(modal.querySelectorAll("input[data-cookie-field]"));
    const controls = Array.from(root.querySelectorAll("button[data-cookie-action]"));
    const channel = typeof BroadcastChannel === "function" ? new BroadcastChannel("ykb-cookie-consent") : null;
    let choices = switches.map(input => input.checked);
    let hasChoice = root.dataset.hasChoice === "true";
    let previousFocus;
    let saving = false;
    let lastRequest;

    function showRestingState() {
        if (modal.hidden) {
            banner.hidden = hasChoice;
            banner.classList.toggle("is-visible", !hasChoice);
            icon.hidden = !hasChoice;
        }
    }

    function clearErrors() {
        root.querySelectorAll(".cookie-save-error").forEach(error => {
            error.hidden = true;
            error.textContent = "";
        });
    }

    function openModal(trigger) {
        previousFocus = trigger;
        clearErrors();
        switches.forEach((input, index) => { input.checked = choices[index]; });
        banner.classList.remove("is-visible");
        icon.hidden = true;
        modal.hidden = false;
        modal.focus({ preventScroll: true });
    }

    function closeModal() {
        modal.hidden = true;
        showRestingState();
        if (previousFocus && (!hasChoice || previousFocus === icon)) {
            previousFocus.focus({ preventScroll: true });
        } else if (hasChoice) {
            icon.focus({ preventScroll: true });
        }
    }

    function setAnalytics(allowed) {
        window.dispatchEvent(new CustomEvent("ykb:analytics-consent", { detail: allowed }));
    }

    function applyChoices(values, analytics) {
        choices = values;
        hasChoice = true;
        root.dataset.hasChoice = "true";
        setAnalytics(analytics);
        showRestingState();
    }

    async function save(action) {
        if (saving) return;

        clearErrors();
        const submitted = switches.map(input => action === "custom" ? input.checked : action === "accept");
        saving = true;
        controls.forEach(button => { button.disabled = true; });
        switches.forEach(input => { input.disabled = true; });
        let errorMessage = root.dataset.saveError;
        let closeAfterSave = false;

        try {
            const formData = new FormData(form);
            formData.set("Action", action);
            if (action === "custom") {
                switches.forEach((input, index) => formData.set(input.dataset.cookieField, String(submitted[index])));
            }
            const signature = JSON.stringify(Array.from(formData.entries()));
            if (lastRequest?.signature !== signature) {
                lastRequest = { signature, id: crypto.randomUUID() };
            }
            formData.set("EventId", lastRequest.id);

            const response = await fetch(form.action, {
                method: "POST",
                credentials: "same-origin",
                body: formData,
                redirect: "error"
            });
            if (response.status === 409) errorMessage = root.dataset.policyChanged;
            if (!response.ok) throw new Error("Unable to save cookie preferences");

            const result = await response.json();
            if (typeof result.changed !== "boolean" || typeof result.analytics !== "boolean") {
                throw new Error("Unexpected cookie preference response");
            }

            applyChoices(submitted, result.analytics);
            if (result.changed) {
                channel?.postMessage({ analytics: result.analytics, choices: submitted, policyVersion });
            }
            lastRequest = undefined;
            closeAfterSave = true;
        } catch {
            const error = (modal.hidden ? banner : modal).querySelector(".cookie-save-error");
            error.textContent = errorMessage;
            error.hidden = false;
        } finally {
            controls.forEach(button => { button.disabled = false; });
            switches.forEach(input => { input.disabled = false; });
            saving = false;
            if (closeAfterSave) closeModal();
        }
    }

    root.addEventListener("click", event => {
        const button = event.target.closest("button[data-cookie-action]");
        if (button && !saving) {
            const action = button.dataset.cookieAction;
            if (action === "edit") openModal(button);
            else if (action === "close") closeModal();
            else void save(action);
        } else if (event.target === modal && !saving) {
            closeModal();
        }
    });

    modal.addEventListener("keydown", event => {
        if (event.key === "Escape" && !saving) {
            event.preventDefault();
            closeModal();
        }
        if (event.key !== "Tab") return;

        const focusable = modal.querySelectorAll("a[href], button:not(:disabled), input:not(:disabled)");
        const first = focusable[0];
        const last = focusable[focusable.length - 1];
        if (!first) {
            event.preventDefault();
        } else if (!modal.contains(document.activeElement) || document.activeElement === modal ||
            document.activeElement === (event.shiftKey ? first : last)) {
            event.preventDefault();
            (event.shiftKey ? last : first).focus();
        }
    });

    channel?.addEventListener("message", event => {
        const message = event.data;
        if (typeof message?.analytics !== "boolean") return;
        if (message.policyVersion === policyVersion && Array.isArray(message.choices) &&
            message.choices.length === switches.length && message.choices.every(value => typeof value === "boolean")) {
            applyChoices(message.choices, message.analytics);
        } else {
            // A tab on another policy or an older release cannot supply this editor's choices.
            if (!message.analytics) setAnalytics(false);
            root.addEventListener("click", refreshBeforeEditing, { capture: true });
        }
    });

    function refreshBeforeEditing(event) {
        if (event.target.closest('[data-cookie-action="edit"]')) {
            event.stopImmediatePropagation();
            window.location.reload();
        }
    }

    window.addEventListener("pagehide", event => {
        if (event.persisted) setAnalytics(false);
    });

    window.addEventListener("pageshow", event => {
        if (event.persisted) window.location.reload();
    });

    showRestingState();
})();
