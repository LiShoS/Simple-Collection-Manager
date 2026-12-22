"""Regression cases for type-specific field collisions and new daily workflows."""
from browser_fixture import *

with sync_playwright() as pw:
    b=pw.chromium.launch(executable_path=os.environ.get('CHROMIUM','/usr/bin/chromium'),args=['--no-sandbox'],headless=True)
    p,errors=make_page(b,1280,828)
    p.evaluate("""()=>{const next=clone(state);
      const a=next.typeConfig.Game.editor,m=next.typeConfig.Manga.editor;
      a.ExtraFields=['Metric'];a.Rules=[{Name:'Metric',Kind:'Number',Options:[]}];a.Labels={Metric:'Price'};
      m.ExtraFields=['Metric'];m.Rules=[{Name:'Metric',Kind:'Caption',Options:[]}];m.Labels={Metric:'Edition code'};
      next.works=works.slice(0,3).map((w,i)=>({...w,Type:i===2?'Manga':'Game',Custom:{Metric:['1.2','1.11','ABC'][i]}}));next.preferences.Gallery=false;
      updateState(next);renderAll();
    }""")
    check(p.evaluate("""()=>catalogueFields.get('@field:metric~game').kind==='Number'&&
      projection.query({field:'@field:metric~game',desc:false,filters:{Type:'Game'},personal:'',terms:[]}).map(w=>w.Custom.Metric).join(',')==='1.11,1.2'"""),'BUG-10 incompatible same-key fields sort independently')
    p.evaluate("""()=>{const td=document.querySelector('[data-work] td');const w=byId.get(td.closest('[data-work]').dataset.work);startQuickEdit(w,'Title',td,quickField(w,'Title'));}""")
    p.locator('.inline-metadata input').fill('Uncommitted title')
    p.evaluate('renderResults()')
    check(p.locator('#pendingQuickEdit input').input_value()=='Uncommitted title','BUG-11 refresh preserves dirty inline edit')
    p.locator('#pendingQuickEdit').get_by_role('button',name='Cancel',exact=True).click()
    check(p.locator('#pendingQuickEdit').count()==0,'pending edit can be cancelled')
    p.evaluate("""()=>{const next=clone(state),e=next.typeConfig.Game.editor;
      e.ExtraFields=['Themes'];e.Rules=[{Name:'Themes',Kind:'MultiList',Options:['A','B','C']}];
      next.works=works.map((w,i)=>({...w,Custom:{Themes:JSON.stringify(i===0?['A','B']:['C'])}}));
      updateState(next);renderAll();
    }""")
    check(p.evaluate("""()=>projection.query({field:'Title',desc:false,filters:{'@field:themes':['A','C']},personal:'',terms:[]}).length===2"""),'multiple selected values use OR within the same filter')
    check(p.evaluate("""()=>extraFacet(works[0],'@field:themes').join(',')==='A,B'"""),'multi-list entries indexed individually')
    # Fresh fixture for actual persistent mock actions
    p.close()
    p,errors=make_page(b,1280,828)
    p.locator('#search').fill('Cartographer')
    p.wait_for_function("viewRows.length===1")
    p.get_by_role('button',name='Save current view').click()
    p.get_by_role('textbox',name='Saved view name').fill('Cartographer view')
    p.locator('#confirmYes').click()
    p.wait_for_function("!!state.preferences.SavedViews?.['Cartographer view']")
    p.locator('#clearFilters').click()
    p.get_by_role('button',name='Cartographer view',exact=True).click()
    p.wait_for_function("viewRows.length===1")
    check(p.locator('#search').input_value()=='Cartographer','saved view restores search')
    p.locator('#batchAdd').click()
    p.get_by_role('button',name='Choose files…',exact=True).click()
    p.wait_for_selector('[aria-label="Title 2"]')
    check(p.get_by_role('textbox',name='Title 2').input_value()=='fixture2','batch creation previews filenames')
    p.get_by_role('button',name='Create records').click()
    p.wait_for_function("works.length===127")
    check(p.evaluate("works.some(w=>w.PrimaryTitle==='fixture2'&&w.Editions[0].Media.Image==='fixture2.png')"),'batch creates records with linked selected paths')
    p.locator('#searchLibraries').click()
    p.get_by_role('textbox',name='Search all libraries').fill('fixture2')
    p.locator('#modal').get_by_role('button',name='Search',exact=True).click()
    p.get_by_role('button',name='fixture2 Default · Game',exact=True).click()
    check(p.evaluate("byId.get(selected)?.PrimaryTitle==='fixture2'"),'cross-library search opens result')
    check(not errors,'no uncaught script errors')
    b.close()
