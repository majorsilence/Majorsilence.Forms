using System;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Threading.Tasks;

namespace Majorsilence.Forms.Media.Browser
{
    // A <video> element that is never shown, with each frame drawn to a canvas and copied into the sink. The
    // script is carried here and imported from a data: URL, so an application has no file to serve; a page whose
    // content security policy forbids data: scripts cannot use this engine.
    [SupportedOSPlatform ("browser")]
    internal static partial class BrowserMedia
    {
        private const string Module = "majorsilence-media";

        private const string Script = """
            const players = new Map();
            let next = 1;

            export function create(report) {
                const video = document.createElement('video');
                video.preload = 'auto';
                video.playsInline = true;
                const p = { video, report, canvas: null, context: null, pixels: null, maxWidth: 640, maxHeight: 360, callback: 0, closed: false, retry: false, wanted: false, hosted: false };
                const id = next++;
                players.set(id, p);
                video.addEventListener('loadeddata', () => { report('ready', 0); grab(p); });
                video.addEventListener('playing', () => { report('playing', 0); watch(p); });
                video.addEventListener('ended', () => { grab(p); report('ended', 0); });
                video.addEventListener('seeked', () => grab(p));
                video.addEventListener('error', () => {
                    // The server did not answer with CORS headers. Without asking for them it still plays; the frames then
                    // cannot be read, which grab() reports, but sound alone needs none.
                    if (p.retry && !p.closed) {
                        p.retry = false;
                        video.removeAttribute('crossorigin');
                        video.load();
                        if (p.wanted) play(id);
                        return;
                    }
                    report('error', video.error ? video.error.code : 0);
                });
                return id;
            }

            function grab(p) {
                const v = p.video;
                if (p.closed || p.hosted || !v.videoWidth || v.readyState < 2) return;
                const scale = Math.min(1, p.maxWidth / v.videoWidth, p.maxHeight / v.videoHeight);
                const width = Math.max(1, Math.round(v.videoWidth * scale));
                const height = Math.max(1, Math.round(v.videoHeight * scale));
                if (!p.canvas || p.canvas.width !== width || p.canvas.height !== height) {
                    p.canvas = document.createElement('canvas');
                    p.canvas.width = width;
                    p.canvas.height = height;
                    p.context = p.canvas.getContext('2d', { willReadFrequently: true });
                }
                try {
                    p.context.drawImage(v, 0, 0, width, height);
                    p.pixels = p.context.getImageData(0, 0, width, height);
                } catch (e) {
                    p.report('tainted', 0);
                    return;
                }
                // RGBA to the BGRX the sink takes.
                const words = new Uint32Array(p.pixels.data.buffer);
                for (let i = 0; i < words.length; i++) {
                    const w = words[i];
                    words[i] = (w & 0xff00ff00) | ((w & 0xff) << 16) | ((w >>> 16) & 0xff);
                }
                p.report('frame', width * 65536 + height);
            }

            function watch(p) {
                const v = p.video;
                cancel(p);
                if (p.closed || v.paused || v.ended) return;
                const again = () => { grab(p); watch(p); };
                p.callback = v.requestVideoFrameCallback ? v.requestVideoFrameCallback(again) : requestAnimationFrame(again);
            }

            function cancel(p) {
                if (!p.callback) return;
                if (p.video.cancelVideoFrameCallback) p.video.cancelVideoFrameCallback(p.callback);
                else cancelAnimationFrame(p.callback);
                p.callback = 0;
            }

            // Hosted, the element is on the page and shows itself; no frame is copied. It takes no pointer input, so that
            // clicks reach the application underneath.
            export function hosted(id, on, fit) {
                const p = players.get(id);
                p.hosted = on;
                p.video.style.objectFit = fit;
                p.video.style.pointerEvents = on ? 'none' : '';
                p.video.style.margin = '0';
                if (!on) grab(p);
            }
            export function element(id) { return players.get(id).video; }
            export function cap(id, width, height) { const p = players.get(id); p.maxWidth = width; p.maxHeight = height; }
            // Another origin's pixels can be read only if the element asked for them that way before loading.
            export function open(id, url) {
                const p = players.get(id);
                p.retry = new URL(url, location.href).origin !== location.origin;
                if (p.retry) p.video.crossOrigin = 'anonymous';
                p.video.src = url;
            }
            export function openBytes(id, bytes) {
                const p = players.get(id);
                p.blob = URL.createObjectURL(new Blob([bytes.slice()]));
                p.video.src = p.blob;
            }
            export function play(id) {
                const p = players.get(id);
                p.wanted = true;
                p.video.play().catch(e => p.report(e.name === 'NotAllowedError' ? 'refused' : 'rejected', 0));
            }
            export function pause(id) { const p = players.get(id); p.wanted = false; p.video.pause(); cancel(p); }
            export function seek(id, seconds) { players.get(id).video.currentTime = seconds; }
            export function position(id) { return players.get(id).video.currentTime; }
            export function duration(id) { const d = players.get(id).video.duration; return Number.isFinite(d) ? d : -1; }
            export function width(id) { return players.get(id).video.videoWidth; }
            export function height(id) { return players.get(id).video.videoHeight; }
            export function sound(id, volume, muted) { const v = players.get(id).video; v.volume = volume; v.muted = muted; }
            export function rate(id, value) { const v = players.get(id).video; v.defaultPlaybackRate = value; v.playbackRate = value; }
            // The view takes a Uint8Array only, and a canvas hands out the clamped kind.
            export function read(id, view) { const d = players.get(id).pixels.data; view.set(new Uint8Array(d.buffer, d.byteOffset, d.byteLength)); }
            export function close(id) {
                const p = players.get(id);
                p.closed = true;
                cancel(p);
                p.video.pause();
                p.video.removeAttribute('src');
                p.video.load();
                if (p.blob) URL.revokeObjectURL(p.blob);
                players.delete(id);
            }
            """;

        private static Task<JSObject>? import;

        public static string? Probe () => null;

        public static Task Load () => import ??= JSHost.ImportAsync (Module, "data:text/javascript;charset=utf-8," + Uri.EscapeDataString (Script));

        [JSImport ("create", Module)]
        public static partial int Create ([JSMarshalAs<JSType.Function<JSType.String, JSType.Number>>] Action<string, int> report);

        [JSImport ("hosted", Module)]
        public static partial void Hosted (int id, [JSMarshalAs<JSType.Boolean>] bool on, string fit);

        [JSImport ("element", Module)]
        public static partial JSObject Element (int id);

        [JSImport ("cap", Module)]
        public static partial void Cap (int id, int width, int height);

        [JSImport ("open", Module)]
        public static partial void Open (int id, string url);

        [JSImport ("openBytes", Module)]
        public static partial void OpenBytes (int id, byte[] content);

        [JSImport ("play", Module)]
        public static partial void Play (int id);

        [JSImport ("pause", Module)]
        public static partial void Pause (int id);

        [JSImport ("seek", Module)]
        public static partial void Seek (int id, double seconds);

        [JSImport ("position", Module)]
        public static partial double Position (int id);

        [JSImport ("duration", Module)]
        public static partial double Duration (int id);

        [JSImport ("width", Module)]
        public static partial int Width (int id);

        [JSImport ("height", Module)]
        public static partial int Height (int id);

        [JSImport ("sound", Module)]
        public static partial void Sound (int id, double volume, bool muted);

        [JSImport ("rate", Module)]
        public static partial void Rate (int id, double value);

        [JSImport ("read", Module)]
        public static partial void Read (int id, [JSMarshalAs<JSType.MemoryView>] Span<byte> destination);

        [JSImport ("close", Module)]
        public static partial void Close (int id);
    }
}
