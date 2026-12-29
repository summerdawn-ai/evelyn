"""Run identical workflows against two published servers and compare rendered pixels."""
import json
import shutil
import sys
import tempfile
from pathlib import Path

from PIL import Image, ImageChops
from playwright.sync_api import expect, sync_playwright

from measure import origin, serve, storage

thread = "254f305b-ca67-4ee7-a495-47a80be1dbdd"
expect.set_options(timeout=15000)


def stream(events):
    return ": keepalive\r\n" + "".join("data: " + json.dumps(event) + "\r\n\r\n" for event in events)


def scenario(page, output, width):
    errors, requests, held = [], [], []
    page.on("pageerror", lambda error: errors.append(str(error)))
    page.set_viewport_size({"width": width, "height": 844 if width == 390 else 900})

    def capture(name):
        page.mouse.move(0, 0)
        page.evaluate("document.activeElement.blur()")
        page.screenshot(path=output / f"{width}-{name}.png", animations="disabled")

    def agent(route):
        payload = route.request.post_data_json
        requests.append(payload)
        question = payload["messages"][0]["content"]
        if question == "Stop":
            held.append(route)
            return
        events = [
            dict(type="RUN_STARTED", threadId=thread),
            dict(type="REASONING_MESSAGE_START", messageId="r"),
            dict(type="REASONING_MESSAGE_CONTENT", messageId="r", delta="**Planning**\nCheck *contacts*."),
            dict(type="REASONING_END"),
            dict(type="TOOL_CALL_START", toolCallId="db", toolCallName="query_database"),
            dict(type="TOOL_CALL_RESULT", toolCallId="db", content=[]),
            dict(type="TOOL_CALL_START", toolCallId="peer", toolCallName="ask_another_agent"),
            dict(type="TOOL_CALL_ARGS", toolCallId="peer", delta='{"agent'),
            dict(type="TOOL_CALL_ARGS", toolCallId="peer", delta='Name":"Luna"}'),
            dict(type="TOOL_CALL_END", toolCallId="peer"),
            dict(type="TOOL_CALL_RESULT", toolCallId="peer", content="Answer"),
            dict(type="TOOL_CALL_START", toolCallId="grant", toolCallName="list_federation_grants"),
            dict(type="TOOL_CALL_RESULT", toolCallId="grant", content={"operation": "listed"}),
            dict(type="TEXT_MESSAGE_START", messageId="a"),
            dict(type="TEXT_MESSAGE_CONTENT", messageId="a", delta="**Maya** lives in "),
            dict(type="TEXT_MESSAGE_CONTENT", messageId="a", delta="Zürich.\n\n- One\n- Two"),
            dict(type="TEXT_MESSAGE_END", messageId="a"),
            dict(type="RUN_FINISHED", threadId=thread)
        ]
        if question == "Error":
            events = [dict(type="RUN_ERROR", message="private failure")]
        elif question == "Incomplete":
            events = [dict(type="RUN_STARTED")]
        route.fulfill(content_type="text/event-stream", body=stream(events))

    def authorized(route):
        route.fulfill(status=200 if route.request.headers.get("x-api-key") == "demo" else 401, body="")

    records = {
        "grants": [dict(id="1", name="Team", policyText="Share public details", apiKey="example")],
        "peers": [dict(id="2", name="Luna", endpointUrl="https://example.org/api/a2a/federation", apiKey="test")]
    }

    def federation(route):
        request = route.request
        if request.headers.get("x-api-key") != "demo":
            return route.fulfill(status=401)
        group, _, identifier = request.url.split("/api/federation/")[1].partition("/")
        items = records[group]
        item = next((i for i in items if i["id"] == identifier), None)
        if request.method == "GET":
            return route.fulfill(json=item or items)
        if request.method == "DELETE":
            items.remove(item)
            return route.fulfill(status=204)
        data = request.post_data_json
        if group == "peers" and not data["skipValidation"]:
            return route.fulfill(status=400, body="Invalid policy endpoint")
        if request.method == "POST":
            item = dict(id="3", apiKey="new-key")
            items.append(item)
        item.update(data)
        route.fulfill(json=item)

    page.route("**/check", authorized)
    page.route("**/api/agent", agent)
    page.route("**/api/federation/**", federation)
    page.goto(origin)
    password = page.locator("#api-key-input")
    password.fill("wrong")
    page.get_by_text("Show", exact=True).click()
    expect(password).to_have_attribute("type", "text")
    password.press("Enter")
    expect(page.get_by_text("Key incorrect.")).to_be_visible()
    password.fill("demo")
    password.press("Enter")
    composer = page.get_by_label("Ask Evelyn")
    expect(composer).to_be_enabled()
    # Both dashboards choose a greeting randomly.
    page.locator("h1").evaluate("(el) => el.textContent = 'Where should we begin?'")
    capture("empty")
    composer.fill("Find")
    composer.press("Shift+Enter")
    composer.press_sequentially("Maya")
    composer.press("Control+Enter")
    expect(page.locator(".agent strong")).to_have_text("Maya")
    expect(composer).to_be_enabled()
    assert requests[0]["messages"][0]["content"] == "Find\nMaya"
    expect(page.locator(".tool-status")).to_have_text(["Got database results", "Got response from Luna", "Share grants retrieved"])
    page.get_by_text("Planning").click()
    expect(page.locator(".reasoning-content em")).to_have_text("contacts")
    capture("chat")
    page.reload()
    expect(page.locator(".agent strong")).to_have_text("Maya")
    for question in ("Error", "Incomplete", "Stop"):
        composer.fill(question)
        composer.press("Enter")
        if question == "Stop":
            page.get_by_label("Stop response").click()
            expect(composer).to_be_enabled()
            expect(page.get_by_role("alert")).to_have_count(0)
            held.pop().abort()
        else:
            expect(page.get_by_role("alert")).to_contain_text("could not complete")
        assert requests[-1]["threadId"] == thread

    page.get_by_label("Settings", exact=True).click()
    expect(page.locator(".settings-row")).to_have_count(2)
    capture("settings")
    for group in ("grants", "peers"):
        kind = group[:-1]
        page.locator(f'a[href="/settings/{group}"]').click()
        expect(page.locator("article")).to_have_count(1)
        capture(group)
        page.get_by_label("Edit " + records[group][0]["name"]).click()
        expect(page.get_by_label("Name", exact=True)).to_have_value(records[group][0]["name"])
        page.reload()
        expect(page.get_by_label("Name", exact=True)).to_have_value(records[group][0]["name"])
        capture("edit-" + group)
        page.get_by_label("Name", exact=True).fill("Updated")
        page.get_by_text("Save", exact=True).click()
        if group == "peers":
            page.get_by_text("Save Without Validation").click()
        expect(page.get_by_label("Edit Updated")).to_be_visible()
        page.get_by_label("Add " + kind).click()
        page.get_by_label("Name", exact=True).fill("New")
        if group == "peers":
            page.get_by_label("Peer endpoint").fill("https://example.org/peer")
            page.get_by_label("Peer API key").fill("test")
        else:
            page.get_by_label("Policy").fill("Test policy")
        page.get_by_text("Save", exact=True).click()
        if group == "peers":
            page.get_by_text("Save Without Validation").click()
        else:
            expect(page.locator("code")).to_have_text("new-key")
            page.get_by_label("Back to grants").click()
        page.get_by_label("Delete New").click()
        page.get_by_text("Cancel", exact=True).click()
        page.get_by_label("Delete New").click()
        page.get_by_text("Delete", exact=True).click()
        expect(page.locator("article")).to_have_count(1)
        page.get_by_label("Back to settings").click()

    page.go_back()
    expect(page.locator("h1")).to_have_text("Peers")
    page.go_forward()
    page.get_by_label("Back to chat").click()
    expect(page.locator(".agent strong")).to_have_text("Maya")
    page.get_by_label("New conversation").click()
    expect(page.locator(".message")).to_have_count(0)
    assert page.evaluate("key => JSON.parse(localStorage.getItem(key)).conversations[0].messages", storage) == []
    assert not errors, errors
    print("Passed", output, width, flush=True)


if __name__ == "__main__":
    first, second, folder = sys.argv[1:]
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(executable_path=shutil.which("chromium"))
        for executable, label in [(first, "before"), (second, "after")]:
            with tempfile.TemporaryDirectory() as directory, serve(executable, Path(directory)):
                for width in (1440, 390):
                    page = browser.new_page()
                    try:
                        scenario(page, Path(folder) / label, width)
                    finally:
                        page.context.close()
    for path in sorted((Path(folder) / "before").glob("*.png")):
        diff = ImageChops.difference(Image.open(path), Image.open(Path(folder) / "after" / path.name))
        print(path.name, diff.getbbox())
        assert not diff.getbbox(), path
