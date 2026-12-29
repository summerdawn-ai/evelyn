"""Compare published single-file servers using real browser caches and HTTP requests."""
import os
import shutil
import statistics
import subprocess
import sys
import tempfile
import time
import urllib.request
from contextlib import contextmanager
from pathlib import Path

from playwright.sync_api import sync_playwright

origin = "http://localhost:5317"
fixtures = Path(__file__).resolve().parents[1] / "Summerdawn.Evelyn.Tests/Resources/AppData"
storage = "summerdawn.evelyn.dashboard.chat-state.v1"


@contextmanager
def serve(executable, directory):
    env = dict(os.environ, DOTNET_BUNDLE_EXTRACT_BASE_DIR=str(directory / "extract"),
               Evelyn__DataDirectory=str(directory / "data"))
    if not (directory / "data").exists():
        shutil.copytree(fixtures, directory / "data")
    start = time.monotonic()
    with subprocess.Popen([Path(executable).resolve(), "serve", "--port", "5317"],
                          cwd=directory, env=env, stdout=sys.stderr) as server:
        try:
            while server.poll() is None and time.monotonic() - start < 30:
                try:
                    with urllib.request.urlopen(origin + "/check", timeout=10) as response:
                        assert response.status == 200
                    break
                except urllib.error.URLError:
                    time.sleep(.01)
            else:
                raise RuntimeError("Server did not become ready")
            yield round((time.monotonic() - start) * 1000)
        finally:
            server.terminate()
            try:
                server.wait(timeout=5)
            except subprocess.TimeoutExpired:
                server.kill()


def measure(browser, executables):
    results = {exe: [] for exe in executables}
    for run in range(5):
        for executable in (executables if run % 2 == 0 else reversed(executables)):
            results[executable].append(sample_run(browser, executable))
            print(executable, results[executable][-1], flush=True)
    for executable, samples in results.items():
        print(executable, "Median (server ms, cold ms/bytes, warm ms/bytes)",
              list(map(statistics.median, zip(*samples))))


def sample_run(browser, executable):
    with tempfile.TemporaryDirectory() as directory, serve(executable, Path(directory)) as ready:
        page = browser.new_page()
        page.add_init_script("""
            performance.setResourceTimingBufferSize(2000);
            new MutationObserver((_, observer) => {
                if (document.querySelector('textarea[aria-label="Ask Evelyn"]:enabled')) {
                    window.ready = performance.now();
                    observer.disconnect();
                }
            }).observe(document, {subtree:true, childList:true, attributes:true});
        """)
        sample = [ready]
        for navigate in (lambda: page.goto(origin), page.reload):
            navigate()
            page.wait_for_function("window.ready > 0")
            page.wait_for_load_state("networkidle")
            sample.extend(page.evaluate("""() => [Math.round(window.ready),
                ['navigation','resource'].flatMap(t => performance.getEntriesByType(t))
                    .reduce((total, e) => total + e.transferSize, 0)]"""))
        page.context.close()

    return sample


if __name__ == "__main__":
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(executable_path=shutil.which("chromium"))
        measure(browser, sys.argv[1:])
