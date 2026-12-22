const vm = require('node:vm');
const { performance } = require('node:perf_hooks');
const sandbox = {
  window: { innerWidth: 1000 },
  document: { getElementById: () => ({ value: '' }), querySelectorAll: () => [] },
  console,
  performance,
  setTimeout,
  clearTimeout,
  Map,
  Set,
};
require('./load-web.cjs')(sandbox);
vm.runInContext(
  `
const mk=(i)=>({Id:String(i),PrimaryTitle:'Fixture '+i,Title:'Fixture '+i,Date:(2000+i%26)+'-'+String(1+i%12).padStart(2,'0')+'-'+String(1+i%28).padStart(2,'0'),Type:i%2?'Game':'Manga',Creator:'Artist '+i%200,Developer:'Studio '+i%50,Circle:'Publisher '+i%80,Genres:[i%2?'Adventure':'Action'],Year:String(2000+i%26),Status:'Owned',Tags:['Tag '+i%30],Custom:{Extra:'test'},Editions:[{Name:'Original',Media:{Kinds:['Other']},Path:'fixture.exe'}],Previews:[]});
const opts=['Creator','Developer','Circle','Type','Genre','Year','Status','Tag','Engine','Collection','Franchise'].map(key=>({key,label:key}));
const base={profile:'Default',preferences:{SidebarCategories:opts.map(x=>x.key),GroupBy:'Artist',Gallery:true,SortIndex:0},sidebarOptions:opts,choices:Object.fromEntries(opts.map(x=>[x.key,[]])),typeConfig:{}};
applyAppearance=()=>{};setWidth=()=>{};
function bench(fn){const start=performance.now();fn();return (performance.now()-start).toFixed(1);}
for(const n of [1000,10000,100000]){
 const rows=Array.from({length:n},(_,i)=>mk(i));
 let first=bench(()=>updateState({...base,works:rows}));query='';
 let sort=bench(()=>rowsForView());
 let delta=bench(()=>updateState({...base,delta:{upserts:[{...rows[0],PrimaryTitle:'Revised'}],removed:[]}}));
 query='fixture 1';let search=bench(()=>rowsForView());
 console.log(n+' items: full state '+first+' ms, sort '+sort+' ms, one-row delta '+delta+' ms, filtered search/sort '+search+' ms');
}
`,
  sandbox,
);
