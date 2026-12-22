"""Interaction and geometry checks for opening, ratings and masonry galleries."""
from browser_fixture import *


def settled(page):
    page.evaluate("()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done())))")


def gallery_geometry(page):
    return page.evaluate("""() => {
      const grids = [...document.querySelectorAll('.gallery.masonry')];
      const rects = grids.flatMap(g=>[...g.children].map(c=>c.getBoundingClientRect()));
      const widths = rects.map(r=>r.width);
      return rects.length>1 && Math.max(...widths)-Math.min(...widths)<1 &&
        grids.every(g=>{
          const box=g.getBoundingClientRect();
          const cards=[...g.children].map(c=>c.getBoundingClientRect());
          return cards.every((r,i)=>r.width>0 && r.height>0 && r.left>=box.left-1 &&
            r.right<=box.right+1 && r.bottom<=box.bottom+1 &&
            cards.slice(0,i).every(q=>q.right<=r.left+1 || q.left>=r.right-1 ||
              q.bottom<=r.top+1 || q.top>=r.bottom-1));
        });
    }""")


with sync_playwright() as pw:
    browser = pw.chromium.launch(
        executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"),
        args=["--no-sandbox"], headless=True,
    )
    p, errors = make_page(browser, 1440, 900)
    p.set_default_timeout(5000)
    p.evaluate("""()=>{chooseWork(works[0]);const send=rpc;
      window.actions=[];rpc=(a,d,...args)=>{if(a==='open'){actions.push(d);return Promise.resolve(null)}
        return send(a,d,...args)}}""")
    actions = p.locator("#detailActions")
    buttons = actions.locator(".open-actions button")
    check(buttons.count() == 2 and actions.get_by_text("Windows", exact=True).count() == 0,
          "only Open and Folder in the launch row")
    check(aligned(p, [".open-actions .primary", ".open-actions .pictogram"]) and
          centered(p, ".open-actions .pictogram"), "folder pictogram aligned with Open")
    buttons.first.click()
    actions.get_by_role("button", name="Open folder").click()
    check(p.evaluate("actions.map(a=>a.mode).join(',')==='open,folder' && actions.every(a=>a.id===selected && a.edition===0)"),
          "actions target the selected edition")
    actions.get_by_label("Edition file", exact=True).select_option("Folder")
    p.evaluate("renderDetails()")
    check(actions.get_by_label("Edition file", exact=True).input_value()=="Folder", "redrawing a record preserves the chosen target")
    p.evaluate("chooseWork(resultOrder.find(w=>!w.Editions.length))")
    check(buttons.count()==0 and actions.locator("select").count()==0, "records without editions cannot launch empty targets")
    actions.get_by_role("button", name="Assign files & editions", exact=True).click()
    check(p.get_by_role("button", name="Add edition", exact=True).is_visible(), "empty edition action goes directly to file assignments")
    p.get_by_role("button", name="Cancel", exact=True).click()
    detail = p.locator("#detailBody")
    check(detail.locator(".rating-star").all_text_contents() == ["☆"] + ["★"] * 5, "unrated star followed by five stars")
    for score in range(1, 6):
        detail.locator(".rating-star").nth(score).click()
        p.wait_for_function("score=>byId.get(selected).Rating===score", arg=score)
        check(detail.locator(".rating-star.filled").count() == score, f"{score} stars persist")
    detail.get_by_role("button", name="Unrated").click()
    p.wait_for_function("byId.get(selected).Rating===0")
    check(detail.locator(".rating-star.filled").count() == 0, "clear rating")
    p.evaluate("mutation('undo')")
    check(detail.locator(".rating-star.filled").count() == 5, "undo restores five stars")
    p.evaluate("mutation('redo')")
    check(detail.locator(".rating-star.filled").count() == 0, "redo clears rating")
    p.evaluate("openEditor(byId.get(selected))")
    modal = p.locator("#modal")
    modal.get_by_role("button", name="Personal", exact=True).click()
    modal.get_by_role("button", name="3 stars").click()
    check(p.evaluate("byId.get(selected).Rating===0"), "editor rating stays in draft until save")
    modal.get_by_role("button", name="Save item").click()
    p.wait_for_selector("#modal", state="hidden")
    check(p.evaluate("byId.get(selected).Rating===3"), "three-star editor value saved")
    check(detail.locator(".rating-star[aria-pressed=true]").get_attribute('aria-label') == "3 stars",
          "three-star selection exposed to assistive technology")
    p.locator("#bulkEdit").click()
    modal.get_by_label("Field", exact=True).select_option("Rating")
    modal.get_by_role("button", name="Select all", exact=True).click()
    modal.get_by_role("button", name="2 stars").click()
    modal.get_by_role("button", name="Apply to selected").click()
    p.locator("#confirmYes").click()
    p.wait_for_selector("#modal", state="hidden")
    check(p.evaluate("works.every(w=>w.Rating===2)"), "bulk rating applies to selected records")
    # Cancel an active splitter drag and keep moving the pointer.
    splitter = p.locator("#leftResize")
    box = splitter.bounding_box()
    initial = p.locator(".sidebar").bounding_box()["width"]
    p.mouse.move(box["x"] + 2, box["y"] + 40)
    p.mouse.down()
    p.mouse.move(box["x"] + 30, box["y"] + 40)
    check(p.locator(".sidebar").bounding_box()["width"] > initial, "splitter moves during drag")
    splitter.evaluate("el=>el.dispatchEvent(new PointerEvent('pointercancel',{pointerId:1,isPrimary:true}))")
    p.mouse.move(box["x"] + 60, box["y"] + 40)
    p.mouse.up()
    check(p.locator(".sidebar").bounding_box()["width"] == initial, "cancelled drag restores panel width")
    check(not errors, "opening and rating actions have no script errors")
    p.close()

    # Exercise the first render, with normal lazy loading, before opening Settings.
    p, errors = make_page(browser, 1440, 900, cover_heights=[300, 160, 450, 600, 160, 300, 160, 600])
    p.set_default_timeout(6000)
    p.wait_for_function("""()=>[...document.querySelectorAll('.gallery-card')].slice(0,4)
        .every(card=>card.querySelector('.cover.has-image'))""")
    settled(p)
    check(gallery_geometry(p), "initial layout uses equal-width columns without overlap")
    measured = p.evaluate("""()=>[...document.querySelectorAll('.gallery-card .cover.has-image img')].map(img=>{
      const cover=img.parentElement.getBoundingClientRect();
      const card=img.closest('.gallery-card').getBoundingClientRect();
      return [img.naturalHeight, cover.width, cover.height, card.height];
    })""")
    check({160, 300, 450, 600}.issubset({h for h, *_ in measured}) and
          all(abs(height-width*h/300)<1 for h,width,height,_ in measured),
          "initial lazy-loaded thumbnails follow the artwork proportions")
    check(max(r[3] for r in measured)-min(r[3] for r in measured)>100,
          "whole card heights vary before any layout changes")
    check(p.evaluate("""()=>{const r=document.querySelector('.gallery-card .cover:not(:has(img))').getBoundingClientRect();
      return Math.abs(r.height-r.width*4/3)<1}"""), "items without artwork retain their placeholder")
    p.evaluate("""()=>{state.preferences.LayoutPresets={'Old uniform':{FitCoverHeight:false},
      'Old dynamic':{FitCoverHeight:true},'Before 0.6':{CardWidth:156}};openSettings('Layout')}""")
    layout = p.get_by_label("Gallery layout", exact=True)
    check(layout.input_value()=="masonry", "dynamic layout selected by default")
    p.get_by_role("button", name="Create preset").click()
    p.get_by_label("Layout name").fill("Fit covers")
    p.locator("#confirmYes").click()
    p.wait_for_function("state.preferences.LayoutPresets?.['Fit covers']?.FitCoverHeight")
    layout.select_option("uniform")
    p.get_by_role("button", name="Apply").click()
    p.wait_for_function("state.preferences.FitCoverHeight===false")
    check(p.locator(".gallery.masonry").count() == 0 and
          p.evaluate("""()=>[...document.querySelectorAll('.gallery-card .cover')].every(c=>{
            const r=c.getBoundingClientRect();return Math.abs(r.height-r.width*4/3)<1})"""),
          "choosing Uniform restores fixed frames")
    for name, expected in [("Old dynamic", True), ("Old uniform", False),
                           ("Old uniform", False), ("Fit covers", True)]:
        p.get_by_label("Saved layout", exact=True).select_option(name)
        p.get_by_role("button", name="Load preset").click()
        p.get_by_role("button", name="Apply", exact=True).click()
        p.wait_for_function("expected=>state.preferences.FitCoverHeight===expected", arg=expected)
        check(bool(p.locator(".gallery.masonry").count()) == expected, f"{name} preset applies correct height mode")
    p.get_by_role("button", name="Close", exact=True).click()
    check(p.locator(".gallery.masonry").count()==1, "preset restores masonry")
    p.evaluate("""()=>{const rows=works.slice(0,20).map(w=>({...w,Cover:'fixture.png'}));
      updateState({...state,works:rows,delta:null});renderAll();
      [...document.querySelectorAll('.gallery-card .cover img')].forEach((img,i)=>{
        img.loading='eager';img.src='data:image/svg+xml,'+encodeURIComponent(
          '<svg xmlns="http://www.w3.org/2000/svg" width="300" height="'+[160,300,450,600][i%4]+'"></svg>');
      })}""")
    p.wait_for_function("[...document.querySelectorAll('.masonry .cover img')].every(i=>i.complete&&i.naturalWidth===300)")
    settled(p)
    check(gallery_geometry(p), "mixed aspect ratios fit equal-width columns without overlap")
    check(p.evaluate("""()=>[...document.querySelectorAll('.masonry .cover img')].every(img=>{
      const r=img.parentElement.getBoundingClientRect();
      return Math.abs(r.height-r.width*img.naturalHeight/img.naturalWidth)<1;
    })"""), "cover heights preserve portrait, square and landscape ratios")
    check(p.evaluate("""()=>{const rects=[...document.querySelectorAll('.gallery-card')].map(e=>e.getBoundingClientRect());
      return rects[5].top<rects[3].bottom}"""), "next card uses the shortest column")
    for width in (960, 1180, 1550):
        p.set_viewport_size({"width":width,"height":740})
        settled(p)
        check(gallery_geometry(p), f"masonry repacks after resize to {width}px")
    p.evaluate("()=>{state.preferences.GroupBy='Type';renderAll()}")
    settled(p)
    check(p.locator(".group-heading").count()>1 and gallery_geometry(p), "groups pack independently")
    p.evaluate("""()=>{const sample=works[0];updateState({...state,delta:null,
      works:Array.from({length:1100},(_,i)=>({...sample,Id:String(i),PrimaryTitle:'Test '+i,Cover:''})),
      preferences:{...state.preferences,ContinuousScroll:true,GroupBy:'None'}});renderAll()}""")
    p.wait_for_selector(".gallery.masonry .gallery-card")
    p.locator(".gallery-card").first.focus()
    for key in ("End","Home"):
        p.keyboard.press(key)
        p.wait_for_function("""key=>{const target=document.activeElement,box=$('results').getBoundingClientRect(),
          r=target.getBoundingClientRect();return target.dataset.work===resultOrder.at(key==='End'?-1:0).Id &&
          r.top<box.bottom && r.bottom>box.top}""", arg=key)
        settled(p)
        check(p.locator(".gallery-card").count()<500 and gallery_geometry(p),f"virtual masonry {key} stays bounded")
    check(not errors,"no gallery script errors")
    p.close()
    browser.close()
print(f"{len(passed)} gallery and rating checks passed.")
