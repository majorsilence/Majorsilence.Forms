// Reports key presses and text insertions on the Avalonia host element to BrowserTextInput.cs, which
// decides what (if anything) still has to be delivered. Listens in the capture phase, so the events of
// Avalonia's hidden input element are seen whatever Avalonia does with them.
export function attach(hostId, keyDown, keyUp, beforeInput, input) {
    const host = document.getElementById(hostId);
    if (!host) return false;

    host.addEventListener("keydown", e => keyDown(e.key), true);
    host.addEventListener("keyup", () => keyUp(), true);
    // A key held while focus leaves never sends its keyup here, and must not be remembered.
    host.addEventListener("focusout", () => keyUp(), true);
    // beforeinput says what would be inserted; input, which the browser raises only when no handler cancelled the
    // beforeinput, says it was.
    host.addEventListener("beforeinput", e => beforeInput(e.inputType, e.data, e.isComposing), true);
    host.addEventListener("input", () => input(), true);
    return true;
}
