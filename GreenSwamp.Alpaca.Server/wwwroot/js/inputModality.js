// Tracks whether the last user input was the keyboard or a pointer, so HideOnClickTooltip can open
// on Tab focus but not on focus that a dialog restores by script after a mouse click.
let keyboard = false;

if (!window.__gsInputModality) {
    window.__gsInputModality = true;
    document.addEventListener('keydown', e => {
        if (e.ctrlKey || e.altKey || e.metaKey) return;
        keyboard = true;
    }, true);
    document.addEventListener('pointerdown', () => { keyboard = false; }, true);
}

export function isKeyboardInput() {
    return keyboard;
}
