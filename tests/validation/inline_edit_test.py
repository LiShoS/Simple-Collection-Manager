"""Refinement controls, using the synthetic desktop bridge."""
from browser_fixture import *

with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"), args=["--no-sandbox"], headless=True)
    p, errors = make_page(browser,1280,828)
    p.evaluate("""async()=>{
      const next=clone(state);
      const cfg=next.typeConfig.Game.editor;
      cfg.ExtraFields=['Bought']; cfg.Rules=[{Name:'Bought',Kind:'Caption',Options:[]}]; cfg.Labels={Bought:'Purchase season'};
      await mutation('applySettings',{layout:{Gallery:false},resetWindows:false,templates:[],batch:{ops:[],types:{Game:next.typeConfig.Game},lists:state.preferences.CustomLists,profiles:state.preferences.Profiles}});
      const w=clone(works.find(w=>w.Type==='Game')); w.Custom.Bought='Autumn';
      await mutation('saveWork',{work:w});
    }""")
    check(p.evaluate("catalogueFields.get('@field:bought').label==='Purchase season' && works.some(w=>extraValue(w,'@field:bought')==='Autumn')"),"renamed caption keeps sortable storage key")
    check(p.get_by_role('columnheader').filter(has_text='Purchase season').count()==1,"renamed column caption shown")
    p.get_by_role('button',name='Edit Purchase season',exact=True).first.click()
    p.get_by_role('textbox',name='Purchase season').fill('Winter')
    p.locator('.inline-metadata').get_by_role('button',name='Save',exact=True).click()
    p.wait_for_function("works.some(w=>w.Custom.Bought==='Winter')")
    check(p.evaluate("works.some(w=>w.Custom.Bought==='Winter')"),"quick edit saves typed field through normal mutation")
    p.get_by_role('button',name='Edit Purchase season',exact=True).first.click()
    p.get_by_role('textbox',name='Purchase season').fill('Discarded')
    p.locator('.inline-metadata').get_by_role('button',name='Cancel',exact=True).click()
    check(p.evaluate("!works.some(w=>w.Custom.Bought==='Discarded')"),"quick edit cancellation does not mutate record")
    p.evaluate("openSettings('Types')")
    p.get_by_role('button',name='Rename Purchase season field',exact=True).click()
    p.get_by_role('textbox',name='Field caption').fill('Season acquired')
    p.locator('#confirmYes').click()
    p.get_by_role('button',name='Apply',exact=True).click()
    p.wait_for_function("state.typeConfig.Game.editor.Labels.Bought==='Season acquired'")
    check(p.evaluate("state.typeConfig.Game.editor.ExtraFields.includes('Bought') && works.some(w=>w.Custom.Bought==='Winter')"),"field rename dialog preserves existing storage key and value")
    p.evaluate("openSettings('Shortcuts')")
    check(p.get_by_role('combobox',name='Focus search').count()==1,"shortcuts settings present")
    p.get_by_role('combobox',name='Focus search').select_option('Ctrl+Shift+K')
    p.get_by_role('button',name='Apply',exact=True).click()
    p.wait_for_function("state.preferences.Shortcuts?.Search==='Ctrl+Shift+K'")
    check(p.evaluate("state.preferences.Shortcuts.Search==='Ctrl+Shift+K'"),"shortcut preference applied")
    p.evaluate("closeNow(); document.activeElement.blur()")
    p.keyboard.press('Control+Shift+K')
    check(p.evaluate("document.activeElement.id==='search'"),"configured shortcut focuses search")
    check(not errors,"no uncaught browser errors")
    browser.close()
