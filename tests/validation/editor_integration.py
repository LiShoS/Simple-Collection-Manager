"""Actual editor + .NET core + isolated SQLite. Only the native message transport is substituted."""

from browser_fixture import *
import subprocess

project = root / "tests/Scm.Tests"
dll = project / "bin" / "Release" / "net10.0" / "Scm.Tests.dll"
subprocess.run(["dotnet", "build", str(project), "-c", "Release", "--nologo"], check=True)
with subprocess.Popen(
    ["dotnet", str(dll), "--editor-bridge"],
    stdin=subprocess.PIPE,
    stdout=subprocess.PIPE,
    text=True,
    encoding="utf-8",
) as core:

    def database(message):
        core.stdin.write(json.dumps(message) + "\n")
        core.stdin.flush()
        return json.loads(core.stdout.readline())

    try:
        with sync_playwright() as pw:
            browser = pw.chromium.launch(
                executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"),
                args=["--no-sandbox"],
                headless=True,
            )
            p, errors = make_page(browser, 1280, 850, database=database)
            p.set_default_timeout(5000)
            p.locator(".gallery-add-card").click()
            p.get_by_label("Title", exact=True).fill("Édition 作品")
            p.get_by_label("Release date", exact=True).fill("29/02/2024")
            p.get_by_label("Pages", exact=True).fill("1e100")
            save = p.get_by_role("button", name="Save item", exact=True)
            save.click()
            p.locator("#modalNotice").wait_for(state="visible")
            check(
                "number" in p.locator("#modalNotice").inner_text().lower()
                and database({"action": "state"})["works"] == [],
                "backend rejects out-of-range value without closing or inserting",
            )
            p.get_by_label("Pages", exact=True).fill("352")
            p.get_by_role("button", name="Add alternative title", exact=True).click()
            p.get_by_label("Alternative title", exact=True).fill("雪国")
            p.get_by_label("Title tags 1", exact=True).fill("Original, 原題, original")
            p.get_by_role("button", name="Add alternative title", exact=True).click()
            p.locator(".alt-title-input").last.fill("Yukiguni")
            p.locator(".alt-title-row").last.get_by_role("button", name="Romaji", exact=True).click()
            p.get_by_role("button", name="Personal", exact=True).click()
            p.locator("#modal").get_by_role("button", name="4 stars").click()
            save.click()
            p.wait_for_selector(".gallery-card")
            saved = database({"action": "state"})["works"][0]
            check(
                saved["PrimaryTitle"] == "Édition 作品"
                and saved["Custom"]["Pages"] == "352"
                and saved["Date"] == "2024-02-29",
                "editor saves Unicode, typed metadata and leap date to SQLite",
            )
            check(saved["AlternativeTitles"] == [
                {"Text":"雪国", "Tags":["Original", "原題"]},
                {"Text":"Yukiguni","Tags":["Romaji"]}], "title tags pass through the editor, validation and SQLite")
            p.close()
            p, again = make_page(browser, 1280, 850, database=database)
            check(
                p.evaluate("works.length===1&&works[0].Custom.Pages==='352'"),
                "fresh browser and reopened database agree",
            )
            check(saved["Rating"] == 4 and p.locator("#detailBody .rating-star.filled").count() == 4,
                  "four stars survive a fresh SQLite connection and browser")
            check(p.locator(".detail-original .title-tag").all_text_contents()==["Original","原題","Romaji"]
                  and p.evaluate("searchEntry(works[0]).includes('romaji')"),
                  "a new browser can display and find the reopened alternative titles")
            p.evaluate("replayHistory(false)")
            p.wait_for_selector("#results .empty")
            check(database({"action": "state"})["works"] == [], "undo via browser persisted")
            p.evaluate("replayHistory(true)")
            p.wait_for_selector(".gallery-card")
            check(
                database({"action": "state"})["works"] == [saved] and not errors + again,
                "redo via browser restored the exact record",
            )
            def click(label):
                p.locator('#modal').get_by_role('button',name=label,exact=True).click()
            def field(label):
                return p.get_by_label(label,exact=True)
            p.evaluate("openSettings('Custom Lists')")
            click('New list')
            p.locator('#confirmText input').fill('Locations')
            p.locator('#confirmYes').click()
            field('Entry name').fill('Osaka')
            click('Add')
            field('New field name').fill('About')
            field('New field type').select_option('Text')
            click('Add field')
            p.get_by_role('textbox',name='About',exact=True).fill("Osaka unit")
            click('Items')
            field('Engine field type').select_option('CustomList')
            field('Engine custom list').select_option(label='Locations')
            field('Pages field type').select_option('Checkbox')
            click('Apply')
            p.locator('#modalNotice').wait_for(state="visible")
            check("Pages" in p.locator('#modalNotice').inner_text() and
                  len(database({"action":"state"})["CustomLists"])==3,"invalid type leaves both lists and fields untouched")
            field('Pages field type').select_option('Number')
            click('Apply')
            click('Close')
            fresh = database({"action":"state"})
            check(len(fresh["CustomLists"])==4 and next(iter(fresh["Profiles"].values()))['Custom']['About']=='Osaka unit',
                  'custom list and entry metadata reach real SQLite')
            p.evaluate("openEditor(works[0])")
            field('Engine').select_option('Osaka')
            click('Save item')
            p.wait_for_selector('#modal',state='hidden')
            p.evaluate("openSettings('Custom Lists')")
            field('Custom list').select_option(label='Locations')
            field('Entry name').fill('Kyoto')
            click('Rename')
            click('Apply')
            click('Close')
            fresh=database({"action":"state"})
            check(fresh['works'][0]['Engine']=='Kyoto' and next(iter(fresh['Profiles'])).endswith(':Kyoto') and not again,
                  'browser rename propagates through SQLite to entry key and linked item')
            browser.close()
    finally:
        core.stdin.close()
        assert core.wait(timeout=10) == 0
print(f"{len(passed)} editor integration checks passed.")
