using System;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Threading.Tasks;

namespace Majorsilence.Forms.Essentials
{
    /// <summary>
    /// The web page the app runs in (WebAssembly): a web address opens in a new tab, and mail, phone and text message links go to
    /// whatever the browser has registered for them. Part of the desktop rows, since a browser app without a browser row to
    /// pick gets those.
    /// </summary>
    [SupportedOSPlatform ("browser")]
    internal sealed partial class BrowserLauncherBackend : ILauncherBackend
    {
        private const string ModuleName = "majorsilence-forms-launcher";

        // The new tab must not reach back into this page through window.opener, but asking window.open for "noopener" makes it
        // return null whether or not the tab opened. So: an empty tab first, which says if the popup blocker let it through,
        // then cut the tie, then the address. The app's own page stays where it is for the other schemes too: no document follows.
        internal const string Script = """
            export function openUri(uri, newTab) {
                if (!newTab) {
                    window.location.href = uri;
                    return true;
                }
                const tab = window.open("", "_blank");
                if (!tab) return false;
                tab.opener = null;
                tab.location.href = uri;
                return true;
            }
            """;

        private static Task<JSObject>? module;

        /// <inheritdoc />
        public bool IsSupported => true;

        /// <inheritdoc />
        public async Task<bool> OpenAsync (Uri uri)
        {
            // A data: address, so an app has no script file to deploy. A page with a Content-Security-Policy must allow data: in
            // script-src; where it does not, the import fails and Launcher answers false.
            if (module is null || module.IsFaulted)
                module = JSHost.ImportAsync (ModuleName, "data:text/javascript;charset=utf-8," + Uri.EscapeDataString (Script));

            await module.ConfigureAwait (true);
            return OpenUri (uri.AbsoluteUri, uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        [JSImport ("openUri", ModuleName)]
        private static partial bool OpenUri (string uri, bool newTab);
    }
}
