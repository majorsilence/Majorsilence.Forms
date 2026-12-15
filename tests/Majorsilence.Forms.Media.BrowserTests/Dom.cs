using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;

namespace Majorsilence.Forms.Media.BrowserTests;

// What the page really holds, which is what a hosted video has to be checked against.
internal static partial class Dom
{
    private const string Module = "media-browser-tests";

    private const string Script = """
        const video = () => document.querySelector('video');
        export function count() { return document.querySelectorAll('video').length; }
        export function visible() { const v = video(); return !!v && v.getClientRects().length > 0 && getComputedStyle(v).visibility === 'visible'; }
        export function left() { return video().getBoundingClientRect().left; }
        export function top() { return video().getBoundingClientRect().top; }
        export function width() { return video().getBoundingClientRect().width; }
        export function height() { return video().getBoundingClientRect().height; }
        export function clip() { return video().style.clipPath || 'none'; }
        export function fit() { return video().style.objectFit; }
        export function time() { return video().currentTime; }
        export function hit(x, y) { return document.elementFromPoint(x, y)?.tagName ?? ''; }
        export function click(x, y) {
            const target = document.elementFromPoint(x, y);
            const at = { bubbles: true, composed: true, cancelable: true, clientX: x, clientY: y, pointerId: 1, pointerType: 'mouse', isPrimary: true, button: 0 };
            target.dispatchEvent(new PointerEvent('pointermove', { ...at, button: -1 }));
            target.dispatchEvent(new PointerEvent('pointerdown', { ...at, buttons: 1 }));
            target.dispatchEvent(new PointerEvent('pointerup', { ...at, buttons: 0 }));
        }
        """;

    public static Task Load () => JSHost.ImportAsync (Module, "data:text/javascript;charset=utf-8," + Uri.EscapeDataString (Script));

    [JSImport ("count", Module)] public static partial int Videos ();
    [JSImport ("visible", Module)] public static partial bool Visible ();
    [JSImport ("left", Module)] public static partial double Left ();
    [JSImport ("top", Module)] public static partial double Top ();
    [JSImport ("width", Module)] public static partial double Width ();
    [JSImport ("height", Module)] public static partial double Height ();
    [JSImport ("clip", Module)] public static partial string Clip ();
    [JSImport ("fit", Module)] public static partial string Fit ();
    [JSImport ("time", Module)] public static partial double Time ();
    [JSImport ("hit", Module)] public static partial string Hit (double x, double y);
    [JSImport ("click", Module)] public static partial void Click (double x, double y);
}
