"""Chromium UI harness. Uses the actual embedded HTML/CSS/JS and a synthetic JS bridge.
Does not execute C#, SQLite, or the Windows WebView2 host. No real catalogue is loaded.
Requires Python playwright and Chromium (set CHROMIUM to override executable).
"""

from pathlib import Path
import os, json, re, sys
from playwright.sync_api import sync_playwright

root = Path(__file__).resolve().parents[2]
web = root / "src/Scm.Desktop/Web"
out = Path(os.environ.get("SCM_SCREENSHOTS", str(root / "tests" / "validation" / "screenshots")))
out.mkdir(exist_ok=True, parents=True)
MOCK = r"""
(()=>{
const cp=x=>JSON.parse(JSON.stringify(x));
const opts=[['Type','Items'],['Creator','Artists'],['Developer','Developers'],['Circle','Publishers'],['Tag','Tags'],['Year','Years'],['Genre','Genres'],['Engine','Engines'],['Collection','Collections'],['Franchise','Franchises'],['Status','Statuses'],['Rating','Ratings']].map(([key,label])=>({key,label}));
const fields=[['Creator','Artist'],['Developer','Developer'],['Circle','Publisher'],['Date','Release date'],['Genre','Genre'],['Engine','Engine'],['Collection','Collection'],['Franchise','Franchise / series'],['RJ','RJ identifiers'],['RE','RE identifiers'],['Notes','Notes']].map(([key,label])=>({key,label}));
const types=['Game','Manga','CG collection','Anime','Video','Artbook','Digital art','Other'];
const templates = [
 {Name:'General',Singular:'Item',Plural:'Items',Types:types},
 {Name:'Empty',Singular:'Item',Plural:'Items',Types:[]},
 {Name:'Games',Singular:'Game',Plural:'Games',Types:['RPG','Action','Adventure']},
 {Name:'Music',Singular:'Album',Plural:'Albums',Types:['Studio','Live','EP']},
 {Name:'Manga',Singular:'Manga',Plural:'Manga',Types:['Series','Volume','Chapter']}
];
const config=type=>({VisibleFields:fields.map(x=>x.key).filter(k=>type.includes('Game')||!['Engine','Developer'].includes(k)),ExtraFields:type.includes('Game')?['Platform']:type==='Manga'||type==='Artbook'?['Page count']:['Image count','Resolution']});
for(const t of templates){
 t.BuiltIn=true;
 t.Editors=Object.fromEntries(t.Types.map(type=>[type,config(type)]));
 t.Actions=Object.fromEntries(t.Types.map(type=>[type,'Windows default']));
}
const originalTemplates=cp(templates);
const blank=()=>({Id:crypto.randomUUID().replaceAll('-',''),PrimaryTitle:'',AlternativeTitles:[],Creator:'',Circle:'',Developer:'',Collection:'',Franchise:'',Date:'',Type:'Game',Genres:[],Engine:'',Status:'Missing',RJ:'',RE:'',Cover:'',Notes:'',Favorite:false,Bookmark:false,Rating:0,Tags:[],Previews:[],Custom:{},Editions:[]});
const names=['The Cartographer','Northern Lights','Aster and Ash','Paper Atlas','Glass Harbor','Wild Horizon','The Silent Archive','Garden of Stars','A Thousand Suns','Lantern Road','Cobalt City','Silver Valley','Autumn Letters','The Observatory','Cloudbound','A Place in Time'];
const fixtures=Array.from({length:125},(_,i)=>({...blank(),Id:i.toString(16).padStart(32,'0'),AlternativeTitles:[{Text:'作品 '+String(i).padStart(3,'0'),Tags:['Original','Japanese']}],PrimaryTitle:i<16?names[i]:`Fixture ${String(i).padStart(3,'0')}`,Creator:i%2?'Studio North':'Mira Studio',Developer:i%3===0?'':i%2?'Greybox':'Northline',Circle:i%2?'Atlas Press':'Independent',Type:types[i%4],Date:`${2020+i%5}-01-01`,Status:i%4?'Owned':'Missing',Engine:i%4===0?'RPG Maker XP':'',Genres:i%4===0?['RPG']:[],Cover:i<16?'fixture.png':'',Favorite:i%7===0,Rating:i%5===0?4:0,Tags:['Test'],Previews:i===0?['a.png','b.png']:[],Editions:i===0?[{Name:'Original',Media:{Kinds:['Other','Folder'],Audio:'',Video:'',Image:''},Path:'example.exe',Folder:'C:\\SearchCollision026\\FixtureImages',Language:'Japanese',Version:'1.0',Notes:'',Arguments:''}]:[],Notes:i===0?'Synthetic demonstration entry. No real catalogue data is used.':''}));
const starterEntryFields=['Original Name','Romaji','English Name','Aliases','Website','Country','Notes'];
const starterLists=()=>Object.fromEntries(['Creator','Developer','Circle'].map((key,i)=>[key,{Name:['Artists','Developers','Publishers'][i],Entries:[],Fields:{VisibleFields:[],ExtraFields:[...starterEntryFields],HiddenFields:[],RemovedFields:[],BuiltIns:{},Rules:starterEntryFields.map(Name=>({Name,Kind:Name==='Notes'?'Text':Name==='Website'?'Link':'Caption',Options:[]}))}}]));
const prefs=()=>({CustomLists:starterLists(),Root:'',Dark:!window.__light,ItemTypeLabel:'Items',ItemSingular:'Item',CollectionTemplateName:'General',AccentColor:'',CornerRadius:8,Density:'Comfortable',Gallery:true,GroupBy:'None',SortIndex:2,AdvancedFilters:false,SidebarCategories:['Type','Creator','Developer','Circle','Tag'],CollapsedCategories:[],Profiles:{},ColumnOrder:{},ColumnWidths:{},TableSortProperty:'',TableSortDescending:false,SidebarWidth:222,DetailsWidth:318,TypeActions:{},ExternalApps:{},TypeEditorProfiles:{},GenresByType:{Game:['RPG','Adventure'],Manga:['Comedy']}});
let profile='Default',libraries={Default:{works:fixtures,trash:[],pref:prefs(),journal:[],choices:{Creator:['Mira Studio','Studio North'],Developer:['Greybox','Northline'],Circle:['Independent','Atlas Press'],Type:[...types]},previous:null}};
const lib=()=>libraries[profile];
function snap(){const l=lib(),p=l.pref;const choices={};for(const o of opts){choices[o.key]=[...new Set([...(l.choices[o.key]||[]),...l.works.flatMap(w=>o.key==='Genre'?w.Genres:o.key==='Tag'?w.Tags:[o.key==='Year'?w.Date.slice(0,4):o.key==='Rating'?w.Rating?w.Rating+' ★':'Unrated':w[o.key]]).filter(Boolean)])];}const tc={};for(const t of choices.Type)tc[t]={editor:p.TypeEditorProfiles[t]||config(t),defaults:config(t),action:p.TypeActions[t]||(['Manga','Artbook','CG collection'].includes(t)?'Image gallery':'Windows default'),external:p.ExternalApps[t]||'',genres:[...new Set([...(p.GenresByType[t]||[]),...l.works.filter(w=>w.Type===t).flatMap(w=>w.Genres).filter(Boolean)])]};return {starterEntryFields,originalTemplates,templates,works:l.works.map(w=>({...w,Title:w.PrimaryTitle,Year:w.Date.slice(0,4)||'Unknown',TagsText:w.Tags.join(', ')})),preferences:p,choices,profile,profiles:Object.keys(libraries),dataDir:"C:\\Test parent\\SCM",sidebarOptions:opts,optionalFields:fields,typeConfig:tc,selfTest:false,nativePopups:!!window.__nativePopups,popup:window.__popup||null};}
function deltaSnap(ids=[],removed=[]){const snapshot=snap();snapshot.delta={upserts:snapshot.works.filter(w=>ids.includes(w.Id)),removed};snapshot.works=null;return snapshot;}
let listeners=[];
window.__simulateRefreshFailure=id=>{for(const fn of listeners)fn({data:{id,ok:false,resyncRequired:true,error:'Synthetic failure'}});};
window.__reopenPopup=descriptor=>{window.__popup=descriptor;window.__closedPopup=false;for(const fn of listeners)fn({data:{eventName:'popupOpen',snapshot:cp(snap())}});};
window.chrome=window.chrome||{};window.chrome.webview={addEventListener:(name,fn)=>listeners.push(fn),postMessage:m=>queueMicrotask(async()=>{let value=null,error=null;try{const d=m.data,l=lib(),p=l.pref;
if(window.testDatabase&&['state','saveWork','undo','redo','applySettings'].includes(m.action)){
 const response=await window.testDatabase(m);
 if(response.error)throw new Error(response.error);
 l.works=response.works;
 p.TypeEditorProfiles=response.TypeEditorProfiles;p.CustomLists=response.CustomLists;p.Profiles=response.Profiles;
 value=snap();
}else{const savePrevious=()=>{l.previous=cp({works:l.works,trash:l.trash});};switch(m.action){
case 'popup':window.__lastPopup=cp(d);break;case 'popupClose':window.__closedPopup=true;break;case 'popupTitle':window.__popupTitle=d.title;break;case 'popupTestPassed':{(window.__nativeMeasurements??=[]).push(cp(d));value={ok:window.__nativeMeasurements.length>=2,detail:'synthetic layout response'};break;}case 'popupNavigate':window.__navigation=cp(d);break;case 'popupFit':window.__fit=cp(d);break;
case 'customListEntry':{const list=p.CustomLists[d.list];list.Entries.push(d.name);(list.EntryIds??={})[d.name]=crypto.randomUUID().replaceAll('-','');value=snap();break;}
case 'genreChoice':{const a=[...new Set([...(p.GenresByType[d.type]||[]),...l.works.filter(w=>w.Type===d.type).flatMap(w=>w.Genres).filter(Boolean)])],i=a.indexOf(d.old);if(d.op==='add')a.push(d.name);if(d.op==='move')[a[i],a[i+d.delta]]=[a[i+d.delta],a[i]];if(d.op==='rename'){a[i]=d.name;l.works.forEach(w=>{if(w.Type===d.type)w.Genres=w.Genres.map(g=>g===d.old?d.name:g);});}if(d.op==='remove')a.splice(i,1);p.GenresByType[d.type]=a;value=snap();break;}
case 'ready':if(window.__startupTest){value={startupPending:true};window.__finishStartup=()=>{for(const fn of listeners)fn({data:{eventName:'startupComplete',splashShown:true,mainParked:true,popupParked:true,popupWarmed:true,mainVisible:true}});};}break;case 'state':value=snap();break;case 'preferences':Object.assign(p,d);value=deltaSnap();break;case 'batchCreate':savePrevious();l.works.push(...cp(d.items).map(w=>({...blank(),...w})));value=snap();break;case 'searchLibraries':value={Unavailable:window.__unavailable||[],Limited:false,Matches:Object.entries(libraries).flatMap(([Library,lib])=>lib.works.filter(w=>[w.PrimaryTitle,...w.AlternativeTitles.flatMap(t=>[t.Text,...t.Tags])].join(' ').toLowerCase().includes(d.query.toLowerCase())).map(w=>({Library,Id:w.Id,PrimaryTitle:w.PrimaryTitle,Type:w.Type,MatchedTitle:w.AlternativeTitles.find(t=>[t.Text,...t.Tags].join(' ').toLowerCase().includes(d.query.toLowerCase()))})))};break;case 'newWork':value=blank();break;case 'saveWork':window.__copyFrom=d.copyFrom;savePrevious();l.works=l.works.filter(w=>w.Id!==d.work.Id).concat(cp(d.work));value=deltaSnap([d.work.Id]);break;
case 'flag':savePrevious();{const w=l.works.find(w=>w.Id===d.id);w[d.field]=!w[d.field];}value=deltaSnap([d.id]);break;
case 'choice':{const a=l.choices[d.field],i=a.indexOf(d.old);if(d.op==='add')a.push(d.name);if(d.op==='move'){[a[i],a[i+d.delta]]=[a[i+d.delta],a[i]];}if(d.op==='rename'){a[i]=d.name;l.works.forEach(w=>{if(w[d.field]===d.old)w[d.field]=d.name;});}if(d.op==='remove')a.splice(i,1);value=snap();break;}
case 'applySettings':{
 const {ops,types,lists,profiles}=d.batch;
 if (window.__rejectSettings) throw new Error('Rejected settings');
 if ('ItemSingular' in d.layout && (!d.layout.ItemSingular||!d.layout.ItemTypeLabel)) throw new Error('Enter both names.');
 window.__applied=cp(d);
 Object.assign(p,d.layout,{CustomLists:lists,Profiles:profiles});
 if(d.resetWindows){p.AutomaticWindowSize=true;p.Maximized=false;p.PopupWindows={};}
 for(const o of ops){
  const values=o.field==='Genre'?(p.GenresByType[o.type]??=[]):l.choices[o.field];if(!values)continue;
  const i=values.indexOf(o.old);
  if(o.op==='add')values.push(o.name);
  if(o.op==='remove')values.splice(i,1);
  if(o.op==='move'){values.splice(i,1);values.splice(i+o.delta,0,o.old);}
  if(o.op==='rename'){values[i]=o.name;for(const w of l.works)if(o.field==='Genre'&&w.Type===o.type)w.Genres=w.Genres.map(x=>x===o.old?o.name:x);else if(w[o.field]===o.old)w[o.field]=o.name;}
 }
 for(const [name,cfg] of Object.entries(types)){p.TypeEditorProfiles[name]=cfg.editor;p.TypeActions[name]=cfg.action;p.ExternalApps[name]=cfg.external;}
 for(const change of d.templates){
  const i=templates.findIndex(t=>t.Name===change.source);
  if(change.reset){const orig=originalTemplates.find(t=>t.Name===change.source);if(orig)templates[i]=cp(orig);else templates.splice(i,1);}
  else if(i>=0)templates[i]=cp(change.template);else templates.push(cp(change.template));
 }
 value=snap();break;
}
case 'party':p.Profiles[d.role+':'+d.name]=d.profile;value=snap();break;
case 'manageProfile':
 if(d.op==='duplicate')libraries[d.name]=cp(libraries[d.source]);
 else{
   if(d.op==='rename')libraries[d.name]=libraries[d.source];
   delete libraries[d.source];
   if(profile===d.source)profile=d.op==='rename'?d.name:Object.keys(libraries)[0];
 }
 value=snap();break;
case 'switchProfile':
 if(d.create){
  if(libraries[d.name])throw new Error('Library already exists.');
  const t=templates.find(t=>t.Name===d.template)||templates[0];
  const pref={...prefs(),TypeEditorProfiles:cp(t.Editors),TypeActions:cp(t.Actions),CollectionTemplateName:t.Name,ItemTypeLabel:d.plural??t.Plural,ItemSingular:d.singular??t.Singular};
  libraries[d.name]={works:[],trash:[],pref,journal:[],choices:{Creator:[],Developer:[],Circle:[],Type:[...t.Types]},previous:null};
 }
 if(!libraries[d.name])throw new Error('Library not found.');
 profile=d.name;value=snap();break;
case 'delete':savePrevious();l.trash.push(l.works.find(w=>w.Id===d.id));l.works=l.works.filter(w=>w.Id!==d.id);value=deltaSnap([],[d.id]);break;
case 'trash':value=l.trash;break;case 'recover':savePrevious();l.works.push(...l.trash.filter(w=>d.ids.includes(w.Id)));l.trash=l.trash.filter(w=>!d.ids.includes(w.Id));value=snap();break;
case 'undo':case 'redo':if(l.previous){const old=cp({works:l.works,trash:l.trash});l.works=l.previous.works;l.trash=l.previous.trash;l.previous=old;}value=snap();break;
case 'bulk':savePrevious();for(const w of l.works.filter(w=>d.ids.includes(w.Id))){w[d.field]=d.field==='Rating'?Number(d.value):d.value;}value=snap();break;
case 'storageStats':value={history:{Applied:2,Abandoned:0,Undone:1},database:{Bytes:2097152,ReusableBytes:window.__compacted?0:1048576},artwork:{Files:1,Bytes:200,Databases:1,UnreferencedFiles:0,UnreferencedBytes:0,Missing:window.__repair?[]:['scm-artwork:'+'a'.repeat(64)+'.png'],Damaged:[]}};break;
case 'repairArtwork':window.__repair=d.reference;value=true;break;
case 'compactDatabase':window.__compacted=true;value={Bytes:1048576,ReusableBytes:0};break;
case 'history':value=window.__mockHistory||[];break;
case 'historyDetail':{
 const offset=d.offset||0;
 window.__detailCount=(window.__detailCount||0)+1;
 const changes=Array.from({length:Math.min(50,53-offset)},(_,i)=>({Id:String(i+offset),Before:{Payload:null},After:{Payload:JSON.stringify({PrimaryTitle:'Record '+(i+offset)})}}));
 value={Changes:changes,HasMore:offset+changes.length<53};break;
}case 'paths':value=[];break;case 'duplicates':value=[];break;
case 'choosePath':value=['images','files','folders'].includes(d.kind)?['fixture.png','fixture2.png']:'fixture.png';break;
case 'open':value={reader:{id:'fixture',manga:true,names:['001.png','002.png','003.png']}};break;case 'readerClose':case 'readerFull':break;
case 'fullBackup':value={path:'SCM-test.zip',skippedDamagedArtwork:window.__skippedArtwork||0};break;case 'cssFile':value='custom.css';break;default:throw new Error('Unsupported mock action '+m.action);}}
}catch(e){error=e.message;}for(const fn of listeners)fn({data:{id:m.id,ok:!error,value:cp(value),error}});})};
})();
"""
# Synthetic cover art with distinct palettes and typography, only for UI test screenshots.
colors = [
    ("#233e51", "#afd2cf"),
    ("#27304c", "#a9b5df"),
    ("#5c3a36", "#e9c6a9"),
    ("#364738", "#bbd3a9"),
    ("#4b344d", "#d5a5d6"),
    ("#4a4431", "#e1cb9b"),
]


def cover_svg(i, height=400):
    a, b = colors[i % len(colors)]
    return f"""<svg xmlns="http://www.w3.org/2000/svg" width="300" height="{height}"><rect width="300" height="{height}" fill="{a}"/><circle cx="150" cy="156" r="100" fill="none" stroke="{b}" stroke-width="2" opacity=".8"/><path d="M0 315 L110 132 L190 270 L260 160 L300 225 V400 H0Z" fill="{b}" opacity=".42"/><rect x="26" y="26" width="248" height="348" fill="none" stroke="{b}" stroke-width="1" opacity=".5"/><text x="150" y="350" text-anchor="middle" fill="{b}" font-family="sans-serif" font-size="13" letter-spacing="3">EDITION {i+1:02}</text></svg>"""


passed = []


def check(cond, label):
    if not cond:
        raise AssertionError(label)
    passed.append(label)
    print("PASS:", label, flush=True)


def aligned(page, selectors, axis="y", tol=0.5):
    boxes = [page.locator(s).first.bounding_box() for s in selectors]
    return (
        all(b is not None for b in boxes)
        and max(b[axis] for b in boxes) - min(b[axis] for b in boxes) <= tol
    )


def centered(page, selector):
    b = page.locator(selector).bounding_box()
    i = page.locator(selector + " svg").bounding_box()
    return (
        b
        and i
        and abs(b["x"] + b["width"] / 2 - i["x"] - i["width"] / 2) <= 0.5
        and abs(b["y"] + b["height"] / 2 - i["y"] - i["height"] / 2) <= 0.5
    )


def screenshot(page, name):
    page.screenshot(path=str(out / name), animations="disabled")


def make_page(
    browser, w, h, light=False, popup=None, native=False, startup=False, scale=1, database=None, cover_heights=None
):
    page = browser.new_page(viewport={"width": w, "height": h}, device_scale_factor=scale)
    errors = []
    page.on("pageerror", lambda e: errors.append(str(e)))
    # Render locally in an about:blank document; no navigation or network required.
    html = (web / "index.html").read_text()
    html, count = re.subn(
        r'<link\b[^>]*href="theme\.css"[^>]*>',
        lambda _: "<style>" + (web / "theme.css").read_text() + "</style>",
        html,
    )
    assert count == 1, "Expected the embedded theme stylesheet"
    html, count = re.subn(
        r'<link\b[^>]*id="customStyle"[^>]*>', '<style id="customStyle"></style>', html
    )
    assert count == 1, "Expected the custom stylesheet placeholder"
    script_pattern = r'<script\s+src="([a-z-]+\.js)"\s+defer\s*>\s*</script\s*>'
    scripts = re.findall(script_pattern, html)
    assert scripts, "No embedded application scripts found"
    page.set_content(re.sub(script_pattern, "", html))
    if database:
        page.expose_function("testDatabase", database)
    page.evaluate(
        "window.__light="
        + ("true" if light else "false")
        + ";"
        + MOCK.replace(
            "crypto.randomUUID().replaceAll('-','')",
            "Array.from({length:32},()=>Math.floor(Math.random()*16).toString(16)).join('')",
        )
    )
    # Only test images are replaced with synthetic data URLs; the actual UI code is unchanged.
    import base64

    images = [
        "data:image/svg+xml;base64," + base64.b64encode(cover_svg(i, cover_heights[i % len(cover_heights)] if cover_heights else 400).encode()).decode()
        for i in range(20)
    ]
    page.evaluate(
        r"""images=>{const set=Element.prototype.setAttribute;Element.prototype.setAttribute=function(k,v){if(this.tagName==='IMG'&&k==='src'&&/^(media|reader|party-media|type-media)\//.test(v)){let a=v.split('/');v=images[a[0]==='party-media'?0:a[0]==='media'?parseInt(a[1].slice(-4),16)%images.length:Number(a[2])%images.length];}return set.call(this,k,v);};const desc=Object.getOwnPropertyDescriptor(HTMLImageElement.prototype,'src');Object.defineProperty(HTMLImageElement.prototype,'src',{get:desc.get,set(v){if(/^(media|reader|party-media|type-media)\//.test(v)){let a=v.split('/');v=images[a[0]==='party-media'?0:a[0]==='media'?parseInt(a[1].slice(-4),16)%images.length:Number(a[2])%images.length];}desc.set.call(this,v);}});}""",
        images,
    )
    page.evaluate(
        "x=>{window.__popup=x.popup;window.__nativePopups=x.native;window.__startupTest=x.startup}",
        {"popup": popup, "native": native, "startup": startup},
    )
    for script in scripts:
        page.add_script_tag(content=(web / script).read_text())
    if popup and popup.get("kind") == "warm":
        page.wait_for_function(
            "typeof state!=='undefined' && state?.popup?.kind==='warm' && document.documentElement.classList.contains('native-popup')"
        )
    elif database:
        page.wait_for_selector("#results .empty, .gallery-card")
    else:
        page.wait_for_selector("#modal[open]" if popup else ".gallery-card")
    return page, errors
