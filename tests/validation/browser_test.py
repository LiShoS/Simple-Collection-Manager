"""Browser regression suite with a simulated WebView bridge."""

from browser_fixture import *

with sync_playwright() as pw:
    browser = pw.chromium.launch(
        executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"),
        args=["--no-sandbox"],
        headless=True,
    )
    p, errors = make_page(browser, 1440, 900)
    p.wait_for_timeout(200)
    screenshot(p, "library-dark.png")
    check(p.locator(".gallery-card").count() == 48, "gallery bounds: 48 records")
    check(p.locator("#addWork").inner_text() == "New item", "generic new-item label")
    check(
        p.evaluate(
            """()=>{const labels=[...document.querySelectorAll('.brand-name strong')],mark=document.querySelector('.brand-mark').getBoundingClientRect(),name=document.querySelector('.brand-name').getBoundingClientRect();return labels.map(x=>x.textContent).join(' ')==='Simple Collection Manager'&&labels.every(x=>getComputedStyle(x).fontSize===getComputedStyle(labels[0]).fontSize&&getComputedStyle(x).fontWeight===getComputedStyle(labels[0]).fontWeight)&&Math.abs(mark.height-name.height)<.6}"""
        ),
        "brand type matches and logo spans full wordmark",
    )
    check(
        p.evaluate(
            "()=>(()=>{const img=document.querySelector('.brand-glyph'),box=img.getBoundingClientRect(),mark=document.querySelector('.brand-mark').getBoundingClientRect();return img.querySelector('path').getBBox().width>0&&getComputedStyle(img).visibility==='visible'&&Math.abs(box.width-mark.width)<.6&&Math.abs(box.height-mark.height)<.6})()"
        ),
        "larger centered brand glyph",
    )
    check(
        p.locator(".nav-heading").filter(has_text="Items").count() == 1,
        "default Items navigation label",
    )
    check(
        centered(p, "#detailToggle") and centered(p, "#newProfile"),
        "sidebar and details icon centers",
    )
    check(aligned(p, [".searchbox", "#filterToggle", ".view-switch"]), "toolbar top edges aligned")
    check(
        aligned(p, [".searchbox", "#filterToggle", ".view-switch"], "height"),
        "toolbar equal heights",
    )
    p.locator("#next").click()
    check(p.locator("#pageLabel").inner_text() == "2 / 3", "page 2")
    p.locator("#next").click()
    check(
        p.locator(".gallery-card").count() == 29 and p.locator("#next").is_disabled(),
        "last page and next disabled",
    )
    p.locator("#search").fill("Fixture 026")
    p.wait_for_timeout(160)
    check(
        p.locator(".gallery-card").count() == 1
        and p.locator(".gallery-card").get_attribute("aria-label") == "Fixture 026",
        "search one result despite parent path collision",
    )
    p.locator("#search").fill("FixtureImages")
    p.wait_for_timeout(160)
    check(
        p.locator(".gallery-card").count() == 1
        and p.locator(".gallery-card").get_attribute("aria-label") == "The Cartographer",
        "assigned folder basename searchable",
    )
    p.locator("#search").fill("SearchCollision026")
    p.wait_for_timeout(160)
    check(p.locator(".gallery-card").count() == 0, "machine-specific parent path excluded")
    check(
        p.evaluate(
            "()=>!searchEntry({...works[0],Cover:'scm-artwork:'+('026'+'a'.repeat(61))+'.webp'}).includes('026')"
        ),
        "managed artwork identifiers excluded from search",
    )

    p.locator("#clearFilters").click()
    p.locator(".nav-item").filter(has_text="Mira Studio").first.click()
    check("63 of 125" in p.locator("#count").inner_text(), "artist navigation filter")
    p.locator("#clearFilters").click()
    p.locator("#tableMode").click()
    p.wait_for_selector(".work-row")
    check(p.locator(".work-row").count() == 125, "table rows")
    check(
        p.evaluate("()=>state.delta?.upserts.length===0 && works.length===125 && projection.search.size===125"),
        "layout-only delta retains catalogue and search index",
    )
    p.locator("#group").select_option("Year")
    p.wait_for_selector(".group-row")
    check(p.locator(".group-row").count() == 5, "grouped table")
    p.locator("#galleryMode").click()
    p.wait_for_selector(".gallery-card")
    p.locator("#group").select_option("None")
    p.wait_for_timeout(100)
    p.locator("#addWork").click()
    p.wait_for_selector("#modal[open]")
    screenshot(p, "editor-dark.png")
    check(centered(p, "#modalClose"), "editor close icon centered")
    check(
        aligned(p, [".type-row select", ".type-row button"])
        and aligned(p, [".type-row select", ".type-row button"], "height"),
        "type row control alignment",
    )
    for start in (0, 3):
        selectors = [
            f".editor-main > .field:nth-child({i+1}) :is(input,select)"
            for i in range(start, start + 3)
        ]
        check(
            aligned(p, selectors) and aligned(p, selectors, "height"),
            f"editor field row {start//3+1} aligned",
        )
    check(
        p.get_by_label("Original title", exact=True).count() == 0
        and p.get_by_label("Romaji title", exact=True).count() == 0
        and p.get_by_label("English title", exact=True).count() == 0,
        "new item starts with a single title",
    )
    check(p.get_by_label("Cover image", exact=True).count() == 1, "cover on Details")
    check(
        p.get_by_label("Type", exact=True).locator("option").filter(has_text="Game + CG").count()
        == 0,
        "hybrid removed from new defaults",
    )
    p.get_by_label("Title", exact=True).fill("Test new item")
    p.get_by_role("button", name="Add alternative title", exact=True).click()
    p.get_by_label("Alternative title", exact=True).fill("Alternate fixture title")
    check(
        centered(p, 'button[aria-label="Remove alternative title 1"]'),
        "alternative title removal icon centered",
    )
    p.get_by_label("Type", exact=True).select_option("Manga")
    check(
        p.get_by_label("Page count", exact=True).count() == 1
        and p.get_by_label("Engine", exact=True).count() == 0,
        "type-specific editor visibility",
    )
    p.get_by_label("Page count", exact=True).fill("24")
    p.get_by_role("button", name="Save item", exact=True).click()
    p.wait_for_selector("#modal", state="hidden")
    check("126" in p.locator("#count").inner_text(), "create work with custom metadata")
    check(
        p.evaluate("()=>state.delta?.upserts.length===1 && byId.size===126 && projection.search.size===126"),
        "incremental save merged into item and search indexes",
    )
    p.locator("#settings").click()
    p.get_by_role("button", name="Items", exact=True).click()
    screenshot(p, "settings-dark.png")
    check(not p.locator("#modalClose").is_visible(), "settings titlebar close hidden")
    check(
        aligned(p, [".path-field input", ".path-field button"])
        and aligned(p, [".path-field input", ".path-field button"], "height"),
        "settings path row aligned",
    )
    check(
        p.get_by_role("button", name="Move up", exact=True).is_disabled(),
        "first list value cannot move up",
    )
    p.get_by_role("button", name="Move down", exact=True).click()
    p.wait_for_timeout(100)
    check(
        not p.get_by_role("button", name="Move up", exact=True).is_disabled(),
        "move refreshes boundary state",
    )
    check(
        centered(p, 'button[aria-label="Move up"]')
        and centered(p, 'button[aria-label="Move down"]'),
        "reorder arrow icons centered",
    )
    p.get_by_role("button", name="General", exact=True).click()
    p.get_by_label("Singular", exact=True).fill("Medium")
    p.get_by_label("Plural", exact=True).fill("Media")
    p.get_by_role("button",name="Apply",exact=True).click()
    p.wait_for_timeout(100)
    check(
        p.locator(".nav-heading").filter(has_text="Media").count() == 1,
        "renamed category visible in sidebar",
    )
    check(
        p.get_by_role("button", name="Media", exact=True).count() == 1,
        "renamed category visible in Settings",
    )
    p.get_by_role("button", name="General", exact=True).click()
    p.get_by_label("Singular",exact=True).fill("Item")
    p.get_by_label("Plural",exact=True).fill("Items")
    p.get_by_role("button",name="Apply",exact=True).click()
    p.wait_for_timeout(100)
    check(
        p.evaluate(
            "()=>(()=>{const img=document.querySelector('.brand-glyph'),box=img.getBoundingClientRect(),mark=document.querySelector('.brand-mark').getBoundingClientRect();return img.querySelector('path').getBBox().width>0&&getComputedStyle(img).visibility==='visible'&&Math.abs(box.width-mark.width)<.6&&Math.abs(box.height-mark.height)<.6})()"
        ),
        "larger centered brand glyph",
    )
    check(p.locator(".nav-heading").filter(has_text="Items").count() == 1, "category reset")
    p.get_by_role("button", name="Appearance", exact=True).click()
    screenshot(p, "appearance-dark.png")
    p.get_by_role("button", name="Blue accent", exact=True).click()
    p.get_by_label("Density", exact=True).select_option("Compact")
    p.get_by_label("Corner radius", exact=True).fill("3")
    p.get_by_label("Theme", exact=True).select_option("Light")
    check(
        p.locator(".appearance-preview").get_attribute("data-theme") == "light",
        "appearance live preview theme",
    )
    p.get_by_role("button", name="Apply", exact=True).click()
    p.wait_for_timeout(100)
    check(p.locator("html").get_attribute("data-theme") == "light", "theme applied")
    check(
        p.evaluate("getComputedStyle(document.documentElement).getPropertyValue('--radius').trim()")
        == "3px",
        "corner setting applied",
    )
    check(
        p.evaluate(
            "getComputedStyle(document.documentElement).getPropertyValue('--control-height').trim()"
        )
        == "32px",
        "density applied",
    )
    screenshot(p, "appearance-light.png")
    p.get_by_role("button", name="Reset appearance", exact=True).click()
    p.get_by_role("button",name="Apply",exact=True).click()
    p.wait_for_timeout(100)
    check(p.locator("html").get_attribute("data-theme") == "dark", "appearance reset")
    p.get_by_role("button", name="Custom Lists", exact=True).click()
    p.get_by_label("Original Name", exact=True).fill("Test studio")
    check(
        p.get_by_label("Portrait", exact=True).count() == 1
        and p.get_by_label("Small logo", exact=True).count() == 0,
        "artist portrait only",
    )
    p.get_by_label("Portrait", exact=True).fill("portrait.webp")
    p.get_by_role("button", name="Apply", exact=True).click()
    p.wait_for_timeout(100)
    check(p.get_by_label("Original Name",exact=True).input_value()=="Test studio", "credit profile editable")
    check(
        p.locator(".credit-media .portrait").count() == 1, "artist portrait displayed after saving"
    )
    for role in ["Developer", "Publisher"]:
        p.get_by_label("Custom list",exact=True).select_option(label=role+"s")
        check(
            p.get_by_label("Small logo", exact=True).count() == 1
            and p.get_by_label("Full logo", exact=True).count() == 1
            and p.get_by_label("Portrait", exact=True).count() == 0,
            role + " logo fields",
        )
        p.get_by_label("Small logo", exact=True).fill("small.webp")
        p.get_by_label("Full logo", exact=True).fill("full.png")
        p.get_by_role("button", name="Apply", exact=True).click()
        p.wait_for_timeout(100)
        check(
            p.locator(".credit-media .small-logo").count() == 1
            and p.locator(".credit-media .full-logo").count() == 1,
            role + " logos displayed",
        )
        p.evaluate("()=>{const role=listRole;const name=listValues(role)[0];closeNow();partyPage(role,name)}")
        check(p.locator(".credit-media img").count() == 2, role + " profile artwork")
        p.locator("#modalClose").click()
        p.locator("#settings").click()
        p.get_by_role("button", name="Custom Lists", exact=True).click()
    p.get_by_role("button", name="Sidebar", exact=True).click()
    p.get_by_role("checkbox", name="Artists", exact=True).uncheck()
    p.get_by_role("button",name="Apply",exact=True).click()
    p.wait_for_timeout(80)
    check(
        p.locator(".nav-heading").filter(has_text="Artists").count() == 0, "hide sidebar category"
    )
    p.get_by_role("button", name="Close", exact=True).click()
    p.locator("#search").fill("Test new item")
    p.wait_for_timeout(150)
    check(p.locator(".gallery-card").count() == 1, "created record searchable")
    p.locator(".gallery-card").click()
    check("24" in p.locator("#detailBody").inner_text(), "custom data rendered")
    check(
        "Alternate fixture title" in p.locator("#detailBody").inner_text(),
        "alternative title rendered",
    )
    p.locator("#search").fill("Alternate fixture title")
    p.wait_for_timeout(150)
    check(p.locator(".gallery-card").count() == 1, "alternative title searchable")
    p.locator("#settings").click()
    p.get_by_role("button", name="Catalogue", exact=True).click()
    p.get_by_role("button", name="Remove selected item", exact=True).click()
    p.locator("#confirmYes").click()
    p.wait_for_timeout(100)
    p.get_by_role("button", name="Recycle bin", exact=True).click()
    p.wait_for_timeout(100)
    check(
        "1 deleted" in p.locator("#modalSubtitle").inner_text(), "recycle bin shows removed record"
    )
    p.locator("#modalBody input[type=checkbox]").check()
    p.get_by_role("button", name="Restore selected", exact=True).click()
    p.wait_for_timeout(100)
    check("0 deleted" in p.locator("#modalSubtitle").inner_text(), "recover deleted record")
    p.locator("#modalClose").click()
    p.locator("#clearFilters").click()
    p.locator("#search").fill("The Cartographer")
    p.wait_for_timeout(150)
    p.locator(".gallery-card").click()
    check(
        p.locator(".gallery-card .cover img").evaluate("e=>getComputedStyle(e).objectFit")
        == "contain",
        "gallery covers preserve full aspect ratio",
    )
    check(
        p.locator(".preview-strip .preview-thumb").count() == 2,
        "preview thumbnails visible in item details",
    )
    p.get_by_role("button", name="Open preview 2", exact=True).click()
    check("2 / 2" in p.locator(".preview-counter").inner_text(), "preview opens selected thumbnail")
    p.get_by_role("button", name="Previous preview", exact=True).click()
    check("1 / 2" in p.locator(".preview-counter").inner_text(), "preview previous navigation")
    p.locator(".preview-image").evaluate("e=>e.decode()")
    p.wait_for_timeout(80)
    box = p.locator("#modal").bounding_box()
    image = p.locator(".preview-image").bounding_box()
    check(
        box["width"] < 400
        and box["height"] < 560
        and abs(image["width"] / image["height"] - 0.75) < 0.02,
        "preview fits native image without oversized chrome",
    )
    check(
        "scm-artwork:" not in p.locator("#modal").inner_text(), "internal artwork URI not visible"
    )
    header = p.locator("#modal .dialog-header").bounding_box()
    p.mouse.move(header["x"] + 40, header["y"] + 12)
    p.mouse.down()
    p.mouse.move(header["x"] + 110, header["y"] + 42, steps=6)
    p.mouse.up()
    moved = p.locator("#modal").bounding_box()
    check(
        abs(moved["x"] - box["x"] - 70) < 2 and abs(moved["y"] - box["y"] - 30) < 2,
        "preview header drag",
    )
    grip = p.locator("#modal .resize-se").bounding_box()
    p.mouse.move(grip["x"] + 7, grip["y"] + 7)
    p.mouse.down()
    p.mouse.move(grip["x"] + 127, grip["y"] + 67, steps=6)
    p.mouse.up()
    resized = p.locator("#modal").bounding_box()
    check(
        abs(resized["width"] - moved["width"] - 120) < 2
        and abs(resized["height"] - moved["height"] - 60) < 2,
        "preview corner resize",
    )
    p.keyboard.press("ArrowRight")
    p.wait_for_timeout(80)
    check(
        p.locator(".preview-counter").inner_text() == "2 / 2"
        and abs(p.locator("#modal").bounding_box()["width"] - resized["width"]) < 1,
        "keyboard navigation retains manually resized window",
    )
    p.get_by_role("button", name="Fit", exact=True).click()
    check(p.locator("#modal").bounding_box()["width"] < 400, "Fit restores compact preview")
    screenshot(p, "preview-fit.png")
    p.get_by_role("button", name="Close", exact=True).click()
    p.get_by_role("button", name="Edit item", exact=True).click()
    check(
        p.locator(".preview-editor-list .preview-tile").count() == 2,
        "preview assignment accessible on Details",
    )
    p.get_by_role("button", name="Add images…", exact=True).click()
    check(
        p.locator(".preview-editor-list .preview-tile").count() == 4,
        "multiple preview images assigned",
    )
    p.get_by_role("button", name="Save item", exact=True).click()
    p.wait_for_selector("#modal", state="hidden")
    check(
        p.locator(".preview-strip .preview-thumb").count() == 4,
        "new preview assignments persist in details",
    )
    p.get_by_role("button", name="Open", exact=True).click()
    p.wait_for_selector(".reader-stage img")
    check("1 / 3" in p.locator(".reader-toolbar").inner_text(), "reader open")
    p.get_by_role("button", name="Next →", exact=True).click()
    check("2 / 3" in p.locator(".reader-toolbar").inner_text(), "reader page navigation")
    p.get_by_role("button", name="Gallery", exact=True).click()
    check(p.locator(".reader-tile").count() == 3, "reader thumbnail gallery")
    screenshot(p, "reader-dark.png")
    p.get_by_role("button", name="Close reader", exact=True).click()
    p.wait_for_selector("#modal", state="hidden")
    p.locator("#newProfile").click()
    p.get_by_label("Library name", exact=True).fill("New profile")
    p.locator("#modalFooter .primary").click()
    p.wait_for_timeout(150)
    check("0 of 0" in p.locator("#count").inner_text(), "profile isolation in UI")
    p.locator("#profileSelect").select_option("Default")
    p.wait_for_selector(".gallery-card")
    check("126" in p.locator("#count").inner_text(), "switch back to original profile")
    # Independent real browser image decode (no mock endpoint or synthetic SVG substitution).
    import base64, io
    from PIL import Image

    for fmt, mime in [
        ("WEBP", "image/webp"),
        ("AVIF", "image/avif"),
        ("ICO", "image/x-icon"),
        ("PNG", "image/png"),
        ("GIF", "image/gif"),
        ("JPEG", "image/jpeg"),
        ("BMP", "image/bmp"),
    ]:
        raw = io.BytesIO()
        Image.new("RGB", (32, 32), "#336699").save(raw, fmt)
        url = "data:" + mime + ";base64," + base64.b64encode(raw.getvalue()).decode()
        check(
            p.evaluate(
                "async url=>{const i=new Image();i.src=url;await i.decode();return i.naturalWidth===32&&i.naturalHeight===32;}",
                url,
            ),
            "Chromium real " + fmt + " image decode",
        )
    check(
        p.evaluate(
            "()=>appearanceTokens({Dark:true,AccentColor:''})['--brand-logo-color']==='#df720c'&&appearanceTokens({Dark:false,AccentColor:''})['--brand-logo-color']==='#df720c'"
        ),
        "default branding matches approved orange in both themes",
    )
    p.locator("#settings").click()
    p.get_by_role("button", name="General", exact=True).click()
    check(
        p.get_by_label("Application data folder", exact=True).inner_text() == r"C:\Test parent\SCM",
        "settings displays application storage separately",
    )
    p.get_by_role("button", name="Close", exact=True).click()
    check(
        p.evaluate(
            "()=>palettes.slice(1).every(([name,AccentColor])=>[true,false].every(Dark=>{const t=appearanceTokens({Dark,AccentColor});return contrast(t['--accent'],t['--selected'])>=4.5&&contrast(t['--accent'],t['--accent-ink'])>=4.5}))"
        ),
        "all preset accent text pairs meet 4.5:1",
    )
    check(
        p.evaluate(
            "()=>{const el=document.createElement('style');el.textContent=':root{--radius:13px}';document.head.append(el);const ok=getComputedStyle(document.documentElement).getPropertyValue('--radius').trim()==='13px';el.remove();return ok;}"
        ),
        "unlayered custom CSS overrides appearance settings",
    )
    check(not errors, "no uncaught browser errors in primary workflow")
    p.close()
    for light, size in [(True, (1440, 900)), (False, (1024, 650)), (True, (800, 550))]:
        p, errs = make_page(browser, *size, light=light)
        p.wait_for_timeout(100)
        suffix = ("light" if light else "dark") + f"-{size[0]}"
        screenshot(p, "library-" + suffix + ".png")
        p.locator("#settings").click()
        p.get_by_role("button", name="Items", exact=True).click()
        p.wait_for_timeout(80)
        screenshot(p, "settings-" + suffix + ".png")
        bounds = p.locator("#modal").bounding_box()
        foot = p.locator("#modalFooter").bounding_box()
        check(
            bounds["x"] >= -1
            and bounds["y"] >= -1
            and bounds["x"] + bounds["width"] <= size[0] + 1
            and foot["y"] + foot["height"] <= size[1] + 1,
            "dialog and footer fit " + suffix,
        )
        check(not p.locator("#modalClose").is_visible(), "settings titlebar close hidden " + suffix)
        header = p.locator("#modal .dialog-header").bounding_box()
        p.mouse.move(header["x"] + 40, header["y"] + 12)
        p.mouse.down()
        p.mouse.move(2, 2, steps=5)
        p.mouse.up()
        b = p.locator("#modal").bounding_box()
        check(
            b["x"] >= 7
            and b["y"] >= 7
            and b["x"] + b["width"] <= size[0] + 1
            and b["y"] + b["height"] <= size[1] + 1,
            "settings drag remains on screen " + suffix,
        )
        grip = p.locator("#modal .resize-se").bounding_box()
        p.mouse.move(grip["x"] + 7, grip["y"] + 7)
        p.mouse.down()
        p.mouse.move(grip["x"] - 95, grip["y"] - 65, steps=5)
        p.mouse.up()
        after = p.locator("#modal").bounding_box()
        check(
            after["width"] < b["width"] - 70 and after["height"] < b["height"] - 40,
            "settings resize " + suffix,
        )
        p.get_by_role("button", name="Appearance", exact=True).click()
        check(
            abs(p.locator("#modal").bounding_box()["width"] - after["width"]) < 1,
            "settings geometry persists between tabs " + suffix,
        )
        p.set_viewport_size({"width": size[0] - 80, "height": size[1] - 60})
        p.wait_for_timeout(60)
        b = p.locator("#modal").bounding_box()
        check(
            b["x"] + b["width"] <= size[0] - 79 and b["y"] + b["height"] <= size[1] - 59,
            "popup clamped on main window resize " + suffix,
        )
        check(not errs, "no uncaught browser errors " + suffix)
        p.close()
    # Mixed image sizes; the same preview dialog must adapt without upscaling.
    p, errs = make_page(browser, 1200, 820)
    p.evaluate(
        """()=>{const w=works[0];w.Previews=['fixture1.png','fixture2.png'];chooseWork(w);previews(w);}"""
    )
    p.wait_for_selector(".preview-image")
    for w, h in [(700, 500), (400, 700), (2400, 1600), (60, 40)]:
        p.evaluate(
            """([w,h])=>{const image=document.querySelector('.preview-image');image.src='data:image/svg+xml,'+encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}"><rect width="100%" height="100%" fill="#547189"/></svg>`);}""",
            [w, h],
        )
        p.locator(".preview-image").evaluate("e=>e.decode()")
        p.wait_for_timeout(40)
        b = p.locator("#modal").bounding_box()
        i = p.locator(".preview-image").bounding_box()
        check(
            abs(i["width"] / i["height"] - w / h) < 0.03
            and i["width"] <= w + 0.6
            and i["height"] <= h + 0.6
            and b["width"] <= 1184.6
            and b["height"] <= 804.6,
            f"preview preserves {w}x{h} image proportions, no upscale and viewport bounds",
        )
    p.get_by_role("button", name="Close", exact=True).click()
    p.locator("#addWork").click()
    b = p.locator("#modal").bounding_box()
    grip = p.locator("#modal .resize-nw").bounding_box()
    p.mouse.move(grip["x"] + 7, grip["y"] + 7)
    p.mouse.down()
    p.mouse.move(grip["x"] + 107, grip["y"] + 77, steps=6)
    p.mouse.up()
    a = p.locator("#modal").bounding_box()
    check(
        abs(a["width"] - b["width"] + 100) < 2 and abs(a["height"] - b["height"] + 70) < 2,
        "editor northwest corner resize",
    )
    p.locator("#modalClose").click()
    p.locator("#newProfile").click()
    p.get_by_label("Library name", exact=True).fill("Unsaved")
    p.locator("#modalClose").click()
    b = p.locator("#confirm").bounding_box()
    header = p.locator("#confirm .dialog-header").bounding_box()
    p.mouse.move(header["x"] + 40, header["y"] + 12)
    p.mouse.down()
    p.mouse.move(header["x"] + 100, header["y"] + 42, steps=5)
    p.mouse.up()
    a = p.locator("#confirm").bounding_box()
    check(
        abs(a["x"] - b["x"] - 60) < 2 and abs(a["y"] - b["y"] - 30) < 2,
        "confirmation dialog draggable",
    )
    p.locator("#confirmNo").click()
    check(not errs, "no uncaught browser errors in mixed-size preview and dialog tests")
    p.close()
    # Date and per-type genres on the actual editor, with synthetic records only.
    p, errs = make_page(browser, 1280, 850)
    p.locator("#addWork").click()
    date = p.get_by_label("Release date", exact=True)
    check(
        date.get_attribute("placeholder") == "DD/MM/YYYY"
        and p.get_by_label("Choose release date", exact=True).get_attribute("type") == "date",
        "European date entry with native calendar",
    )
    date.fill("31/02/2025")
    check(date.get_attribute("aria-invalid") == "true", "invalid day rejected")
    p.get_by_label("Choose release date", exact=True).fill("2025-02-28")
    check(
        date.input_value() == "28/02/2025" and date.get_attribute("aria-invalid") == "false",
        "calendar selection uses European display",
    )
    date.fill("28/02/2025")
    g = p.get_by_label("Genre", exact=True)
    check(
        g.locator("option").all_text_contents() == ["Not set", "RPG", "Adventure"],
        "game genre list",
    )
    g.select_option("RPG")
    p.get_by_label("Type", exact=True).select_option("Manga")
    check(
        g.locator("option").all_text_contents() == ["Not set", "Comedy"] and g.input_value() == "",
        "type-specific genre options and no incompatible carry-over",
    )
    g.select_option("Comedy")
    p.get_by_label("Type", exact=True).select_option("Game")
    check(g.input_value() == "RPG", "switching back restores draft genre")
    p.get_by_role("button", name="Add genre", exact=True).click()
    p.get_by_label("New genre", exact=True).fill("Strategy")
    p.locator("#confirmYes").click()
    p.wait_for_timeout(100)
    check(g.input_value() == "Strategy", "add genre from editor")
    p.get_by_label("Title", exact=True).fill("Genre date fixture")
    p.get_by_role("button", name="Save item", exact=True).click()
    p.wait_for_selector("#modal", state="hidden")
    check(
        p.evaluate("works.find(w=>w.PrimaryTitle==='Genre date fixture').Date") == "2025-02-28",
        "ISO date persisted",
    )
    p.locator("#settings").click()
    p.get_by_role("button", name="Genres", exact=True).click()
    p.get_by_label("Genre item type").select_option("Game")
    p.get_by_role("button", name="Strategy", exact=True).click()
    p.get_by_label("Genre name").fill("Tactics")
    p.get_by_role("button", name="Rename", exact=True).click()
    p.locator("#confirmYes").click()
    p.get_by_role("button", name="Apply", exact=True).click()
    p.wait_for_timeout(100)
    check(
        p.evaluate("works.find(w=>w.PrimaryTitle==='Genre date fixture').Genres[0]") == "Tactics",
        "genre rename updates assigned items",
    )
    p.get_by_label("Genre item type").select_option("Manga")
    check(
        p.get_by_role("button", name="Tactics", exact=True).count() == 0,
        "genre rename remains type-specific",
    )
    p.get_by_role("button", name="Close", exact=True).click()
    p.evaluate("()=>{const w=structuredClone(works[0]);w.Date='2020-06';openEditor(w)}")
    check(
        date.input_value() == "06/2020"
        and p.get_by_label("Choose release date", exact=True).input_value() == "",
        "partial month displayed without an invented day",
    )
    p.get_by_role("button", name="Save item", exact=True).click()
    p.wait_for_selector("#modal", state="hidden")
    check(
        p.evaluate("works[0].Date") == "2020-06", "partial month persists without an invented day"
    )
    p.evaluate("()=>{const w=structuredClone(works[0]);w.Date='Summer 2020';openEditor(w)}")
    check(
        date.input_value() == "Summer 2020" and date.get_attribute("aria-invalid") == "true",
        "invalid date is visible for correction",
    )
    p.get_by_role("button", name="Save item", exact=True).click()
    p.locator("#modalNotice").wait_for(state="visible")
    check(
        p.evaluate("works[0].Date") == "2020-06",
        "invalid date blocks unrelated save and leaves record unchanged",
    )
    date.fill("12/2020")
    p.get_by_role("button", name="Save item", exact=True).click()
    p.wait_for_selector("#modal", state="hidden")
    check(p.evaluate("works[0].Date") == "2020-12", "correcting the date unblocks saving")
    check(not errs, "no browser errors in date and genre workflows")
    p.close()
    # Native window bridge routing and child client-area layouts (not an OS window test).
    p, errs = make_page(browser, 1280, 850, native=True)
    p.locator("#settings").click()
    p.wait_for_function("window.__lastPopup?.kind==='settings'")
    check(not p.locator("#modal").is_visible(), "main requests separate Settings host")
    p.locator("#addWork").click()
    p.wait_for_function("window.__lastPopup?.kind==='editor'")
    check(not p.locator("#modal").is_visible(), "main requests separate editor host")
    check(not errs, "no errors in native routing")
    p.close()
    # The settings navigation and footer stay fixed while the content scrolls.
    for width, height, native_popup in (
        (1024, 600, True), (700, 500, True), (500, 450, True),
        (340, 340, True), (1100, 700, False),
    ):
        panel, errs = make_page(
            browser, width, height,
            popup={"kind": "settings", "tab": "Types"} if native_popup else None,
        )
        if not native_popup:
            panel.evaluate("openSettings('Types')")
        content = panel.locator(".settings-content")
        nav = panel.locator(".settings-nav")
        content.wait_for()
        before_nav = nav.bounding_box()
        before_first = nav.locator("button").first.bounding_box()
        before_footer = panel.locator("#modalFooter").bounding_box()
        before_scroll = nav.evaluate("e=>e.scrollTop")
        bounds = content.bounding_box()
        panel.mouse.move(bounds["x"] + bounds["width"] / 2, bounds["y"] + bounds["height"] / 2)
        panel.mouse.wheel(0, 600)
        panel.wait_for_function("document.querySelector('.settings-content').scrollTop > 0")
        check(
            nav.bounding_box() == before_nav
            and nav.locator("button").first.bounding_box() == before_first
            and nav.evaluate("e=>e.scrollTop") == before_scroll
            and panel.locator("#modalFooter").bounding_box() == before_footer
            and panel.locator("#modalBody").evaluate("e=>e.scrollTop") == 0,
            f"settings navigation and footer stay fixed during content scroll at {width}x{height}",
        )
        content.evaluate("e=>e.scrollTop=e.scrollHeight")
        check(content.evaluate("e=>e.scrollTop+e.clientHeight>=e.scrollHeight-1"),
              f"bottom of settings content is reachable at {width}x{height}")
        nav.get_by_role("button", name="General", exact=True).click()
        check(content.evaluate("e=>e.scrollTop===0") and not errs,
              f"switching settings tabs resets only content at {width}x{height}")
        if not native_popup:
            panel.get_by_role("button", name="Close", exact=True).click()
            panel.locator("#addWork").click()
            check(not panel.locator("#modalBody").evaluate("e=>e.classList.contains('settings-body')"),
                  "reopening the editor restores normal dialog scrolling")
        panel.close()

    # Ordered lists must keep all actions in the same row, including narrow popups.
    for width in (1024, 700, 500, 340):
        for tab in ("Types", "Custom Lists", "Genres"):
            panel, errs = make_page(browser, width, 600, popup={"kind": "settings", "tab": tab})
            bar = panel.locator(".choice-actions")
            bar.wait_for()
            check(
                bar.evaluate(
                    """r=>{const boxes=[...r.querySelectorAll('button')].map(b=>b.getBoundingClientRect());const area=r.getBoundingClientRect();return boxes.length===5&&boxes.every(b=>Math.abs(b.top-boxes[0].top)<1&&b.right<=area.right+1&&b.left>=area.left-1)&&area.right<=innerWidth+1}"""
                ),
                f"{tab} actions fit one row at {width}px",
            )
            check(not errs, f"{tab} compact actions have no script error at {width}px")
            panel.close()
    p, errs = make_page(browser, 700, 600, popup={"kind": "settings", "tab": "Genres"})
    check(
        p.locator("html").evaluate("e=>e.classList.contains('native-popup')"),
        "native child mode initialized",
    )
    b = p.locator("#modal").bounding_box()
    check(
        abs(b["width"] - 700) < 1 and abs(b["height"] - 600) < 1, "child fills native client area"
    )
    check(not p.locator("#modalClose").is_visible(), "duplicate titlebar close hidden")
    p.get_by_role("button", name="Close", exact=True).click()
    p.wait_for_function("window.__closedPopup===true")
    check(not errs, "native child close request and no browser errors")
    p.close()
    p, errs = make_page(browser, 700, 600, popup={"kind": "warm"})
    check(not p.locator("#modal").is_visible(), "warm popup has no stale visible content")
    p.evaluate("window.__reopenPopup({kind:'settings',tab:'Genres'})")
    p.wait_for_selector("#modal[open]")
    p.get_by_role("button", name="Close", exact=True).click()
    p.wait_for_function("window.__closedPopup===true")
    check(not p.locator("#modal").is_visible(), "reusable popup clears closed content")
    p.evaluate("window.__reopenPopup({kind:'editor',id:works[0].Id})")
    p.wait_for_selector("#modal[open]")
    check(
        p.get_by_label("Title", exact=True).input_value() == "The Cartographer"
        and p.get_by_label("Release date", exact=True).input_value() == "01/01/2020",
        "reopened child displays fresh record and European date",
    )
    p.get_by_role("button", name="Cancel", exact=True).click()
    p.wait_for_function("window.__closedPopup===true")
    check(not errs, "reused frontend opens and closes twice without browser errors")
    p.close()
    p, errs = make_page(browser, 1280, 850, startup=True)
    p.wait_for_function("typeof window.__finishStartup==='function'")
    check(
        p.evaluate("startupInfo===null"),
        "startup acknowledgement is pending until native host releases it",
    )
    p.evaluate("window.__finishStartup()")
    p.wait_for_function("startupInfo?.popupWarmed===true")
    check(
        p.evaluate("startupComplete.then(()=>true)"),
        "startup acknowledgement resolves after prewarming",
    )
    check(not errs, "no browser errors in startup handshake")
    p.close()

    p, errs = make_page(browser, 420, 360, popup={"kind": "warm"})
    p.evaluate("window.__reopenPopup({kind:'preview',id:works[0].Id,start:0})")
    p.wait_for_selector(".preview-stage img")
    p.wait_for_function("document.querySelector('.preview-image').complete")
    p.get_by_role("button", name="Close", exact=True).click()
    p.wait_for_function("window.__closedPopup===true")
    p.set_viewport_size({"width": 1030, "height": 742})
    p.evaluate(
        "window.__reopenPopup({kind:'reader',session:{id:'fixture',manga:false,names:Array.from({length:88},(_,i)=>String(i+1)+'.webp')},workTitle:'Reader layout fixture'})"
    )
    p.wait_for_selector(".reader-stage img")

    def reader_fit(w, h):
        p.set_viewport_size({"width": w, "height": h})
        p.wait_for_function(
            "([w,h])=>{const d=document.querySelector('#modal').getBoundingClientRect();return Math.abs(d.width-w)<1&&Math.abs(d.height-h)<1}",
            arg=[w, h],
        )
        d = p.locator("#modal").bounding_box()
        body = p.locator(".reader-body").bounding_box()
        stage = p.locator(".reader-stage").bounding_box()
        foot = p.locator("#modalFooter").bounding_box()
        check(
            abs(d["x"]) < 1
            and abs(d["y"]) < 1
            and abs(d["width"] - w) < 1
            and abs(d["height"] - h) < 1
            and stage["width"] > 0
            and stage["height"] > 0
            and stage["x"] + stage["width"] <= w + 1
            and stage["y"] + stage["height"] <= foot["y"] + 1
            and abs(foot["y"] + foot["height"] - h) < 1
            and abs(body["width"] - w) < 1,
            f"native reader fills {w}x{h} viewport after popup reuse",
        )

    reader_fit(1030, 742)
    reader_fit(1280, 900)
    reader_fit(520, 360)
    reader_fit(1030, 742)
    p.get_by_role("button", name="Hide pages", exact=True).click()
    st = p.locator(".reader-stage").bounding_box()
    check(
        st["width"] > 970
        and st["height"] > 400
        and p.locator(".reader-stage img").evaluate("e=>getComputedStyle(e).objectFit")
        == "contain",
        "hidden page list releases reader area, image preserves proportions",
    )
    p.get_by_label("Image fit", exact=True).select_option("Fit width")
    check(p.locator(".reader-stage.fit-width").count() == 1, "fit width remains available")
    p.get_by_label("Image fit", exact=True).select_option("Actual size")
    check(p.locator(".reader-stage.actual-size").count() == 1, "actual size remains available")
    p.get_by_label("Image fit", exact=True).select_option("Fit window")
    screenshot(p, "native-reader-fit.png")
    p.get_by_role("button", name="Close reader", exact=True).click()
    p.wait_for_function("window.__closedPopup===true")
    check(not errs, "no errors after preview to reader reuse and resize")
    p.close()
    # Check actual raster output, not only CSS properties: the visible glyph must paint pixels.
    from PIL import Image
    from io import BytesIO

    for light in (False, True):
        p, errs = make_page(browser, 1280, 850, light=light)
        check(
            p.evaluate(
                "()=>{const svg=document.querySelector('.brand-glyph'),path=svg.querySelector('path');return getComputedStyle(path).fill===getComputedStyle(svg).color&&getComputedStyle(svg).visibility==='visible'&&path.getBBox().height>0}"
            ),
            "inline logo follows accent, " + str(light),
        )
        p.evaluate("document.documentElement.style.setProperty('--brand-logo-color','#ff0000')")
        check(
            p.evaluate("getComputedStyle(document.querySelector('.brand-glyph path')).fill")
            == "rgb(255, 0, 0)",
            "sidebar logo color can be overridden in CSS, " + str(light),
        )
        mark = Image.open(BytesIO(p.locator(".brand-mark").screenshot())).convert("RGB")
        red = sum(
            1 for red, green, blue in mark.getdata() if red > 220 and green < 35 and blue < 35
        )
        check(
            red > mark.width * mark.height * 0.20,
            "sidebar logo actually paints visible pixels, " + str(light),
        )
        check(not errs, "no branding browser errors, " + str(light))
        p.close()
    p, errs = make_page(browser, 480, 380, popup={"kind": "warm"}, scale=1.5)
    p.evaluate("window.__reopenPopup({kind:'nativeTest'})")
    p.wait_for_function("window.__closedPopup===true")
    measurements = p.evaluate("window.__nativeMeasurements")
    check(len(measurements) == 2, "native geometry handshake retries transient host mismatch")
    check(
        all(
            x["devicePixelRatio"] == 1.5
            and x["viewportWidth"] == 480
            and x["viewportHeight"] == 380
            and abs(x["modalLeft"]) <= 2
            and abs(x["modalTop"]) <= 2
            and abs(x["modalWidth"] - 480) <= 2
            and abs(x["modalHeight"] - 380) <= 2
            for x in measurements
        ),
        "native geometry handshake reports CSS bounds and fractional DPI",
    )
    check(not errs, "no browser errors in geometry handshake")
    p.close()
    # Large choice sets, bounded gallery and maintenance controls.
    p, errs = make_page(browser, 1280, 850)
    p.evaluate(
        """()=>{
  const names=Array.from({length:3000},(_,i)=>'Artist '+String(i).padStart(4,'0'));
  const items=works.map((w,i)=>({...w,Creator:names[i===0?2999:i]}));
  updateState({...state,delta:null,works:items,choices:{...state.choices,Creator:names}});
  renderAll();
 }"""
    )
    check(
        p.locator(".nav-options .nav-item").count() == 50
        and not p.locator("#advanced option").count(),
        "3,000 artists render one sidebar page and no hidden filter options",
    )
    p.get_by_role("button", name="Next Artists", exact=True).click()
    check(
        p.locator(".nav-options .nav-name").first.inner_text() == "Artist 0050", "next artist page"
    )
    p.get_by_role("button", name="Previous Artists", exact=True).click()
    check(
        p.locator(".nav-options .nav-name").first.inner_text() == "Artist 0000",
        "previous artist page",
    )
    field = p.get_by_label("Find in Artists", exact=True)
    field.fill("IST 2999")
    check(
        p.locator(".nav-options .nav-item").count() == 1
        and field.evaluate("n=>n===document.activeElement"),
        "sidebar searches all pages and retains focus",
    )
    p.locator(".nav-options .nav-item").click()
    check(
        p.locator(".gallery-card").count() == 1
        and p.evaluate("viewRows[0].Creator==='Artist 2999'"),
        "select a late artist directly from search",
    )
    p.locator("#clearFilters").click()
    check(
        field.input_value() == "" and p.locator(".nav-options .nav-item").count() == 50,
        "reset clears independent sidebar search",
    )
    check(
        p.evaluate(
            """()=>{
   const before=document.querySelector('.gallery-card'), id=before.dataset.work;
   query=before.getAttribute('aria-label');renderResults();
   const after=document.querySelector('.gallery-card');
   return after===before && after.dataset.work===id && after.getAttribute('aria-pressed')==='true';
 }"""
        ),
        "narrowing search reuses the visible card and its cover",
    )
    check(
        p.evaluate(
            """()=>{
  const oldCard=document.querySelector('.gallery-card');
  const record=byId.get(oldCard.dataset.work);
  updateState({...state,works:null,delta:{upserts:[{...record,Favorite:!record.Favorite}],removed:[]}});
  renderAll();
  return oldCard!==document.querySelector('.gallery-card') && visibleCards.size===1;
 }"""
        ),
        "edited cards replaced and hidden cards evicted",
    )
    p.evaluate("reset()")
    p.locator("#filterToggle").click()
    p.wait_for_selector("#advanced select")
    check(
        p.get_by_label("Artists", exact=True).locator("option").count() > 1,
        "advanced filters populated when opened",
    )
    p.evaluate("openSettings('Catalogue')")
    p.get_by_role("button", name="Full backup…", exact=True).click()
    p.locator(".toast").filter(has_text="Full backup saved and verified").wait_for()
    check(
        p.locator(".toast").filter(has_text="Full backup saved and verified").count() == 1,
        "full backup success feedback",
    )
    p.evaluate("window.__skippedArtwork=2")
    p.get_by_role("button", name="Full backup…", exact=True).click()
    p.locator(".toast").filter(has_text="Omitted 2 damaged unused image(s)").wait_for()
    check(
        p.locator(".toast").filter(has_text="Omitted 2 damaged unused image(s)").count() == 1,
        "backup omission warning includes exact count",
    )
    p.evaluate("storageReview()")
    p.get_by_role("button", name="Repair from original…", exact=True).click()
    p.wait_for_function(
        "window.__repair&&document.querySelector('#modal').textContent.includes('All managed artwork references')"
    )
    check(
        p.evaluate("window.__repair") == "scm-artwork:" + "a" * 64 + ".png",
        "repair submits selected reference and refreshes inventory",
    )
    p.get_by_role("button", name="Compact database…", exact=True).click()
    p.locator("#confirmYes").click()
    p.wait_for_function("window.__compacted===true")
    check(
        p.get_by_role("button", name="Compact database…", exact=True).is_disabled(),
        "compaction updates reusable space and button state",
    )
    check(not errs, "no errors during large choice lists and database maintenance")
    p.close()
    p, errs = make_page(browser, 1280, 850, native=True)
    p.evaluate("launchPopup('editor',{id:works[0].Id})")
    check(
        p.evaluate("window.__lastPopup.viewIds==null"),
        "ordinary popup omits the full list of item IDs",
    )
    p.evaluate("launchPopup('bulk')")
    check(
        p.evaluate("window.__lastPopup.viewIds.length===viewRows.length&&viewRows.length>0"),
        "bulk edit still receives the complete filtered selection",
    )
    check(not errs, "no popup payload errors")
    p.close()
    p, errs = make_page(browser, 1280, 850)
    p.locator("#addWork").click()
    check(
        p.evaluate(
            """async()=>{
  const host=window.chrome.webview, post=host.postMessage;
  const actions=[];
  host.postMessage=m=>{
   actions.push(m.action);
   if(m.action==='state')return post(m);
   window.__simulateRefreshFailure(m.id);
  };
  try{await rpc('saveWork',{});}catch{}
  if(resyncing)await resyncing;
  host.postMessage=post;
  return staleDraft && actions.join(',')==='saveWork,state';
 }"""
        ),
        "post-commit failure requests one fresh state, never replays the write and marks the open form stale",
    )
    check(not errs, "no uncaught errors after recovery")
    p.close()
    p, errs = make_page(browser, 1280, 850)
    p.evaluate(
        "async()=>{window.__mockHistory=[{Id:27,Time:'2026',Label:'Bulk import',State:'Applied',Count:53}];await history()}"
    )
    check(
        p.evaluate("!window.__detailCount") and "53" in p.locator("#modal .work-row").inner_text(),
        "history initially loads transaction summaries only",
    )
    p.locator("#modal .work-row").click()
    p.wait_for_function("window.__detailCount===1")
    check(
        "Record 49" in p.locator(".history-detail").inner_text()
        and "Record 50" not in p.locator(".history-detail").inner_text(),
        "first history details limited to 50 records",
    )
    p.get_by_role("button", name="Next changes").click()
    p.wait_for_function("window.__detailCount===2")
    check(
        "Record 52" in p.locator(".history-detail").inner_text()
        and p.get_by_role("button", name="Next changes").is_disabled(),
        "history detail last-page boundary",
    )
    p.get_by_role("button", name="Previous changes").click()
    check(
        "Record 0" in p.locator(".history-detail").inner_text() and not errs,
        "history previous page restores first changes",
    )
    p.close()
    p, errs = make_page(browser, 1280, 850)
    check(
        p.evaluate(
            """()=>{
  state.syncId=101;
  const old=state.choices;
  updateState({...state,syncId:102,baseSyncId:101,preferences:{...state.preferences,AdvancedFilters:true},
   reuseChoices:true,choices:null,typeConfig:null,works:null,delta:{upserts:[],removed:[]}});
  renderAll();
  return old===state.choices&&document.querySelectorAll('#advanced select').length>0;
 }"""
        )
        and not errs,
        "layout refresh retains filter choices and type metadata without a second copy",
    )
    p.close()
    p, errs = make_page(browser, 1400, 900)
    p.set_default_timeout(4500)

    def button(name):
        return p.get_by_role("button", name=name, exact=True)

    p.evaluate("openSettings('Types')")
    for name, kind in [
        ("Pages", "Number"),
        ("Read", "Checkbox"),
        ("Acquired", "Date"),
        ("URL", "Link"),
        ("Format", "List"),
    ]:
        p.get_by_label("New field name", exact=True).fill(name)
        button("Add field").click()
        p.get_by_label(name + " field type", exact=True).select_option(kind)
    p.get_by_label("Choices, one per line").fill("Paper\nDigital")
    p.get_by_label("Item type icon", exact=True).fill("binder.png")
    button("Apply").click()
    p.wait_for_function("state.typeConfig.Game.editor.Icon==='binder.png'")
    check(p.locator(".type-icon").count() > 0, "per-type icons render after configuration")
    p.evaluate("closeNow()")
    p.locator("#addWork").click()
    p.get_by_label("Title", exact=True).fill("040 fixture")
    p.get_by_label("Genre", exact=True).select_option("RPG")
    p.locator(".genre-more summary").click()
    p.locator(".genre-more").get_by_text("Adventure", exact=True).click()
    p.get_by_label("Pages", exact=True).fill("45")
    p.get_by_label("Read", exact=True).check()
    p.get_by_label("Choose Acquired", exact=True).fill("2024-02-29")
    p.get_by_label("URL", exact=True).fill("https://example.org")
    p.get_by_label("Format", exact=True).select_option("Digital")
    p.evaluate(
        """()=>{
 bridge.postMessageWithAdditionalObjects=(msg,files)=>{const entry=waiting.get(msg.id);
 clearTimeout(entry.timeout);entry.done();waiting.delete(msg.id);
 entry.resolve(files.map(f=>({path:f.name,folder:f.name==='folder'})))};
 window.dropFixture=(node,names)=>{const dataTransfer=new DataTransfer();
 for(const n of names)dataTransfer.items.add(new File(['fixture'],n));
 node.dispatchEvent(new DragEvent('drop',{bubbles:true,cancelable:true,dataTransfer}))}
 }"""
    )
    p.get_by_label("Cover image", exact=True).evaluate("node=>dropFixture(node,['cover.png'])")
    p.locator(".preview-editor-list").evaluate("node=>dropFixture(node,['one.png','two.png'])")
    button("Files & editions").click()
    p.locator("#modal .drop-target").first.evaluate("node=>dropFixture(node,['book.cbr','folder'])")
    button("Save item").click()
    p.wait_for_selector("#modal", state="hidden")
    check(
        p.evaluate(
            """()=>{const w=byId.get(selected);return w.Genres[0]==='RPG'&&w.Genres[1]==='Adventure'&&match(w,'Genre','adventure')&&searchEntry(w).toLowerCase().includes('adventure')}"""
        ),
        "two genres saved and searchable",
    )
    check(
        p.evaluate(
            """()=>{const c=byId.get(selected).Custom;return c.Pages==='45'&&c.Read==='true'&&c.Acquired==='29/02/2024'&&c.URL==='https://example.org'&&c.Format==='Digital'}"""
        ),
        "all typed controls saved",
    )
    check(
        p.evaluate(
            """()=>{const w=byId.get(selected);return w.Cover==='cover.png'&&w.Previews.length===2&&w.Editions[0].Path==='book.cbr'&&w.Editions[1].Folder==='folder'}"""
        ),
        "mock file, folder, cover and preview drop",
    )
    button("Create copy").click()
    button("Save item").click()
    p.wait_for_selector("#modal", state="hidden")
    check(
        p.evaluate(
            """()=>{const w=byId.get(selected),src=works.find(x=>x.PrimaryTitle==='040 fixture');return window.__copyFrom===src.Id&&w.Id!==src.Id&&w.PrimaryTitle==='Copy of 040 fixture'&&w.Custom.Pages==='45'&&w.Editions.length===2}"""
        ),
        "item copy saves independently",
    )
    p.evaluate("openSettings('Layout')")
    check(
        p.get_by_label("Card width").input_value() == "156",
        "initial slider matches default card width",
    )
    p.get_by_label("Card width").fill("215")
    p.get_by_label("Continuous scrolling in gallery and table").check()
    p.locator("#modal").get_by_text("Year", exact=True).click()
    button("Create preset").click()
    p.get_by_label("Layout name").fill("Books")
    p.locator("#confirmYes").click()
    p.wait_for_function("state.preferences.LayoutPresets?.Books")
    p.get_by_label("Card width").fill("120")
    button("Apply").click()
    p.wait_for_function("state.preferences.CardWidth===120")
    button("Load preset").click()
    button("Apply").click()
    p.wait_for_function("state.preferences.CardWidth===215")
    check(p.get_by_label("Card width").input_value() == "215", "slider matches loaded card width")
    check(
        p.evaluate(
            "state.preferences.ContinuousScroll&&!state.preferences.CardFields.includes('Year')&&!Object.hasOwn(state.preferences.LayoutPresets.Books,'Root')"
        ),
        "layout preset restores display only",
    )
    p.evaluate("closeNow();reset()")
    p.locator("#results").evaluate("n=>n.scrollTop=n.scrollHeight")
    p.wait_for_function("document.querySelectorAll('.gallery-card').length>=96")
    check(
        p.locator("#pager").is_hidden() and p.locator("#results .gallery").count() == 1,
        "continuous gallery shows later items in a single grid",
    )
    p.evaluate(
        "openReader({id:'fixture',manga:true,names:['001.png','002.png','003.png']},'Fixture')"
    )
    p.get_by_label("Image fit").select_option("Continuous")
    p.wait_for_selector(".scroll-page img")
    p.locator(".continuous").evaluate("n=>n.scrollTop=n.children[1].offsetTop")
    p.wait_for_function("document.querySelector('.reader-toolbar').textContent.includes('2 / 3')")
    check(
        p.locator(".scroll-page").count() == 3 and not errs,
        "continuous reader tracks scroll position without errors",
    )
    p.close()
    p, errs = make_page(browser, 1280, 850)
    p.set_default_timeout(5000)
    p.evaluate("openSettings('General')")
    button("Duplicate").click()
    p.get_by_label("Duplicate library", exact=True).fill("Another")
    p.locator("#confirmYes").click()
    p.wait_for_function("state.profiles.includes('Another')")
    p.locator("#modal .settings-content select").last.select_option("Another")
    button("Rename").click()
    p.get_by_label("Rename library", exact=True).fill("New name")
    p.locator("#confirmYes").click()
    p.wait_for_function("state.profiles.includes('New name')")
    p.locator("#modal .settings-content select").last.select_option("New name")
    p.locator("#modal .settings-content .danger").click()
    p.locator("#confirmYes").click()
    p.wait_for_function("state.profiles.length===1")
    check(
        p.evaluate("state.profile==='Default'&&works.length===125") and not errs,
        "duplicate, rename, delete leave default profile intact",
    )
    p.evaluate(
        """()=>{closeNow();const rows=works.concat(works.map(w=>({...w,Id:w.Id+'-2'})));
 updateState({...state,preferences:{...state.preferences,Gallery:false,ContinuousScroll:true,GroupBy:'Type'},works:rows,delta:null});
 renderAll()}"""
    )
    p.locator("#results").evaluate("n=>n.scrollTop=n.scrollHeight")
    p.wait_for_function("document.querySelectorAll('tr.work-row').length===250")
    check(
        p.locator(".work-table thead").count() == 1 and not errs,
        "continuous grouped table retains one header",
    )
    p.close()
    p, errors = make_page(browser, 1280, 850)
    p.set_default_timeout(6000)
    p.evaluate(
        """()=>{const cfg=state.typeConfig.Game.editor;cfg.ExtraFields=['Pages','Format','Acquired'];cfg.Rules=[{Name:'Pages',Kind:'Number',Options:[]},{Name:'Format',Kind:'List',Options:['Paper','Digital']},{Name:'Acquired',Kind:'Date',Options:[]}];const w=structuredClone(works[0]);w.Type='Game';w.Custom={Pages:'12',Format:'digital',Acquired:'01/02/2024'};openEditor(w);}"""
    )
    check(
        p.get_by_label("Format", exact=True).input_value() == "Digital",
        "case-insensitive saved list selection",
    )
    p.get_by_label("Acquired", exact=True).fill("31/12/2025")
    check(
        p.get_by_label("Choose Acquired", exact=True).input_value() == "2025-12-31",
        "typed custom date synchronizes picker",
    )
    num = p.get_by_label("Pages", exact=True)
    num.fill("12e")
    p.get_by_role("button", name="Save item", exact=True).click()
    p.wait_for_selector("#modalNotice:not([hidden])")
    check(
        "Pages" in p.locator("#modalNotice").inner_text() and num.input_value() == "12e",
        "invalid number remains visible and blocks save",
    )
    num.fill("")
    p.get_by_role("button", name="Save item", exact=True).click()
    p.wait_for_selector("#modal", state="hidden")
    check(
        p.evaluate(
            "byId.get(selected).Custom.Pages===''&&byId.get(selected).Custom.Format==='digital'"
        ),
        "intentional numeric clear preserves untouched list",
    )
    p.evaluate(
        """()=>{const w=structuredClone(works[0]);w.Type='Game';w.Genres=['RPG','Adventure','Puzzle'];openEditor(w)}"""
    )
    p.get_by_label("Genre", exact=True).select_option("")
    p.get_by_role("button", name="Save item", exact=True).click()
    p.wait_for_selector("#modal", state="hidden")
    check(
        p.evaluate("genreList(byId.get(selected)).join(',')==='Adventure,Puzzle'"),
        "clear primary genre promotes remaining choices",
    )
    check(
        p.evaluate(
            """()=>{state.preferences.CardFields=['Title'];const w={...works[0],Cover:'',Type:'Game'};return !card(w).querySelector('.type-mark')&&!!cover(w).querySelector('.type-mark')}"""
        ),
        "hidden type also removed from blank covers in gallery only",
    )
    p.evaluate(
        "openReader({id:'fixture',manga:false,names:Array.from({length:105},(_,i)=>'Page '+(i+1))},'105 pages')"
    )
    p.get_by_label("Image fit", exact=True).select_option("Continuous")
    p.wait_for_selector(".scroll-page img")
    for i in [100, 4]:
        p.locator(".continuous").evaluate("(n,i)=>n.scrollTop=n.children[i].offsetTop", i)
        p.wait_for_function(
            "i=>document.querySelector('.reader-pages button.active')?.textContent.startsWith((i+1)+'. ')",
            arg=i,
            timeout=5000,
        )
        check(
            p.locator(".reader-pages").count() == 1, "continuous sidebar follows page " + str(i + 1)
        )
    p.evaluate("closeNow()")
    p.evaluate(
        """()=>{const sample=works[0];const rows=Array.from({length:10000},(_,i)=>({...sample,Id:i.toString(16).padStart(32,'0'),PrimaryTitle:'Record '+String(i).padStart(5,'0')+(i<1000?' WindowSubset':''),Creator:i%17===2?'Long creator metadata '.repeat(7):sample.Creator,Cover:'',Type:i%2?'Game':'Manga'}));updateState({...state,preferences:{...state.preferences,Gallery:true,ContinuousScroll:true,GroupBy:'None',CardFields:['Title','Type','Creator']},works:rows,delta:null});page=Math.ceil(rows.length/48)-1;renderAll()}"""
    )
    for mode, group in [(True, "None"), (True, "Type"), (False, "Type")]:
        p.evaluate(
            "([gallery,group])=>{state.preferences.Gallery=gallery;state.preferences.GroupBy=group;renderAll()}",
            [mode, group],
        )
        for end in [False, True, False]:
            p.locator("#results").evaluate("(n,end)=>n.scrollTop=end?n.scrollHeight:0", end)
            p.wait_for_function(
                """end=>{const rows=grouped(viewRows).flatMap(g=>g[1]);return !!document.querySelector('[data-work="'+rows.at(end?-1:0).Id+'"]')}""",
                arg=end,
                timeout=6000,
            )
            p.wait_for_function(
                """end=>{const n=$('results'),rows=n.querySelectorAll('[data-work]'),target=end?rows[rows.length-1]:rows[0];if(!target)return false;const r=target.getBoundingClientRect(),box=n.getBoundingClientRect();return r.bottom>box.top&&r.top<box.bottom}""",
                arg=end,
                timeout=5000,
            )
            count = p.locator("#results [data-work]").count()
            check(
                0 < count <= (160 if mode else 600)
                and p.evaluate("visibleCards.size<=160")
                and not errors,
                ("gallery" if mode else "table")
                + " "
                + group
                + " bounded at "
                + ("end" if end else "start")
                + " of 10,000",
            )
    # The 10,000-record catalogue is still active; the view must reset on new queries.
    p.evaluate("state.preferences.Gallery=true;state.preferences.GroupBy='None';renderAll()")
    p.locator("#results").evaluate("n=>n.scrollTop=n.scrollHeight/2")
    p.wait_for_function("catalogueAnchor($('results'))?.id")
    p.wait_for_timeout(150)
    p.evaluate("window.__savedAnchor=catalogueAnchor($('results'));renderAll()")
    p.wait_for_function(
        """()=>{const anchor=window.__savedAnchor,n=$('results'),node=Array.from(n.querySelectorAll('[data-work]')).find(el=>el.dataset.work===anchor?.id);return node&&Math.abs(node.getBoundingClientRect().top-n.getBoundingClientRect().top-anchor.top)<4}"""
    )
    check(
        p.evaluate("catalogueAnchor($('results'))?.id===window.__savedAnchor.id"),
        "variable-height gallery retains visible item on refresh",
    )
    p.locator("#results").evaluate("n=>n.scrollTop=n.scrollHeight")
    p.wait_for_function("document.querySelector('#results').scrollTop>1000")
    p.locator("#search").fill("WindowSubset")
    p.wait_for_function(
        "query==='WindowSubset'&&viewRows.length===1000&&document.querySelector('#results').scrollTop===0"
    )
    check(
        p.locator("#results").evaluate("n=>n.scrollTop") == 0,
        "continuous search starts at first filtered row",
    )
    p.locator("#results").evaluate("n=>n.scrollTop=n.scrollHeight")
    p.wait_for_function("document.querySelector('#results').scrollTop>1000")
    p.evaluate("reset()")
    p.wait_for_function("viewRows.length===10000&&document.querySelector('#results').scrollTop===0")
    check(
        p.locator("#results").evaluate("n=>n.scrollTop") == 0,
        "reset restores beginning of continuous catalogue",
    )
    p.close()
    # Reproduce stale reader position with short pages whose dimensions arrive after the jump.
    p, errors = make_page(browser, 1280, 850)
    p.set_default_timeout(6000)
    p.evaluate(
        """()=>{const desc=Object.getOwnPropertyDescriptor(HTMLImageElement.prototype,'src');
 Object.defineProperty(HTMLImageElement.prototype,'src',{get:desc.get,set(v){
 if(v.startsWith('reader/'))v='data:image/svg+xml,'+encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" width="1600" height="900"></svg>');
 desc.set.call(this,v);}});
 openReader({id:'fixture',manga:false,names:Array.from({length:8},(_,i)=>'Page '+(i+1))},'8 pages')}"""
    )
    p.get_by_label("Image fit").select_option("Continuous")
    p.wait_for_selector(".scroll-page img")
    for i in [8, 3, 8]:
        p.locator(".reader-pages button").nth(i - 1).click()
        p.wait_for_function(
            """i=>{const el=document.querySelector('.continuous'),img=el.children[i-1].querySelector('img');
    return img?.complete&&img.naturalWidth===1600&&el.children[i-1].style.aspectRatio!==''&&Math.abs(el.scrollTop-el.children[i-1].offsetTop)<3}""",
            arg=i,
        )
        p.wait_for_timeout(160)
        check(
            p.locator(".reader-toolbar .muted").first.inner_text() == str(i) + " / 8"
            and p.locator(".reader-toolbar button").nth(1).is_disabled() == (i == 8),
            "landscape reader settles on page " + str(i),
        )
    check(not errors, "reader jump has no script errors")
    p.close()
    p, errors = make_page(browser, 1280, 850)
    p.set_default_timeout(6000)
    p.evaluate(
        """()=>{const cfg=state.typeConfig.Game.editor;cfg.ExtraFields=['Pages'];cfg.Rules=[{Name:'Pages',Kind:'Number',Options:[]}];const w=structuredClone(works[0]);w.Type='Game';w.Custom={Pages:'12',Other:'unchanged'};openEditor(w);}"""
    )
    p.get_by_role("button", name="Custom fields", exact=True).click()
    for add in [True, False]:
        if add:
            p.get_by_role("button", name="Add custom field", exact=True).click()
        else:
            p.get_by_role("button", name="Rename", exact=True).last.click()
        p.locator("#confirmText input").fill(" pages ")
        p.locator("#confirmYes").click()
        p.wait_for_function(
            "document.querySelector('#modalNotice').textContent.includes('already exists')"
        )
        check(
            p.locator("#modal .edit-row").count() == 1
            and not p.get_by_label("Pages", exact=True).count(),
            "reject conflicting custom field " + ("addition" if add else "rename"),
        )
    p.get_by_role("button", name="Save item", exact=True).click()
    p.wait_for_selector("#modal", state="hidden")
    check(
        p.evaluate("byId.get(selected).Custom") == {"Pages": "12", "Other": "unchanged"}
        and not errors,
        "conflict cannot overwrite metadata",
    )
    p.close()
    p, errors = make_page(browser, 1280, 850)
    p.set_default_timeout(6000)
    p.evaluate(
        """()=>{const sample=works[0];const rows=Array.from({length:1100},(_,i)=>({...sample,Id:i.toString(16).padStart(32,'0'),PrimaryTitle:'Record '+String(i).padStart(5,'0'),Cover:'',Type:i%2?'Game':'Manga'}));
 updateState({...state,preferences:{...state.preferences,Gallery:true,ContinuousScroll:true,GroupBy:'Type'},works:rows,delta:null});renderAll()}"""
    )
    visible = """()=>{const n=$('results'),row=n.querySelector('[data-work="'+selected+'"]');if(!row)return false;
 const a=n.getBoundingClientRect(),b=row.getBoundingClientRect();return b.bottom>a.top&&b.top<a.bottom}"""
    for gallery in [True, False]:
        label = "gallery" if gallery else "table"
        p.evaluate("g=>{state.preferences.Gallery=g;renderAll()}", gallery)
        p.wait_for_selector("#results [data-work]")
        p.evaluate(
            """async()=>{const id=resultOrder.at(-1).Id;await refreshFromPopup({snapshot:{...state,works,delta:null},navigation:{id,nav:{},personal:'',query:''}})}"""
        )
        p.wait_for_function(visible)
        p.wait_for_timeout(180)
        check(
            p.evaluate(visible) and p.evaluate("selected===resultOrder.at(-1).Id"),
            "popup save reveals sorted item in " + label,
        )
        p.locator("#results [data-work]").last.focus()
        for key, expr in [("Home", "0"), ("End", "-1"), ("ArrowUp", "-2"), ("Home", "0")]:
            p.keyboard.press(key)
            p.wait_for_function(visible)
            p.wait_for_timeout(120)
            check(
                p.evaluate(visible)
                and p.evaluate(
                    "selected===resultOrder.at("
                    + expr
                    + ").Id&&document.activeElement?.dataset.work===selected"
                ),
                label + " full-result navigation " + key,
            )
    check(not errors, "full-result jumps have no script errors")
    p.close()
    browser.close()
print(f"{len(passed)} browser checks passed (mock bridge; no native host executed).")
