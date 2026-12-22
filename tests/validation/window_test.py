"""Exercise the embedded UI at client sizes representative of Windows work areas."""
from browser_fixture import *

with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"),
                                 args=["--no-sandbox"], headless=True)
    for w,h in [(884,694), (1328,890), (1164,874), (1164,650), (977,512), (800,520),(500,450)]:
        page, errors = make_page(browser,w,h,light=w==1164,popup={"kind":"settings","tab":"General"})
        page.set_default_timeout(4000)
        pane=page.locator('.settings-content')
        delta=pane.evaluate("p=>[p.scrollWidth-p.clientWidth,p.scrollHeight-p.clientHeight]")
        screenshot(page, 'general-'+str(w)+'-'+str(h)+'.png')
        print(w,h,delta)
        check(delta[0]<=1, f"No horizontal scroll at {w}×{h}")
        if w>=800 and h>=512:
            check(delta[1]<=1, f"Every General control visible at {w}×{h}")
        check(page.locator('#modalFooter').bounding_box()['y'] < h, 'footer stays in bounds')
        if w==884:
            page.get_by_role('button',name='Layout',exact=True).click()
            page.get_by_role('button',name='Reset window sizes',exact=True).click()
            page.get_by_role('button',name='Apply',exact=True).click()
            page.wait_for_function('state.preferences.AutomaticWindowSize===true')
            check(page.evaluate('!state.preferences.Maximized && Object.keys(state.preferences.PopupWindows).length===0'),'restore automatic sizing')
        check(not errors, 'no script errors')
        page.close()
    page, errors = make_page(browser,1328,890,popup={"kind":"warm"},scale=1.25)
    page.evaluate("window.__reopenPopup({kind:'nativeTest',large:true})")
    page.wait_for_function("window.__closedPopup===true",timeout=5000)
    check(page.evaluate("window.__nativeMeasurements.at(-1).contentFits") and not errors,
          "reused settings host reports a complete General page at 125%")
    page.close()
    print(len(passed), "window checks passed.")
    browser.close()
