"""Exercise a live server, then restart it in place without clearing Chromium's cache."""
from pathlib import Path
import shutil
import sys
import tempfile

from playwright.sync_api import sync_playwright

from measure import origin, serve, storage


def assets(page):
    return page.evaluate("""() => [document.querySelector('script[src]').src,
        document.querySelector('link[rel=stylesheet]').href]""")


def check(page, directory, first, second):
    page.on("pageerror", lambda error: print(error, file=sys.stderr))
    with serve(first, directory):
        page.goto(origin + "/settings")
        page.get_by_text("Peers", exact=False).first.wait_for()
        page.reload()
        page.get_by_text("Peers", exact=False).first.wait_for()
        page.goto(origin)
        page.locator("textarea:enabled").fill("Count from one to twenty in words. Do not use tools.")
        before = assets(page)
        page.evaluate("""() => {
            window.updates = 0;
            new MutationObserver(() => updates++).observe(document.querySelector('#app'),
                {subtree:true, characterData:true, childList:true});
        }""")
        with page.expect_response("**/api/agent", timeout=90000) as result:
            page.locator("button").filter(has_text="Send").click()
        assert result.value.ok and "text/event-stream" in result.value.headers["content-type"]
        page.locator("textarea:enabled").wait_for(timeout=90000)
        print("DOM updates", page.evaluate("updates"))
        state = page.evaluate("key => JSON.parse(localStorage.getItem(key))", storage)
        assert state, page.locator("body").inner_text()
        chat = state["conversations"][0]
        assert chat["conversationId"] and chat["messages"][-1]["text"]
        page.reload()
        page.locator("textarea:enabled").wait_for()
        assert assets(page) == before

    with serve(second, directory):
        response = page.reload()
        assert response.headers["cache-control"] == "no-cache"
        page.locator("textarea:enabled").wait_for()
        assert all(a != b for a, b in zip(before, assets(page)))
        assert page.locator("h1").inner_text() == "Updated chat"
        assert page.evaluate("getComputedStyle(document.body).backgroundColor") == "rgb(240, 240, 240)"
        assert page.evaluate("key => JSON.parse(localStorage.getItem(key))", storage) == state
        assert chat["messages"][-1]["text"] in page.locator("section").inner_text()
        print("Upgrade passed")


if __name__ == "__main__":
    with sync_playwright() as playwright, tempfile.TemporaryDirectory() as directory:
        browser = playwright.chromium.launch(executable_path=shutil.which("chromium"))
        check(browser.new_page(), Path(directory), *sys.argv[1:])
