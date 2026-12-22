"""Verify the settings navigation focus ring is painted on all four sides."""
import io
from PIL import Image
from browser_fixture import *

with sync_playwright() as pw:
    browser = pw.chromium.launch(
        executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"),
        args=["--no-sandbox"], headless=True,
    )
    for light in (False, True):
        for width, height, scale in ((884, 694, 1), (884, 694, 1.25), (500, 450, 1.5)):
            page, errors = make_page(browser, width, height, light=light,
                                     popup={"kind": "settings", "tab": "General"}, scale=scale)
            search = page.get_by_role("searchbox", name="Find settings")
            search.click()
            style = search.evaluate("""e=>{const c=getComputedStyle(e);
                return {offset:c.outlineOffset,width:c.outlineWidth,color:c.outlineColor}}""")
            check(style["offset"] == "-2px" and style["width"] == "2px",
                  "focus ring stays within the search field")
            rgb = tuple(map(int, re.findall(r"\d+", style["color"])[:3]))
            img = Image.open(io.BytesIO(search.screenshot(scale="css"))).convert("RGB")
            w, h = img.size
            edges = [[(w//2, y) for y in range(3)],
                     [(w//2, h-1-y) for y in range(3)],
                     [(x, h//2) for x in range(3)],
                     [(w-1-x, h//2) for x in range(3)]]
            def is_accent(pixel):
                return max(abs(a-b) for a,b in zip(pixel, rgb)) <= 25
            check(all(any(is_accent(img.getpixel(point)) for point in edge) for edge in edges),
                  f"all four edges painted ({'light' if light else 'dark'}, {width}px, {scale}x)")
            search.press("Tab")
            nav_button = page.locator(".settings-nav button:focus-visible")
            check(nav_button.count() == 1 and
                  nav_button.evaluate("e=>getComputedStyle(e).outlineOffset") == "-2px",
                  "keyboard focus on navigation button stays within scrollport")
            check(not errors, "no script errors")
            page.close()
    print(len(passed), "settings focus checks passed.")
    browser.close()
