'use strict';
// Execute production JS functions under a minimal DOM/bridge stub. Not a browser layout test.
const vm = require('node:vm');
class NodeStub {
  constructor(tag) {
    this.tagName = tag.toUpperCase();
    this.children = [];
    this.attrs = {};
    this.handlers = {};
    this.dataset = {};
    this.classList = { add() {}, remove() {}, toggle() {} };
    this.style = { setProperty() {} };
    this.scrollTop = 0;
  }
  append(...nodes) {
    this.children.push(...nodes);
  }
  replaceChildren(...nodes) {
    this.children = nodes;
  }
  setAttribute(k, v) {
    this.attrs[k] = v;
  }
  addEventListener(k, v) {
    this.handlers[k] = v;
  }
  remove() {}
}
const els = new Map(),
  document = {
    getElementById(id) {
      if (!els.has(id)) els.set(id, new NodeStub('div'));
      return els.get(id);
    },
    createElement: (t) => new NodeStub(t),
    createTextNode: (t) => new NodeStub('#text'),
    querySelectorAll: () => [],
    body: new NodeStub('body'),
    documentElement: new NodeStub('html'),
  };
const sandbox = {
  window: { innerWidth: 1000 },
  document,
  Node: NodeStub,
  console,
  setTimeout,
  clearTimeout,
  Map,
  Set,
};
require('./load-web.cjs')(sandbox);
(async () => {
  await vm.runInContext(
    `
(async()=>{
 let passed=0; const realRenderAll=renderAll;
 function check(c,n){if(!c)throw Error('FAIL '+n);passed++;console.log('PASS: '+n);}
 check(matchesSettingsSection('Catalogue','Catalogue','backup restore'),'settings search matches multiple keywords');
 check(matchesSettingsSection('Types','Items','items fields'),'settings search matches customized label');
 check(!matchesSettingsSection('Appearance','Appearance','backup'),'settings search excludes unrelated section');
 const fixture=(id,name,date='2024-01-02')=>({Id:id,PrimaryTitle:name,Title:name,Date:date,Type:'Game',Creator:'Artist',Tags:[],Custom:{},Editions:[{Name:'Original',Media:{Kinds:['Other']},Path:'one.exe'},{Name:'Second',Media:{Kinds:['Other']},Path:'two.exe'}],Previews:[]});
 const w=fixture('a','Sample'),w2={...fixture('b','Other','31/12/2025'),Creator:' artist '};
 applyAppearance=()=>{};setWidth=()=>{};renderDetails=()=>{};
 const base={profile:'Default',preferences:{SidebarCategories:['Creator','Type'],GroupBy:'Artist',Gallery:true,SortIndex:0},sidebarOptions:[{key:'Creator',label:'Artist'},{key:'Type',label:'Type'}],choices:{Creator:['Artist'],Type:['Game']},typeConfig:{Game:{genres:['Action']}}};
 updateState({...base,works:[w,w2]});
 const oldTypeConfig=state.typeConfig;
 state.typeConfig={Game:{editor:{BuiltIns:{Engine:{Kind:'Number'},Date:{Kind:'Number'}}}}};
 const decimalA={...w,Engine:'1.11',Date:'2'},decimalB={...w2,Engine:'1.2',Date:'10'};
 check(compareBuiltIn(builtInSort(decimalA,'Engine'),builtInSort(decimalB,'Engine'),false)<0,'BUG-05 decimal built-in sorting');
 check(compareBuiltIn(builtInSort(decimalA,'Date'),builtInSort(decimalB,'Date'),false)<0,'BUG-05 retyped Date numeric sorting');
 check(compareBuiltIn(builtInSort({...decimalA,Date:''},'Date'),builtInSort(decimalB,'Date'),true)>0,'BUG-05 blanks sort last in descending order');
 state.typeConfig=oldTypeConfig;
 check(profileKey('Creator','Straße')!==profileKey('Creator','Strasse'),'BUG-03 Unicode profile keys are distinct');
 state.preferences.Profiles={[profileKey('Creator','Straße')]:{Custom:{Biography:'First'}},[profileKey('Creator','Strasse')]:{Custom:{Biography:'Second'}}};
 check(partyProfile('Creator','Straße').Custom.Biography==='First' && partyProfile('Creator','Strasse').Custom.Biography==='Second','BUG-03 separate profile metadata');
 check(visibleProfileValues({ExtraFields:['BIOGRAPHY'],HiddenFields:[]},partyProfile('Creator','Straße'))[0].join(':')==='BIOGRAPHY:First','BUG-06 field capitalization preserves profile metadata');

 selected='a';edition=1;chooseWork(w);check(edition===1,'same item preserves selected edition');
 chooseWork(w2);check(edition===0,'different item resets edition');
 check(grouped([w,w2]).length===1,'case and whitespace variants share group');
 check(match(w2,'Creator','Artist'),'trimmed case-insensitive filter');
 const filters={...w,Creator:'Artist A',Developer:'Developer C',Circle:'Publisher B',Tags:['Tag A'],Genres:['Action','Puzzle']};
 check(match(filters,'Creator','artist a')&&match(filters,'Developer','Developer C'),'combined sidebar filter ignores case');
 check(!match(filters,'Circle','Other'),'filter rejects wrong publisher');
 check(match(filters,'Tag','tag a'),'tag filter ignores case');
 check(match(filters,'Genre','PUZZLE'),'secondary genres match case-insensitively');
 check(countFor('Creator','Artist')===2,'facet count normalizes choices');
 nav={Creator:'artist'};updateState({...base,delta:{upserts:[],removed:[]}});check(nav.Creator==='Artist','navigation adopts canonical choice label');
 const oldCounts=navCounts;updateState({...base,preferences:{...base.preferences,SidebarCategories:['Type']},delta:{upserts:[],removed:[]}});check(!('Creator' in nav),'hidden filters removed');
 check(navCounts===oldCounts,'layout-only delta reuses facet index');
 check(parseEuropeanDate('2024')==='2024'&&parseEuropeanDate('02/2024')==='2024-02','partial date entry');
 check(parseEuropeanDate('29/02/2024')==='2024-02-29'&&parseEuropeanDate('29/02/2023')===null,'leap date checks');
 check(displayDate('2024-02')==='02/2024'&&displayDate('2024-02-29')==='29/02/2024','European date display');
 check(compareDate('31/12/2025','2024-01-02')>0&&compareDate('31/12/2025','2024-01-02',true)<0,'chronological comparison');
 check(compareDate('legacy','2024',false)>0&&compareDate('legacy','2024',true)>0,'unknown dates sort last in both directions');
 check(title({...w,PrimaryTitle:' ',Title:'Fallback'})==='(Untitled)','blank primary title never falls back to obsolete title fields');
 check(rowsForView().map(x=>x.Id).join(',')==='a,b','chronological view sorting');
 updateState({...base,delta:{upserts:[{...w,PrimaryTitle:'Revised'}],removed:['b']}});
 check(works.length===1&&projection.search.get('a').includes('revised')&&!projection.search.has('b'),'delta updates search records and removes deleted records');
 const sent=[];rpc=async(action,data)=>{sent.push({action,data});return {};};toast=()=>{};
 selected='a';edition=1;await openPreferred(w);await openPreferred(w2);await openPreferred({...w,Editions:[]});
 check(sent.length===2&&sent[0].data.edition===1&&sent[1].data.edition===0,'double-click opens correct assigned edition only');
 const checks=new Set(),rows=Array.from({length:230},(_,i)=>['Item '+i]),table=toolTable(['Title'],rows,null,checks);
 const grid=()=>table.children[0].children[0].children[1],pager=()=>table.children[1];
 check(grid().children.length===100,'bulk and review table bounded to 100 rows');
 grid().children[5].children[0].children[0].handlers.change({target:{checked:true}});
 await pager().children[2].handlers.click();
 grid().children[1].children[0].children[0].handlers.change({target:{checked:true}});
 check(checks.has(5)&&checks.has(101)&&checks.size===2,'checkbox selections use original rows across pages');
 await pager().children[2].handlers.click();check(grid().children.length===30,'last partial page boundary');
 await pager().children[0].handlers.click();check(grid().children[1].children[0].children[0].checked,'selection persists when revisiting pages');
 let outcome='',called='';mutation=async(a,d,cb)=>{called=a;cb({operationApplied:false});};toast=s=>outcome=s;
 await replayHistory(false);check(called==='undo'&&outcome==='Nothing to undo.','no-op undo reports accurately');
 await replayHistory(true);check(called==='redo'&&outcome==='Nothing to redo.','no-op redo reports accurately');
 updateState({...base,syncId:10,works:[w,w2]});renderAll=()=>{};
 check(hasSnapshotGap({syncId:12,baseSyncId:11,delta:{upserts:[],removed:[]}}),'missing delta detected by snapshot sequence');
 let refused=false;try{updateState({...base,syncId:12,baseSyncId:11,delta:{upserts:[],removed:['a']}});}catch{refused=true;}
 check(refused&&byId.has('a')&&state.syncId===10,'unacknowledged delta cannot modify catalogue');
 rpc=async action=>{if(action!=='state')throw Error('Unexpected RPC');return {...base,syncId:13,works:[{...w,PrimaryTitle:'Recovered'},w2]};};
 await acceptSnapshot({...base,syncId:12,baseSyncId:11,delta:{upserts:[],removed:['a']}});
 check(state.syncId===13&&title(byId.get('a'))==='Recovered','snapshot gap triggers full recovery');
 updateState({...base,syncId:9,works:[]});check(byId.size===2&&state.syncId===13,'late older full snapshot cannot roll back catalogue');
 updateState({...base,syncId:14,baseSyncId:13,delta:{upserts:[{...w2,Creator:'Other',PrimaryTitle:'AAA'}],removed:[]}});
 check(countFor('Creator','Artist')===1&&countFor('Creator','Other')===1,'incremental facets remove old value and add new value');
 nav={Creator:'Other',Type:'Game'};query='aaa';check(rowsForView().map(w=>w.Id).join(',')==='b','combined facet intersection and search');
 nav={};query='';check(grouped([{...w,Creator:''},{...w2,Creator:'Unassigned'}]).length===2,'missing and literal Unassigned are separate groups');
 const priorChoices=state.choices, priorConfig=state.typeConfig;
 updateState({...base,syncId:15,baseSyncId:14,reuseChoices:true,choices:null,typeConfig:null,delta:{upserts:[],removed:[]}});
 check(state.choices===priorChoices&&state.typeConfig===priorConfig,'acknowledged layout delta can omit unchanged choices and type metadata');
 let badReuse=false;try{updateState({...base,syncId:16,baseSyncId:15,profile:'Another',reuseChoices:true,works:[]});}catch{badReuse=true;}
 check(badReuse&&state.syncId===15,'choice cache cannot be reused across profiles');
 const stats=statisticsRows([{Type:'Game'},{Type:' GAME '},{Type:'Unassigned'},{Type:' '},{Type:''}],'Type');
 check(stats.length===3&&stats.find(r=>r[0]==='Game')[1]===2,'statistics use trimmed case-insensitive labels');
 check(stats.find(r=>r[0]==='Unassigned')[1]===1&&stats.find(r=>r[0]==='(Not assigned)')[1]===2,'statistics distinguish missing from literal Unassigned');
 renderAll=realRenderAll;renderNav=()=>{};renderToolbar=()=>{};
 renderResults=()=>{$('results').scrollTop=0;};
 const container=$('results');
 state.preferences.ContinuousScroll=false;
 page=0;nav={};query='';personal='';lastResultsViewKey=null;
 renderAll();container.scrollTop=4000;renderAll();
 check(container.scrollTop===4000,'same catalogue view preserves scroll position');
 toggleNav('Type','Game');
 check(container.scrollTop===0,'new sidebar filter resets scroll position');
 container.scrollTop=4000;reset();
 check(container.scrollTop===0,'clearing filters resets scroll position');
 container.scrollTop=4000;query='sample';renderAll();
 check(container.scrollTop===0,'new search resets scroll position');
 container.scrollTop=4000;state.profile='Second';renderAll();
 check(container.scrollTop===0,'switching profiles resets scroll position');
 container.scrollTop=4000;state.preferences.GroupBy='Type';renderAll();
 check(container.scrollTop===0,'changing grouping resets scroll position');
 container.scrollTop=4000;state.preferences.SortIndex=1;renderAll();
 check(container.scrollTop===0,'changing sort resets scroll position');
 let top=120;
 const fake={scrollTop:300,scrollHeight:1000,clientHeight:250,getBoundingClientRect:()=>({top:100,bottom:350}),querySelectorAll:()=>[{dataset:{work:'a'},getBoundingClientRect:()=>({top,bottom:top+100})}]};
 const anchor=catalogueAnchor(fake);top=180;
 check(restoreCatalogueAnchor(fake,anchor)&&fake.scrollTop===360,'visible item anchor compensates for changed preceding height');
 fake.scrollTop=750;
 check(catalogueAnchor(fake).end===true,'anchor recognizes end of catalogue');
 fake.scrollHeight=1150;restoreCatalogueAnchor(fake,{end:true});
 check(fake.scrollTop===1150,'end anchor follows changed scroll extent');
 let invalid=false;try{validateDraftNumbers({Rules:[{Name:'Pages',Kind:'Number'}]},{Custom:{Pages:'bad'}});}catch{invalid=true;}
 check(invalid,'invalid existing numeric field blocks editor save');
 {
 const model = new CatalogueProjection({
    text:r=>r.Text, facet:(r,k)=>r[k], normalize:choiceKey, sortKey:(r,f)=>r[f],
    compare:(k,a,b,desc)=>(desc?-1:1)*(a-b)
 });
 const sample = i=>({Id:String(i),Title:i,Number:i%37,Category:[i%2?'odd':'even'],Labels:['same','SAME','v'+(i%8)],Text:'entry '+i});
 const rows=Array.from({length:300},(_,i)=>sample(i));
 const all = {field:'Number',desc:false,personal:'',terms:[],filters:{}};
 const order=rows=>[...rows].sort((a,b)=>a.Number-b.Number || a.Title-b.Title).map(r=>r.Id).join();
 const keys=['Category','Labels'];
 model.replace(rows,keys);
 check(model.query(all).map(r=>r.Id).join()===order(rows),'sort respects the title tie breaker');
 check(model.counts.get('Labels').get('same')===300,'equivalent labels count once per row');
 for (const size of [1,8,9,65]) {
   const upserts=rows.slice(0,size).map((w,i)=>({...w,Number:123-i,Labels:['changed']}));
   const removed=[rows.pop().Id];
   rows.splice(0,size,...upserts);
   model.apply({upserts,removed},keys);
   check(model.query(all).map(r=>r.Id).join()===order(rows),'incremental order matches full sort for '+size+' changed rows');
 }
 const expected=rows.filter(w=>w.Category.includes('odd') && (w.Labels.includes('v1') || w.Labels.includes('v3')));
 check(model.query({...all,filters:{Labels:['v1','v3'],Category:'odd'}}).map(w=>w.Id).join()===order(expected),'union and intersection use current memberships');
 check(model.query({...all,filters:{Labels:['missing']}}).length===0,'unknown filter values return no records');
 const cached=model.query(all); cached.length=0;
 check(model.query(all).length===rows.length,'callers cannot mutate cached sort order');
 check(model.query({...all,filters:{Labels:'changed'},terms:['entry 1']}).every(r=>r.Text.includes('entry 1')),'term search respects updated filters');
 check(matchingTitle({PrimaryTitle:'Work',AlternativeTitles:[{Text:'Kita e',Tags:['Romaji']}]},'work romaji').includes('Kita e'),'search explains an alternate spelling');
 }
 console.log(passed+' frontend regression checks passed.');
})()
`,
    sandbox,
  );
})().catch((err) => {
  console.error(err);
  process.exitCode = 1;
});
