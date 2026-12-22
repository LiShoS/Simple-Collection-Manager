"""Reproduce the browser-side defects against the real embedded UI."""
from browser_fixture import *

with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.environ.get("CHROMIUM", "/usr/bin/chromium"), args=["--no-sandbox"], headless=True)
    p, errors = make_page(browser,1280,828)
    p.evaluate("""()=>{
      const next=clone(state);
      const id='12345678123456781234567812345678';
      next.preferences.CustomLists[id]={Name:'Unicode entries',Entries:['Straße','Strasse'],Fields:{ExtraFields:['BIOGRAPHY'],Rules:[{Name:'BIOGRAPHY',Kind:'Text',Options:[]}]}};
      next.preferences.Profiles[profileKey(id,'Straße')]={Custom:{Biography:'First profile'}};
      next.preferences.Profiles[profileKey(id,'Strasse')]={Custom:{Biography:'Second profile'}};
      next.typeConfig.Game.editor.BuiltIns={Engine:{Name:'Engine',Kind:'Number',Options:[]},Date:{Name:'Date',Kind:'Number',Options:[]}};
      next.works=works.slice(0,4).map((w,i)=>({...w,Type:'Game',Engine:['1.2','1.11','2',''][i],Date:['10','2','3',''][i]}));
      updateState(next);
      window.__auditId=id;
    }""")
    check(p.evaluate("profileKey(window.__auditId,'Straße')!==profileKey(window.__auditId,'Strasse') && partyProfile(window.__auditId,'Straße').Custom.Biography==='First profile' && partyProfile(window.__auditId,'Strasse').Custom.Biography==='Second profile'"),"BUG-03 Unicode profiles have independent frontend identities")
    p.evaluate("partyPage(window.__auditId,'Straße')")
    check("First profile" in p.locator("#modalBody").inner_text() and "Second profile" not in p.locator("#modalBody").inner_text(),"BUG-06 profile value remains visible after field capitalization change")
    p.evaluate("closeNow(); partyPage(window.__auditId,'Strasse')")
    check("Second profile" in p.locator("#modalBody").inner_text() and "First profile" not in p.locator("#modalBody").inner_text(),"BUG-03 distinct profile pages")
    p.evaluate("closeNow()")
    check(p.evaluate("projection.query({field:'Engine',desc:false,filters:{},personal:'',terms:[]}).map(w=>w.Engine).join('|')==='1.11|1.2|2|'"),"BUG-05 decimal built-in sorts numerically")
    check(p.evaluate("projection.query({field:'Date',desc:false,filters:{},personal:'',terms:[]}).map(w=>w.Date).join('|')==='2|3|10|'"),"BUG-05 retyped Date sorts numerically")
    check(p.evaluate("projection.query({field:'Date',desc:true,filters:{},personal:'',terms:[]}).map(w=>w.Date).join('|')==='10|3|2|'"),"BUG-05 descending numeric sort keeps empty last")
    # Change the schema by a delta without records. Cached numeric keys must be discarded.
    p.evaluate("""()=>{
      const next=clone(state);
      next.typeConfig.Game.editor.BuiltIns.Date.Kind='Caption';
      next.delta={upserts:[],removed:[]};
      updateState(next);
    }""")
    check(p.evaluate("projection.query({field:'Date',desc:false,filters:{},personal:'',terms:[]}).map(w=>w.Date).join('|')==='2|3|10|' && projection.sortKeys.get(works[0].Id).value.kind==='Caption'"),"BUG-05 schema edits invalidate cached sort keys")
    check(not errors,"no browser script errors")
    browser.close()
