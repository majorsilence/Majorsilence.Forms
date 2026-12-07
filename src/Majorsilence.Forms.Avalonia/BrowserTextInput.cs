#if BROWSER
using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Delivers text the browser inserts without a key press or a composition to the focused control, by raising
    /// Avalonia's own TextInput event for it. See <see cref="BrowserInsertedText"/> for which text that is.
    /// </summary>
    internal static partial class BrowserTextInput
    {
        private const string ModuleName = "majorsilence-forms-text-input";

        private static readonly BrowserInsertedText inserted = new ();
        private static bool started;

        [JSImport ("attach", ModuleName)]
        private static partial bool Attach (
            string hostId,
            [JSMarshalAs<JSType.Function<JSType.String>>] Action<string?> keyDown,
            [JSMarshalAs<JSType.Function>] Action keyUp,
            [JSMarshalAs<JSType.Function<JSType.String, JSType.String, JSType.Boolean>>] Action<string?, string?, bool> beforeInput,
            [JSMarshalAs<JSType.Function>] Action input);

        /// <summary>Loads the script and starts listening. Never throws: an app whose page refuses the script (a
        /// Content-Security-Policy without <c>data:</c> in script-src) still runs, taking text from keys and compositions.</summary>
        internal static async Task StartAsync (string hostElementId)
        {
            if (started)
                return;

            try {
                await JSHost.ImportAsync (ModuleName, BrowserAccessibility.ModuleUrl ("Majorsilence.Forms.BrowserTextInput.js")).ConfigureAwait (true);

                // A second call that got here meanwhile must not attach again: each insertion would arrive twice.
                if (started)
                    return;

                started = Attach (hostElementId, inserted.KeyDown, inserted.KeyUp, OnBeforeInput, OnInput);
                if (!started)
                    Console.Error.WriteLine ($"[Majorsilence.Forms] inserted text is not forwarded: no element with id '{hostElementId}'.");
            } catch (Exception ex) {
                Console.Error.WriteLine ($"[Majorsilence.Forms] inserted text is not forwarded: {ex.Message}");
            }
        }

        private static void OnBeforeInput (string? inputType, string? data, bool isComposing)
            => inserted.BeforeInput (inputType, data, isComposing);

        // Only now: the page could still cancel the beforeinput after ours ran, and then no input follows.
        private static void OnInput ()
        {
            if (inserted.Input () is not { } text)
                return;

            // The same route a committed composition takes, so the host's own checks (a disabled owner behind a
            // dialog) apply to it too.
            if (MajorsilenceFormsSingleViewHost.MainHost is { } root
                && TopLevel.GetTopLevel (root)?.FocusManager?.GetFocusedElement () is InputElement target) {
                target.RaiseEvent (new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });
            }
        }
    }
}
#endif
