"""Cross-feature checks for template copies, metadata, facets and file assignments."""
from browser_fixture import *

with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"),
                                 args=["--no-sandbox"], headless=True)
    p, errors = make_page(browser, 1150, 800)
    p.set_default_timeout(4500)

    def click(name):
        p.get_by_role("button", name=name, exact=True).click()

    def control(label):
        return p.get_by_label(label, exact=True)

    def add_field(name, kind):
        control("New field name").fill(name)
        control("New field type").select_option(kind)
        click("Add field")
        check(control(name+" field type").input_value() == kind, "field created in list "+name)

    p.evaluate("openSettings('Templates')")
    control("Edit template").select_option("Games")
    check(control("Plural").bounding_box()["x"] < control("Singular").bounding_box()["x"], "plural on left")
    screenshot(p, 'templates.png')
    add_field("Bought", "Date")
    click("Delete Artist field")
    control("Restore built-in field").select_option("Creator")
    check(control("Artist").is_checked(), "built-in can be restored")
    click("Delete Engine field")
    control("Template type").select_option("Action")
    check(not control("Bought field type").count(), "type-specific template change")
    control("Template type").select_option("RPG")
    click("Duplicate template")
    p.locator("#confirmText input").fill("My games")
    p.locator("#confirmYes").click()
    p.wait_for_function("state.templates.some(t=>t.Name==='My games')")
    check(not p.evaluate("state.typeConfig.Game.editor.ExtraFields.includes('Bought')"), "template save leaves library alone")
    click("Apply")
    control("Edit template").select_option("My games")
    click("Rename template")
    p.locator("#confirmText input").fill("Personal games")
    p.locator("#confirmYes").click()
    click("Apply")
    check(p.evaluate("state.templates.some(t=>t.Name==='Personal games') && !state.templates.some(t=>t.Name==='My games')"),
          "renaming a template replaces the original in one Apply")
    click("Close")
    p.locator("#newProfile").click()
    control("Collection template").select_option("Personal games")
    control("Library name").fill("Example")
    p.locator("#modal").get_by_role("button", name="Create library", exact=True).click()
    p.wait_for_function("state.profile==='Example'")
    p.evaluate("openSettings('Types')")
    check(control("Bought").is_checked() and not control("Engine").count(), "new library inherits editor changes")
    add_field("Hours", "Number")
    control("Bought").uncheck()
    click("Apply")
    p.wait_for_function("state.typeConfig.RPG.editor.HiddenFields.includes('Bought')")
    click("Close")
    p.locator("#addWork").click()
    check(not control("Bought").count() and control("Hours").count()==1, "hidden custom field absent in editor")
    control("Title").fill("Sample game")
    click("Files & editions")
    click("Add edition")
    for kind in ["Folder","Video","Audio","Image"]:
        control(kind).check()
    for label, path in [("Audio file","music.mp3"),("Video file","intro.mp4"),("Image file","scan.png"),("File / executable","app.exe")]:
        control(label).fill(path)
    control("Other").uncheck()
    check(not control("Arguments").count() and not control("File / executable").count(), "unchecked Other hides launch arguments")
    control("Audio").uncheck()
    control("Audio").check()
    check(control("Audio file").input_value()=="music.mp3", "toggle preserves path")
    screenshot(p, 'media-types.png')
    click("Add edition")
    check(control("Other").last.is_checked() and not control("Other").first.is_checked(), "independent media by edition")
    click("Save game")
    p.wait_for_selector("#modal",state="hidden")
    check(control("Edition file").input_value()=="Video" and p.evaluate("works[0].Editions[0].Path=='app.exe'"),"disabled executable retained and skipped")
    control("Edition file").select_option("Audio")
    check(p.locator("#details .path").first.text_content()=="music.mp3", "active media path shown")
    p.evaluate("""async()=>{
      openSettings('Types');
      state.typeConfig.RPG.editor.HiddenFields=[];
      markSettings();
      await applySettings();
      closeNow();
      const rows=[['Old','31/12/2024','10'],['New','01/01/2025','0'],['Third','2025-01-01','-2'],['Fourth','','']];
      const base=works[0];
      for(const [i,[PrimaryTitle,bought,Hours]] of rows.entries()){
        await mutation('saveWork',{work:{...base,Id:i?String(i):base.Id,PrimaryTitle,Custom:{bought,Hours}}});
      }
      await pref({AdvancedFilters:true});
    }""")
    p.locator("#sort").select_option("+@field:bought")
    p.wait_for_function("state.preferences.CustomSort==='+@field:bought'")
    check(p.evaluate("viewRows[0].PrimaryTitle==='Old'"), "chronological day-first sort")
    p.locator("#sort").select_option("+@field:hours")
    check(p.evaluate("viewRows.map(w=>w.PrimaryTitle==='Old'?0:w.Id).join('')==='2103'"),"numeric sort, zero and blank")
    p.locator("#sort").select_option("-@field:hours")
    check(p.evaluate("viewRows.map(w=>w.PrimaryTitle==='Old'?0:w.Id).join('')==='0123'"),"descending puts blanks last")
    p.locator("#group").select_option("@field:bought")
    check(p.evaluate("grouped(viewRows).length===3"), "ISO and day-first dates grouped together")
    p.locator("#advanced select[aria-label=Bought]").select_option("01/01/2025")
    check(p.evaluate("viewRows.length===2"), "date facet intersection")
    p.evaluate("state.preferences.Gallery=false;renderAll()")
    check(p.get_by_role("button",name="Hours",exact=True).count()>0, "table column available")
    check(not errors, "no script errors")
    print(len(passed), "customization checks passed.")
    browser.close()
