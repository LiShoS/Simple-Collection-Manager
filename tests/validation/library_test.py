"""Per-library terminology, templates, rating choices and management through the WebView fixture."""
from browser_fixture import *


with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"),
                                 args=["--no-sandbox"], headless=True)
    p, errors = make_page(browser, 1400, 900)
    p.set_default_timeout(5000)

    def button(label):
        return p.get_by_role("button", name=label, exact=True)

    def text(selector):
        return p.locator(selector).text_content()

    def edit_names(one, many):
        p.get_by_label("Singular", exact=True).fill(one)
        p.get_by_label("Plural", exact=True).fill(many)
        button("Apply").click()
        p.wait_for_function("s=>state.preferences.ItemTypeLabel===s", arg=many)

    p.locator("#settings").click()
    button("General").click()
    check(button("Delete").is_disabled() and button("Rename").is_enabled(), "sole library rename enabled and delete disabled")
    p.get_by_label("Singular", exact=True).fill("   ")
    button("Apply").click()
    check(p.locator("#modalNotice").is_visible(), "blank term blocked")
    edit_names("Unit", "Units")
    screenshot(p, "library-management.png")
    button("Close").click()
    check(text("#sectionTitle") == "All units" and text("#addWork") == "New unit" and
          "125 of 125 units" in text("#count"), "Units screenshot case fixed")
    check("Missing units" in text("#navigation") and "Units" in text("#navigation") and
          text("#detailHeading") == "Unit details" and button("Edit unit").is_visible(),
          "navigation, header, detail panel and edit action agree")
    check(p.locator("#sort").get_attribute("aria-label") == "Sort units" and
          p.locator("#detailToggle").get_attribute("title") == "Close unit details" and
          p.locator("#results").get_attribute("aria-label") == "Units", "accessible names follow custom terms")
    p.evaluate("toggleNav('Type','Manga')")
    check(text("#addWork") == "New unit" and text(".gallery-add-card") == "New unit", "custom noun independent from selected type")
    p.locator(".gallery-add-card").click()
    check(text("#modalTitle") == "New unit" and p.get_by_label("Type", exact=True).input_value() == "Manga" and
          button("Save unit").is_visible(), "typed creation keeps actual type and custom noun")
    button("Cancel").click()
    p.locator("#newProfile").click()
    p.get_by_label("Library name", exact=True).fill("Arcade")
    p.get_by_label("Collection template", exact=True).select_option("Games")
    check(p.get_by_label("Singular", exact=True).input_value() == "Game" and
          p.get_by_label("Plural", exact=True).input_value() == "Games" and "RPG, Action" in text("#modalBody"),
          "Games previews nouns and starting types")
    screenshot(p, "choose-games.png")
    p.locator("#modalFooter .primary").click()
    p.wait_for_function("state.profile==='Arcade'")
    check(text("#sectionTitle") == "All games" and text("#addWork") == "New game" and
          "0 of 0 games" in text("#count") and "first game" in text("#results"),
          "empty library has correct terms and cleared filters")
    p.evaluate("toggleNav('Type','Action')")
    p.locator(".gallery-add-card").click()
    check(text("#modalTitle") == "New game" and p.get_by_label("Type", exact=True).input_value() == "Action",
          "Action is a game type")
    p.get_by_label("Title", exact=True).fill("Item in a title")
    button("Personal").click()
    stars = p.locator("#modal .rating-star")
    check(stars.count() == 6 and stars.first.text_content() == "☆" and
          stars.first.get_attribute("aria-pressed") == "true", "editor starts with unrated selected")
    stars.nth(5).click()
    button("Save game").click()
    p.wait_for_selector("#modal", state="hidden")
    check("1 of 1 game ·" in text("#count") and "Item in a title" in text("#detailBody"),
          "singular count and untouched user content")
    check(p.evaluate("works[0].Rating===5 && works[0].Type==='Action'"), "game saved with correct type and score")
    p.locator("#bulkEdit").click()
    p.get_by_label("Field", exact=True).select_option("Rating")
    button("Select all").click()
    check(stars.count() == 6 and stars.first.get_attribute("aria-pressed") == "false", "bulk has no unintentional default")
    stars.first.click()
    button("Select all").click()
    check(stars.first.get_attribute("aria-pressed") == "true", "explicit unrated retained on selection change")
    button("Apply to selected").click()
    p.locator("#confirmYes").click()
    p.wait_for_selector("#modal", state="hidden")
    check(p.evaluate("works[0].Rating===0") and p.locator("#detailBody .unrated").get_attribute("aria-pressed") == "true",
          "bulk clears with first star")
    p.evaluate("reset()")
    screenshot(p, "games-dark.png")
    p.evaluate("openSettings('General')")
    edit_names("Person", "People")
    button("Close").click()
    check(text("#sectionTitle") == "All people" and text("#addWork") == "New person" and "1 person ·" in text("#count"),
          "irregular singular and plural independent")
    p.locator("#profileSelect").select_option("Default")
    p.wait_for_function("state.profile==='Default'")
    check(text("#sectionTitle") == "Manga" and text("#addWork") == "New unit" and p.evaluate("nav.Type==='Manga'"), "per-library terms and view restored")
    p.evaluate("openSettings('General')")
    button("Rename").click()
    p.get_by_label("Rename library", exact=True).fill("Archive")
    p.locator("#confirmYes").click()
    p.wait_for_function("state.profile==='Archive'")
    check(p.evaluate("works.length===125&&!state.profiles.includes('Default')"), "rename active Default without losing records")
    button("Delete").click()
    p.locator("#confirmYes").click()
    p.wait_for_function("state.profile==='Arcade'")
    check(button("Delete").is_disabled() and p.evaluate("state.profiles.length===1 && works.length===1") and
          text("#sectionTitle") == "All people", "active delete switches library and guards last library")
    button("Close").click()
    p.evaluate("openSettings('General')")
    edit_names("Manga", "Manga")
    button("Close").click()
    check(text("#sectionTitle") == "All manga" and text("#addWork") == "New manga", "identical nouns supported")
    check(not errors, "no uncaught UI errors")
    p.close()

    p, errors = make_page(browser, 510, 420, light=True, popup={"kind": "newProfile"})
    p.get_by_label("Collection template", exact=True).select_option("Music")
    p.get_by_label("Library name", exact=True).fill("Collection")
    check("All albums" in text("#modalBody") and p.evaluate("$('modalBody').scrollWidth <= $('modalBody').clientWidth"),
          "native popup uses the same responsive creation form")
    screenshot(p, "new-music-light.png")
    p.locator("#modalFooter .primary").click()
    p.wait_for_function("window.__closedPopup")
    check(p.evaluate("state.preferences.ItemSingular==='Album' && state.choices.Type[0]==='Studio'") and not errors,
          "popup creates and activates selected template")
    browser.close()
print(f"{len(passed)} library checks passed.")
