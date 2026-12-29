"""Continue a live conversation through an ordinary reload onto a newer binary."""
import json
import shutil
import subprocess
import sys
import tempfile
import time
import urllib.request
from pathlib import Path

from playwright.sync_api import expect, sync_playwright

from measure import origin, serve, storage


def turn(page, question):
    page.get_by_label("Ask Evelyn").fill(question)
    with page.expect_response("**/api/agent", timeout=90000) as result:
        page.get_by_label("Send message").click()
    response = result.value
    assert response.ok and "text/event-stream" in response.headers["content-type"]
    expect(page.get_by_label("Ask Evelyn")).to_be_enabled(timeout=90000)
    expect(page.get_by_role("alert")).to_have_count(0)
    return response.request.post_data_json["threadId"]


def check(page, directory, first, second):
    def history():
        return page.evaluate("key => JSON.parse(localStorage.getItem(key))", storage)

    with serve(first, directory):
        page.goto(origin)
        turn(page, "Count from one to ten in words. Do not use tools.")
        before = history()
        chat = before["conversations"][0]
        assert chat["conversationId"] and chat["messages"][-1]["text"]
        page.reload()
        expect(page.get_by_label("Ask Evelyn")).to_be_enabled()

    with serve(second, directory):
        response = page.reload()
        assert response.headers["cache-control"] == "no-cache"
        expect(page.get_by_label("Ask Evelyn")).to_be_enabled()
        cached = page.request.get(origin, headers={"If-None-Match": response.headers["etag"]})
        assert cached.status == 304
        for selector, attribute in [('script[src^="/assets/"]', "src"), ('link[href^="/assets/"]', "href")]:
            path = page.locator(selector).get_attribute(attribute)
            asset = page.request.get(origin + path)
            assert asset.ok and "immutable" in asset.headers["cache-control"]
        assert page.request.get(origin + "/appsettings.json").headers["cache-control"] == "no-store"
        assert history() == before
        expect(page.locator(".agent .bubble").last).not_to_be_empty()
        assert turn(page, "Now count backwards. Do not use tools.") == chat["conversationId"]
        assert len(history()["conversations"][0]["messages"]) > len(chat["messages"])
        page.goto(origin + "/settings/grants")
        page.locator(".settings-section").wait_for()
        page.reload()
        page.locator(".settings-section").wait_for()
        expect(page.locator(".federation-error:visible")).to_have_count(0)

        # Exercise dashboard-only hosting on another origin against the combined server.
        url = "http://localhost:5318"
        with subprocess.Popen([Path(second).resolve(), "serve", "dashboard", "--api", origin + "/", "--port", "5318"],
                              cwd=directory) as dashboard:
            try:
                for _ in range(150):
                    if dashboard.poll() is not None:
                        raise RuntimeError("Dashboard failed to start")
                    try:
                        with urllib.request.urlopen(url + "/appsettings.json") as settings:
                            assert json.load(settings)["Api"]["BaseUrl"] == origin + "/"
                        break
                    except urllib.error.URLError:
                        time.sleep(.1)
                else:
                    raise RuntimeError("Dashboard did not become ready")
                with page.expect_response(origin + "/check"):
                    page.goto(url)
                expect(page.get_by_label("Ask Evelyn")).to_be_enabled()
            finally:
                dashboard.terminate()
    print("Upgrade and split hosting passed")


if __name__ == "__main__":
    with sync_playwright() as playwright, tempfile.TemporaryDirectory() as directory:
        expect.set_options(timeout=20000)
        browser = playwright.chromium.launch(executable_path=shutil.which("chromium"))
        check(browser.new_page(), Path(directory), *sys.argv[1:])
