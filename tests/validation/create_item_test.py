"""Creation card, contextual labels, and native popup routing."""
from browser_fixture import *


def creation(page):
    return page.locator("#results .gallery-add-card")


def check_label(page, name):
    check(page.locator("#addWork").inner_text() == name and
          creation(page).count() == 1 and creation(page).inner_text() == name,
          name + " label on both creation controls")


def geometry(page):
    return page.evaluate("""()=>{const add=document.querySelector('.gallery-add-card');
      const grid=add.parentElement, a=add.getBoundingClientRect(), g=grid.getBoundingClientRect();
      return grid.lastElementChild===add && a.width>0 && a.height>0 && a.left>=g.left-1 &&
        a.right<=g.right+1 && a.bottom<=g.bottom+1 &&
        [...grid.querySelectorAll('[data-work]')].every(c=>{
          const r=c.getBoundingClientRect();
          return Math.abs(a.width-r.width)<1 &&
            (a.left>=r.right-1 || a.right<=r.left+1 || a.top>=r.bottom-1 || a.bottom<=r.top+1)
        })}""")


with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"),
                                args=["--no-sandbox"], headless=True)
    p, errors = make_page(browser, 1440, 900, cover_heights=[160,300,450,600])
    p.set_default_timeout(8000)
    check(creation(p).count() == 0, "creation card does not appear on first of three pages")
    p.locator("#next").click()
    check(creation(p).count() == 0, "creation card does not appear on intermediate page")
    p.locator("#next").click()
    check_label(p, "New item")
    check(p.locator("[data-work]").count() == 29 and p.evaluate("works.length===125 && resultOrder.length===29"),
          "creation card excluded from record counts and navigation")
    p.evaluate("()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(done)))")
    check(geometry(p), "last card fits gallery column without overlap")
    p.evaluate("toggleNav('Type','Manga')")
    check_label(p, "New Manga")
    before = p.evaluate("works.length")
    creation(p).click()
    p.wait_for_selector("#modal[open]")
    check(p.get_by_label("Type", exact=True).input_value() == "Manga" and
          p.locator("#modalTitle").inner_text() == "New Manga",
          "creation card preselects the filtered type")
    p.get_by_role("button", name="Cancel", exact=True).click()
    check(p.evaluate("works.length") == before, "cancelling never creates a blank record")
    p.locator("#addWork").click()
    p.wait_for_selector("#modal[open]")
    check(p.get_by_label("Type", exact=True).input_value() == "Manga", "header preselects the filtered type")
    p.get_by_label("Title", exact=True).fill("New manga fixture")
    p.get_by_role("button", name="Save item").click()
    p.wait_for_selector("#modal", state="hidden")
    check(p.evaluate("works.length===126 && works.some(w=>w.PrimaryTitle==='New manga fixture'&&w.Type==='Manga')"),
          "save adds exactly one correctly typed item")
    check_label(p, "New Manga")
    p.evaluate("toggleNav('Type','Manga')")
    check(p.locator("#addWork").inner_text() == "New item", "clearing category restores generic header")
    p.evaluate("toggleNav('Type','Video')")
    check_label(p, "New Video")
    check(p.locator("[data-work]").count() == 0 and creation(p).bounding_box()["y"] < 500,
          "empty type shows immediately visible creation card")
    creation(p).focus()
    p.keyboard.press("Enter")
    p.wait_for_selector("#modal[open]")
    check(p.get_by_label("Type", exact=True).input_value() == "Video", "keyboard activates creation card")
    p.evaluate("closeNow();reset();query='no-matching-title';renderAll()")
    check_label(p, "New item")
    check(p.locator("[data-work]").count() == 0, "no-match search retains creation action")
    p.evaluate("""()=>{query='';state.choices.Type.push('Long custom collection type for narrow windows');
      toggleNav('Type','Long custom collection type for narrow windows')}""")
    p.set_viewport_size({"width":800,"height":680})
    check(p.evaluate("""()=>{const a=$('addWork').getBoundingClientRect(), h=document.querySelector('.heading-row').getBoundingClientRect();
      return a.right<=h.right+1 && a.left>=h.left-1}"""), "long custom type fits narrow header")
    p.set_viewport_size({"width":1440,"height":900})
    p.evaluate("reset();state.preferences.FitCoverHeight=false;page=2;renderAll()")
    check(geometry(p), "creation card fits uniform gallery")
    p.evaluate("state.preferences.FitCoverHeight=true;state.preferences.GroupBy='Type';state.preferences.ContinuousScroll=true;renderAll()")
    check(creation(p).count()==1 and geometry(p), "grouped continuous gallery has a single final creation card")
    p.evaluate("""()=>{const sample=works[0];updateState({...state,delta:null,
      works:Array.from({length:1100},(_,i)=>({...sample,Id:String(i),PrimaryTitle:'Test '+i,Cover:''})),
      preferences:{...state.preferences,ContinuousScroll:true,GroupBy:'None'}});renderAll()}""")
    p.locator("#results").evaluate("n=>n.scrollTop=n.scrollHeight")
    p.wait_for_selector(".gallery-add-card")
    check(creation(p).count()==1 and geometry(p) and p.locator("[data-work]").count()<500,
          "creation card mounts once at the virtualized end")
    creation(p).click()
    p.wait_for_selector("#modal[open]")
    check(p.locator("#modalTitle").inner_text() == "New item", "virtual creation card opens generic editor")
    p.evaluate("closeNow()")
    p.locator("#results").evaluate("n=>n.scrollTop=0")
    p.wait_for_function("!document.querySelector('.gallery-add-card')")
    check(creation(p).count()==0, "offscreen final creation card unmounts")
    p.evaluate("updateState({...state,delta:null,works:[]});renderAll()")
    check_label(p,"New item")
    check(p.locator("[data-work]").count()==0 and p.locator("#pager").is_hidden(), "empty library has no phantom page or item")
    check(not errors, "no creation workflow script errors")
    p.close()

    p, errors = make_page(browser, 1440, 900, native=True, light=True)
    p.evaluate("toggleNav('Type','Manga')")
    creation(p).click()
    p.wait_for_function("window.__lastPopup?.initialType==='Manga'")
    descriptor=p.evaluate("window.__lastPopup")
    check(descriptor["kind"]=="editor" and not descriptor["id"], "main routes typed creation to independent popup")
    p.close()
    child, errors = make_page(browser, 850, 700, light=True, popup=descriptor)
    check(child.get_by_label("Type", exact=True).input_value()=="Manga" and
          child.locator("#modalTitle").inner_text()=="New Manga" and not errors,
          "native child receives preselected type")
    browser.close()
print(f"{len(passed)} item creation checks passed.")
