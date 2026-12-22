"""Existing item editor deletion: confirmation, cancellation, recycle and popup routing."""
from browser_fixture import *

with sync_playwright() as pw:
    browser = pw.chromium.launch(
        executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"),
        args=["--no-sandbox"], headless=True,
    )
    p, errors = make_page(browser, 1280, 828)
    item_id = p.evaluate("works[0].Id")
    original_title = p.evaluate("works[0].PrimaryTitle")

    def editor_delete(page):
        return page.locator("#modalFooter").get_by_role("button", name="Delete", exact=True)

    p.evaluate("openEditor()")
    check(editor_delete(p).count() == 0, "new item cannot be deleted")
    p.get_by_role("button", name="Cancel", exact=True).click()
    p.evaluate("openEditor(works[0], true)")
    check(editor_delete(p).count() == 0, "copy draft cannot delete its source")
    p.get_by_role("button", name="Cancel", exact=True).click()

    p.evaluate("openEditor(works[0])")
    check(editor_delete(p).is_visible(), "existing item has Delete in editor footer")
    p.get_by_label("Title", exact=True).fill("An unsaved title")
    editor_delete(p).click()
    check("Unsaved changes will be discarded" in p.locator("#confirmText").inner_text() and
          "Original files will not be deleted" in p.locator("#confirmText").inner_text(),
          "confirmation explains unsaved edits and original files")
    p.locator("#confirmNo").click()
    check(p.locator("#modal").is_visible() and
          p.get_by_label("Title", exact=True).input_value() == "An unsaved title" and
          p.evaluate("(id)=>byId.has(id)", item_id), "cancellation preserves draft and catalogue item")
    editor_delete(p).click()
    p.locator("#confirmYes").click()
    p.wait_for_function("(id)=>!byId.has(id)", arg=item_id)
    p.wait_for_selector("#modal", state="hidden")
    check(p.evaluate("async id=>(await rpc('trash')).some(w=>w.Id===id)", item_id),
          "confirmed deletion sends original record to the recycle bin")
    p.evaluate("id=>mutation('recover',{ids:[id]})", item_id)
    check(p.evaluate("id=>byId.get(id).PrimaryTitle", item_id) == original_title,
          "recovery restores original metadata, not unsaved draft")
    check(not errors, "no inline editor errors")
    p.close()

    p, errors = make_page(browser, 1280, 828, native=True)
    p.evaluate("openEditor(works[0])")
    p.wait_for_function("window.__lastPopup?.kind==='editor'")
    descriptor = p.evaluate("window.__lastPopup")
    check(descriptor["id"] == item_id, "existing item opens native editor")
    p.close()
    child, errors = make_page(browser, 850, 700, popup=descriptor)
    editor_delete(child).click()
    child.locator("#confirmYes").click()
    child.wait_for_function("window.__closedPopup===true")
    check(child.evaluate("async id=>!byId.has(id)&&(await rpc('trash')).some(w=>w.Id===id)", item_id),
          "native editor deletes the correct item and closes")
    check(not errors, "no native popup script errors")
    browser.close()
    print(len(passed), "editor deletion checks passed.")
