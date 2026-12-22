"""Current format workflows tested in Chromium with the desktop fixture."""
from browser_fixture import *

with sync_playwright() as pw:
    browser = pw.chromium.launch(
        executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"),
        args=["--no-sandbox"], headless=True,
    )
    p, errors = make_page(browser, 1040, 720)
    p.set_default_timeout(4500)
    p.evaluate("""() => {
      const next = clone(state);
      const game = next.typeConfig.Game.editor, manga = next.typeConfig.Manga.editor;
      for (const [e, unit] of [[game,'GB'],[manga,'MB']]) {
        e.ExtraFields=['Size', 'Size~Game', 'Length'];
        e.Rules=[{Name:'Size',Kind:'Number',Unit:unit,Options:[]},
          {Name:'Length',Kind:'Duration',Options:[]}];
        e.VisibleFields = e.VisibleFields.filter(k => k !== 'Creator');
      }
      game.BuiltIns = {Date:{Name:'Date', Kind:'Caption', Options:[]}};
      next.works=works.slice(0,3).map((w,i)=>({...w,Type:i===2?'Manga':'Game',
        Custom:{Size:'10',Length:['1.9','1.2','1.01'][i]}}));
      updateState(next); renderAll();
    }""")
    check(p.evaluate("""() => catalogueFields.has('@field:size~manga') &&
        catalogueFields.get('@field:size~game').types.length===1 &&
        catalogueFields.has(extraKey('Size~Game'))"""), "units and literal separator characters cannot collide")
    check(p.evaluate("""() => extraSort(works[0], '@field:length')===1.9 &&
        extraChoices('@field:length').join(',')==='1.01,1.2,1.9'"""), "fractional durations retain distinct values")
    p.locator("#bulkEdit").click()
    modal = p.locator("#modal")
    field = modal.get_by_label("Field", exact=True)
    check(not field.locator('option[value="Creator"]').count(), "bulk options exclude hidden starter fields")
    field.select_option("@field:size~game")
    modal.get_by_role("button", name="Select all", exact=True).click()
    check(modal.locator('input[type="checkbox"]:checked').count() == 2, "bulk select all respects field scope")
    field.select_option("@field:size~manga")
    check(modal.get_by_role("button", name="Apply to selected").is_disabled(), "stale incompatible selection cannot commit")
    field.select_option("@builtin:Date~Game")
    check(modal.get_by_role("button", name="Apply to selected").is_enabled(), "matching retyped field can be edited")
    modal.get_by_role("button", name="Cancel", exact=True).click()
    p.evaluate("""() => {
        const w = clone(works[0]), e = state.typeConfig.Game.editor;
        w.Date='Autumn';
        e.VisibleFields=e.VisibleFields.filter(k=>k!=='Date');
        e.RemovedFields=['Date']; delete e.BuiltIns.Date;
        return openEditor(w);
    }""")
    modal.get_by_role("button", name="Save item", exact=True).click()
    p.wait_for_selector("#modal", state="hidden")
    check(p.evaluate("works[0].Date === 'Autumn'"), "editing an unrelated field preserves a removed date caption")
    check(p.evaluate("""() => [
        ['image.WEBP','Image'],['album.FLAC','Audio'],['feature.MKV','Video'],['run.exe','Other']
      ].every(([path,kind])=>{
        const edition=createEdition('Game',path);
        return editionTargets(edition)[0].join('|')===kind+'|'+path;
      }) && createEdition('Game','folder.png',true).Media.Kinds[0]==='Folder'"""), "new links select the correct edition media")
    p.locator("#batchAdd").click()
    check(modal.get_by_role("button", name="Create records").is_disabled(), "empty batches cannot be submitted")
    for _ in range(2):
        modal.get_by_role("button", name="Choose files…", exact=True).click()
    check(modal.locator(".batch-row").count()==2, "repeated file selections do not duplicate records")
    modal.get_by_role("button", name="Cancel", exact=True).click()
    p.locator("#confirmYes").click()
    p.wait_for_selector("#modal", state="hidden")
    p.evaluate("window.__unavailable = ['Disconnected']")
    p.locator("#searchLibraries").click()
    term = modal.get_by_role("textbox", name="Search all libraries")
    term.fill("No such title in fixture")
    term.press("Enter")
    modal.get_by_text("No matches.", exact=False).wait_for()
    check("Disconnected" in modal.inner_text(), "search empty state identifies inaccessible libraries")
    check(not errors, "no uncaught exceptions on current format workflows")
    browser.close()
