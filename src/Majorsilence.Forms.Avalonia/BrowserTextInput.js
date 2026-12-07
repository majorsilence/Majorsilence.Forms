// Reports key presses and text insertions on the Avalonia host element to BrowserTextInput.cs, which
// decides what (if anything) still has to be delivered. Listens in the capture phase, so the events of
// Avalonia's hidden input element are seen whatever Avalonia does with them.
export function attach(hostId, keyDown, keyUp, beforeInput) {
    const host = document.getElementById(hostId);
    if (!host) return false;

    host.addEventListener("keydown", e => keyDown(e.key), true);
    host.addEventListener("keyup", () => keyUp(), true);
    // A key held while focus leaves never sends its keyup here, and must not be remembered.
    host.addEventListener("focusout", () => keyUp(), true);
    host.addEventListener("beforeinput", e => beforeInput(e.inputType, e.data, e.isComposing), true);
    return true;
}
