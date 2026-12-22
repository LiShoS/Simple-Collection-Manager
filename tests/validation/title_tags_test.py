"""Alternative titles, keyboard entry, title-specific search and small editor layouts."""
from browser_fixture import *

with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"),
                                 args=["--no-sandbox"], headless=True)
    p, errors = make_page(browser, 1240, 850)
    p.set_default_timeout(5000)
    modal = p.locator("#modal")

    def click(label):
        modal.get_by_role("button", name=label, exact=True).click()

    def add(text):
        click("Add alternative title")
        assert p.evaluate("document.activeElement.classList.contains('alt-title-input')")
        p.locator(".alt-title-input").last.fill(text)

    p.locator("#addWork").click()
    p.get_by_label("Title", exact=True).fill("Northbound")
    add("北へ")
    row = modal.locator(".alt-title-row").first
    row.get_by_role("button", name="Original", exact=True).click()
    row.get_by_role("button", name="English", exact=True).click()
    row.get_by_role("button", name="English", exact=True).click()
    check(p.get_by_label("Title tags 1", exact=True).input_value() == "Original", "shortcut tags toggle independently")
    add("Kita e")
    p.get_by_label("Title tags 2", exact=True).fill("Romaji, Hepburn,  hepburn")
    check(modal.locator(".alt-title-row").last.get_by_role("button", name="Romaji").get_attribute("aria-pressed") == "true",
          "typed labels update the quick choices")
    add("")
    p.get_by_label("Title tags 3", exact=True).fill("Paper edition")
    click("Personal")
    click("Save item")
    check("alternative title 3" in p.locator(".title-error").inner_text() and
          p.evaluate("document.activeElement === document.querySelectorAll('.alt-title-input')[2]"),
          "saving tags without a title returns to the exact field")
    click("Remove alternative title 3")
    check(p.get_by_label("Title tags 2", exact=True).input_value()=="Romaji, Hepburn",
          "switching tabs and removing a row preserve the right labels")
    check(modal.locator(".title-error").count()==0, "removal clears the obsolete validation error")
    screenshot(p, "title-editor-dark.png")
    click("Save item")
    p.wait_for_selector("#modal", state="hidden")
    check(p.evaluate("byId.get(selected).Tags.length===0 && byId.get(selected).AlternativeTitles.length===2"),
          "title tags do not leak into personal tags")
    check(p.locator(".detail-original .title-tag").all_text_contents() == ["Original", "Romaji", "Hepburn"],
          "detail panel renders each title and its own tags")
    p.locator("#search").fill("Hepburn")
    p.locator(".gallery-card .matching-title").wait_for()
    check("Kita e" in p.locator(".gallery-card .matching-title").inner_text(),
          "gallery explains matches on an alternative title label")
    screenshot(p, "title-search.png")
    p.evaluate("openEditor(byId.get(selected),true)")
    check(modal.locator(".alt-title-row").first.get_by_role("button", name="Hepburn").is_visible(),
          "common custom labels become reusable shortcuts")
    click("Remove alternative title 1")
    click("Save item")
    p.wait_for_selector("#modal",state="hidden")
    check(p.evaluate("""works.find(w=>w.PrimaryTitle==='Northbound').AlternativeTitles.length===2 &&
          byId.get(selected).AlternativeTitles.length===1 && byId.get(selected).AlternativeTitles[0].Text==='Kita e'"""),
          "copy keeps its own titles and leaves the source unchanged")
    p.locator("#searchLibraries").click()
    term = modal.get_by_role("textbox", name="Search all libraries")
    term.fill("Hepburn")
    term.press("Enter")
    modal.locator(".result-alternative").first.wait_for()
    check(modal.locator(".result-alternative").count()==2 and "Kita e" in modal.locator(".result-alternative").first.inner_text(),
          "all-library results identify the matching alternative title")
    check(not errors, "no script errors in the alternative title workflow")
    p.close()

    p, errors = make_page(browser, 500, 575, light=True, popup={"kind":"editor","id":""})
    p.set_default_timeout(4500)
    modal = p.locator("#modal")
    add("A long name — 日本語タイトル")
    p.get_by_label("Title tags 1", exact=True).fill("Original, English, International edition")
    check(p.evaluate("""[...document.querySelectorAll('.alt-title-row, .alternative-titles, #modalBody')].every(
        el=>el.scrollWidth <= el.clientWidth + 1)"""), "narrow popup keeps names and tags inside the scroll area")
    check(p.locator(".alt-title-row .pictogram").is_visible() and
          modal.get_by_role("button",name="Save item").is_visible(), "narrow popup exposes remove and save")
    screenshot(p, "title-editor-small.png")
    check(not errors, "no script errors in light editor popup")
    browser.close()
