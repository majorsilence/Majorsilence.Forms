#!/usr/bin/env python3
"""Runs tests/Majorsilence.Forms.Media.BrowserTests in a headless Chromium-based browser.

    dotnet publish tests/Majorsilence.Forms.Media.BrowserTests -c Release -o out
    python3 .github/scripts/media-browser-test.py out/wwwroot [--scale=2] [--serve]

The clips need H.264 and AAC, so this is Chrome, Edge or Brave and not a bare Chromium. CHROME names the browser,
CHROME_ARGS adds switches, and MF_BROWSER_PROFILE puts the throwaway profile somewhere else (a snap package cannot
see /tmp). --serve starts no browser and prints the address, to look for oneself.

Exit code 0 when every case passed, 1 when one failed, 2 when the run could not happen.
"""

import functools
import http.server
import os
import shutil
import signal
import subprocess
import sys
import tempfile
import threading
import time

MEDIA = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "tests", "Majorsilence.Forms.Media.Tests", "Media")
lines = []
done = threading.Event()


class Handler(http.server.SimpleHTTPRequestHandler):
    extensions_map = {**http.server.SimpleHTTPRequestHandler.extensions_map, ".wasm": "application/wasm", ".js": "text/javascript"}

    def __init__(self, *args, allow_origin=False, **kwargs):
        self.allow_origin = allow_origin
        super().__init__(*args, **kwargs)

    def log_message(self, *args):
        pass

    def end_headers(self):
        if self.allow_origin:
            self.send_header("Access-Control-Allow-Origin", "*")
        super().end_headers()

    def translate_path(self, path):
        clean = path.split("?")[0]
        if clean.startswith("/media/"):
            return os.path.join(MEDIA, os.path.basename(clean))
        return super().translate_path(path)

    def do_POST(self):
        line = self.rfile.read(int(self.headers.get("Content-Length", 0))).decode("utf-8", "replace")
        lines.append(line)
        print(line, flush=True)
        self.send_response(204)
        self.end_headers()
        if line.startswith("done:"):
            done.set()


def serve(directory, allow_origin=False):
    """A server on a port of its own, which to a browser is an origin of its own."""
    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(Handler, directory=directory, allow_origin=allow_origin))
    threading.Thread(target=server.serve_forever, daemon=True).start()
    return f"http://127.0.0.1:{server.server_address[1]}/"


def end(browser, profile):
    browser.terminate()
    try:
        browser.wait(10)
    except subprocess.TimeoutExpired:
        browser.kill()
    # A launcher can outlive its terminate(): end whatever still uses the throwaway profile, by process id.
    if os.path.isdir("/proc"):
        for pid in filter(str.isdigit, os.listdir("/proc")):
            try:
                with open(f"/proc/{pid}/cmdline", "rb") as cmdline:
                    if f"--user-data-dir={profile}".encode() in cmdline.read():
                        os.kill(int(pid), signal.SIGKILL)
            except OSError:
                pass
        time.sleep(1)


def main():
    arguments = [a for a in sys.argv[1:] if not a.startswith("--")]
    if len(arguments) != 1 or not os.path.isfile(os.path.join(arguments[0], "index.html")):
        print(__doc__, file=sys.stderr)
        return 2

    page = serve(arguments[0])
    query = f"?cors={serve(MEDIA, allow_origin=True)}&nocors={serve(MEDIA)}"
    address = page + "index.html" + query

    if "--serve" in sys.argv:
        print(address, flush=True)
        threading.Event().wait()

    chrome = os.environ.get("CHROME") or next(filter(None, map(shutil.which, ["google-chrome", "chrome", "brave", "microsoft-edge"])), None)
    if chrome is None:
        print("No browser found; set CHROME.", file=sys.stderr)
        return 2

    profile = os.environ.get("MF_BROWSER_PROFILE") or tempfile.mkdtemp(prefix="mf-media-browser-")
    scale = [a.replace("--scale=", "--force-device-scale-factor=") for a in sys.argv[1:] if a.startswith("--scale=")]
    browser = subprocess.Popen(
        [chrome, "--headless=new", f"--user-data-dir={profile}", "--no-first-run", "--mute-audio",
         "--autoplay-policy=no-user-gesture-required", "--window-size=1000,700", *scale,
         *os.environ.get("CHROME_ARGS", "").split(), address],
        stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

    try:
        finished = done.wait(float(os.environ.get("MF_CHECK_TIMEOUT_S", "420")))
    finally:
        end(browser, profile)
        shutil.rmtree(profile, ignore_errors=True)

    if not finished:
        print("The page did not finish.", file=sys.stderr)
        return 2
    return 0 if lines[-1].endswith(" 0 failed") else 1


if __name__ == "__main__":
    sys.exit(main())
