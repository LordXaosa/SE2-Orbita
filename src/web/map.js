'use strict';
const $=s=>document.querySelector(s), canvas=$('#map'), c=canvas.getContext('2d');
const labels={player:loc('Игрок'),planet:loc('Планета'),asteroid:loc('Астероид'),ship:loc('Корабль'),building:loc('Здание'),gps:loc('Моя точка GPS'),grid:loc('Конструкция')};
const groups={player:loc('Игрок'),planet:loc('Планеты'),asteroid:loc('Астероиды'),ship:loc('Корабли'),building:loc('Здания'),gps:loc('Мои GPS'),grid:loc('Без данных о физике')};
const colors={planet:'#77b9ff',player:'#efebff',asteroid:'#f1b879',ship:'#5fe1d6',building:'#bfa8ff',gps:'#f4df61',grid:'#a7afbd',hostile:'#ff767e',own:'#64ebc1',ally:'#81cdff',neutral:'#dac89d'};
const relations={hostile:loc('Враждебный'),own:loc('Свой'),ally:loc('Союзный'),neutral:loc('Нейтральный')};
const isGrid=b=>['ship','building','grid'].includes(b.kind);
const ownGrid=b=>isGrid(b)&&(b.piloted||b.relation==='own');
const adminActive=()=>!!(data.mode?.allowed&&data.mode.admin);
const profileKey=s=>s.worldKey&&((s.mode?.allowed&&s.mode.admin?'admin.':'radar.')+s.worldKey);
const canInspect=b=>!!b&&!b.echo&&isGrid(b)&&!b.members&&(b.relation==='own'||adminActive());
const identified=b=>b.contact?.identified??b.contact?.close;
// SE2 exposes moons and planets through the same VoxelPlanetComponent.
const landmark=b=>b.kind==='planet'||ownGrid(b)||b.members?.some(ownGrid);
const tint=b=>b.kind==='planet'?planetStyle(b).rim:b.piloted?'#ffffff':b.lastSeen?'#a9bdd8':colors[b.relation]||colors[b.kind];
const activeId=b=>b.id===selected||b.members?.some(m=>m.id===selected);
const moving=b=>b.speed==null?null:b.speed>=.1;
const settingIds=['history','ore','gpsMode','motion','armed','loot','relation','tagFilter','stageFilter'];
const value=id=>$('#'+id).value;
function matchFlag(id,flag){return value(id)==='all'||(flag!=null&&flag===(value(id)==='yes'))}
function inHistory(b,mode=value('history')){
 return mode==='all'||(mode==='past')===!!b.lastSeen
}
const oreFloor=$('#hideOreBelow');
let hideOreBelow=300,oreCache=new WeakMap(),siteCache=new WeakMap();
const visibleAmount=v=>!hideOreBelow||!Number.isFinite(v)||v>hideOreBelow;
function mapSites(sites){
 if(!hideOreBelow||!sites?.length)return sites;
 if(!siteCache.has(sites))siteCache.set(sites,sites.filter(s=>visibleAmount(s.volume)));
 return siteCache.get(sites)
}
// A detector survey partitions measured ore by cell. Keep raw assays intact
// for depletion, archive history, and the in-game sensor readout.
function mapOre(b){
 const ore=b.ore;
 if(!hideOreBelow||!b.siteVolumes||!ore?.materials?.length||!(ore.volume>0))return ore;
 if(oreCache.has(b))return oreCache.get(b);
 let hidden=0,volume=0;
 const rows=[];
 for(const row of ore.materials){
  const cells=b.siteVolumes[row.name];
  let amount=0;
  if(Array.isArray(cells)&&cells.length){
   for(const n of cells)if(visibleAmount(n))amount+=n;else hidden++
  }else amount=ore.volume*row.value/100;
  if(amount>0){rows.push({name:row.name,value:amount});volume+=amount}
 }
 if(hidden){
  for(const row of rows)row.value=100*row.value/volume;
  rows.sort((a,b)=>b.value-a.value)
 }
 const result=hidden?{...ore,volume,materials:rows,hidden}:ore;
 oreCache.set(b,result);return result
}
function materials(b){
 const rows=mapOre(b)?.materials;
 return Array.isArray(rows)?rows:null
}
function signals(b){
 const found=b.preview??b.ore?.detected;
 return mapOre(b)?.hidden?found?.filter(name=>!Object.hasOwn(b.siteVolumes,name)):found
}
function discoveries(b){
 const rows=materials(b),found=signals(b);
 if(!found?.length)return rows?.map(r=>r.name)??null;
 return [...new Set([...found,...(rows||[]).map(r=>r.name)])]
}
function oreMatches(b,ore=value('ore')){
 if(ore==='all')return true;
 const rows=discoveries(b);
 if(ore==='unknown')return !rows;
 if(!rows)return false;
 if(ore==='empty')return !rows.length;
 return rows.some(name=>ore==='any'||'ore:'+name===ore)
}
let oreSignature='';
function updateOres(catalog){
 const menu=$('#ore'),choice=menu.value,counts=new Map(),history=value('history');
 let total=0,unknown=0,empty=0;
 for(const b of catalog){
  if(b.kind!=='asteroid'||!inHistory(b,history))continue;
  total++;const rows=discoveries(b);
  if(!rows){unknown++;continue}
  if(!rows.length){empty++;continue}
  for(const name of rows)counts.set(name,(counts.get(name)||0)+1);
 }
 // Keep a selected ore when its last sample disappears during a rescan.
 if(choice.startsWith('ore:')&&!counts.has(choice.slice(4)))counts.set(choice.slice(4),0);
 const entries=[['all',loc('Все астероиды'),total],['any',loc('С рудами'),total-empty-unknown],
  ...[...counts].sort(([a],[b])=>a.localeCompare(b,'ru')).map(([name,n])=>['ore:'+name,name,n]),
  ['unknown',loc('Без замера'),unknown],['empty',hideOreBelow?loc('Без видимой руды'):loc('В пробе нет руд'),empty]];
 const sig=JSON.stringify(entries);
 if(sig===oreSignature)return;
 oreSignature=sig;
 menu.replaceChildren(...entries.map(([key,name,n])=>new Option(name+' · '+n,key)));
 menu.value=choice
}
function filterOptions(){
 return {scope:value('scope'),stage:value('stageFilter'),tag:value('tagFilter'),history:value('history'),ore:value('ore')}
}
function matches(b,options=filterOptions()){
 if(!journal.matches(b,options.stage,options.tag))return false;
 const type=options.scope;
 if(b.piloted&&type==='all'&&enabled.has('player')&&!enabled.has(b.kind))return true;
 if(type==='all'?!enabled.has(b.kind):type==='structures'?!isGrid(b):type!==b.kind)return false;
 if(b.kind==='gps'&&value('gpsMode')==='visible'&&b.hidden!==false)return false;
 if(b.kind==='asteroid')return inHistory(b,options.history)&&oreMatches(b,options.ore);
 if(!isGrid(b))return true;
 return matchFlag('motion',moving(b))&&matchFlag('armed',b.armed)&&matchFlag('loot',b.loot)&&
  (value('relation')==='all'||b.relation===value('relation'))
}
// Connected components of the 3-D proximity graph, independent of the current camera.
let rockCache;
function cluster(list,range){
 if(!range)return list.slice();
 // Most of the catalogue consists of stationary, archived asteroids. Reuse
 // connectivity only, so names, scans and distances still use this snapshot.
 const rocks=[],other=[];
 for(const b of list)(b.kind==='asteroid'?rocks:other).push(b);
 const old=rockCache?.list;
 if(rockCache?.range!==range||old.length!==rocks.length||rocks.some((b,i)=>{
  const a=old[i];
  return a.id!==b.id||a.x!==b.x||a.y!==b.y||a.z!==b.z||!!a.lastSeen!==!!b.lastSeen
 }))rockCache={range,list:rocks,parents:connect(rocks,range)};
 return grouped(rocks,rockCache.parents).concat(grouped(other,connect(other,range)))
}
function connect(list,range){
 const cells=new Map(),parents=list.map((_,i)=>i);
 function root(i){while(parents[i]!==i){parents[i]=parents[parents[i]];i=parents[i]}return i}
 list.forEach((b,i)=>{
  if(b.piloted||(!isGrid(b)&&b.kind!=='asteroid'))return;
  const tag=b.lastSeen?'h':b.kind==='asteroid'?'a':'g',x=Math.floor(b.x/range),y=Math.floor(b.y/range),z=Math.floor(b.z/range);
  // Hash collisions only add distance checks. A bucket is never a group.
  const key=(x,y,z)=>Math.imul(x,73856093)^Math.imul(y,19349663)^Math.imul(z,83492791)^tag.charCodeAt(0);
  for(let dx=-1;dx<=1;dx++)for(let dy=-1;dy<=1;dy++)for(let dz=-1;dz<=1;dz++){
   const near=cells.get(key(x+dx,y+dy,z+dz));if(!near)continue;
   for(const j of near){
    const a=list[j];
    if(!!a.lastSeen===!!b.lastSeen&&(a.x-b.x)**2+(a.y-b.y)**2+(a.z-b.z)**2<=range**2)parents[root(i)]=root(j)
   }
  }
  const k=key(x,y,z);if(!cells.has(k))cells.set(k,[]);cells.get(k).push(i)
 });
 return parents.map((_,i)=>root(i))
}
function grouped(list,parents){
 const parts=new Map();
 list.forEach((b,i)=>{const k=parents[i];if(!parts.has(k))parts.set(k,[]);parts.get(k).push(b)});
 return Array.from(parts.values(),members=>{
  if(members.length===1)return members[0];
  members.sort(nearestFirst);
  const first=members[0],kind=members.every(m=>m.kind===first.kind)?first.kind:'grid';
  const name={grid:loc('Группа конструкций'),building:loc('Группа зданий'),ship:loc('Группа кораблей'),asteroid:loc('Группа астероидов')}[kind];
  const g={id:-members.reduce((min,b)=>Math.min(b.id,min),Infinity),kind,name,members,radius:0};
  for(const axis of ['x','y','z'])g[axis]=members.reduce((n,b)=>n+b[axis],0)/members.length;
  g.span=2*members.reduce((m,b)=>Math.max(m,Math.hypot(b.x-g.x,b.y-g.y,b.z-g.z)),0);
  if(first.lastSeen)g.lastSeen=members.reduce((t,m)=>Math.max(t,m.lastSeen),0);
  g.relation=members.some(m=>m.relation==='hostile')?'hostile':members.every(m=>m.relation===first.relation)?first.relation:null;
  return g
 })
}
const enabled=new Set(Object.keys(labels)),buttons={},demo=window.orbitaDemo;
let data={},bodies=[],visible=[],selected=0,player,connected=false,started=false,follow=0,limit=120;
let width,height,ox,oy,yaw=-.58,pitch=.45,mode='3D',scale=.04,center=[0,0,0],basis,hits=[],hover=0,drag,stars,raf;
const pos=b=>[b.x,b.y,b.z],sub=(v,w)=>v.map((x,i)=>x-w[i]),dot=(v,w)=>v.reduce((n,x,i)=>n+x*w[i],0);
const dist2=b=>player?(b.x-player.x)**2+(b.y-player.y)**2+(b.z-player.z)**2:Infinity;
const focusDist2=b=>(b.x-center[0])**2+(b.y-center[1])**2+(b.z-center[2])**2;
const dist=b=>Math.sqrt(dist2(b));
const formats=new Map();
function fmt(n,d=1){
 if(!formats.has(d))formats.set(d,new Intl.NumberFormat(languages.culture,{maximumFractionDigits:d}));
 return formats.get(d).format(n)
}
const lengthText=n=>!Number.isFinite(n)?'—':n>=1000?fmt(n/1000,n>=100000?0:2)+loc(' км'):fmt(n)+loc(' м');
const nearestFirst=(a,b)=>dist2(a)-dist2(b)||a.id-b.id;
// Keep the raw name intact for GPS, search and journal keys.
function caption(b,short=false){
 const name=short&&b.name.length>32?b.name.slice(0,31)+'…':b.name;
 if(!isGrid(b)||b.members)return name;
 if(b.piloted)return loc('Вы · ')+name;
 return player?name+' · '+lengthText(dist(b)):name
}
function hoverTitle(b){
 if(b?.items){
  let lo=Infinity,hi=0;
  for(const item of b.items){
   const d2=focusDist2(item);lo=Math.min(lo,d2);hi=Math.max(hi,d2)
  }
  const start=lengthText(Math.sqrt(lo)),end=lengthText(Math.sqrt(hi));
  return loc('От центра вида · ')+(start===end?start:start+' – '+end)+loc(' · Нажмите, чтобы приблизить')
 }
 return b&&isGrid(b)&&!b.members?caption(b)+' · №'+b.id:''
}
function el(tag,text,cl){let t=document.createElement(tag);if(cl)t.className=cl;if(text!=null)t.textContent=text;return t}
// Shared vector artwork in a 200-unit disc. Keep names independent of session IDs.
const worlds={
 verdure:{rim:'#86dcff',base:'#2166ad',layers:[
  ['#659960','M-99 -38L-83 -76 -37 -84 -23 -59 0 -47 -11 -26 -34 -21 -40 -6 -57 -5 -71 -20Z M-50 4L-25 -2 0 9 9 27 -6 36 -23 76 -35 55 -35 31Z M41 -76L80 -54 103 -13 68 -19 61 -8 48 -11 30 0 18 -23 37 -42 28 -55Z M61 27L87 17 81 51 45 69 39 44Z'],
  ['#c9bc7b','M-91 -48L-72 -62 -41 -53 -28 -39 -59 -31 -65 -15Z M35 -34L57 -60 95 -26 70 -30 50 -18Z'],
  ['#f8ffffbd','M-89 -74Q-39 -98 28 -77L73 -87 38 -112 -40 -112Z M-102 27Q-77 5 -34 10Q-6 14 15 -2Q-5 19 -32 17Q-68 11 -102 37Z M-97 -25Q-54 -40 -27 -31Q-74 -35 -97 -16Z M-9 69Q13 40 46 35Q71 32 103 4Q83 34 49 40Q18 44 -9 69Z M-55 85Q-28 88 -7 82L43 94 32 109 -41 109Z']
 ]},
 kemik:{rim:'#ffb580',base:'#bf724d',layers:[
  ['#e5ad70','M-106 -23L-58 -66 -18 -68 0 -55 21 -61 53 -47 17 -30 -8 -31 -40 -9 -80 -2Z M-81 55L-33 21 -6 26 18 13 55 17 100 -15 98 24 41 49 5 45 -9 65 -43 72Z'],
  ['#863e33','M-108 12L-64 7 -37 -8 -3 -5 19 -21 42 -18 92 -49 47 -10 25 -12 2 5 -38 2 -67 23Z M-36 0L-18 -20 14 -29 -11 -16Z M-40 8L-20 12 11 6 -10 19 -29 19Z M11 85L35 62 72 51 58 72Z'],
  ['#ffdb9d96','M-80 -80Q-8 -54 59 -84L30 -105 -56 -103Z M-95 35Q-67 21 -35 22L-61 29 -94 46Z']
 ]},
 caligo:{rim:'#ffcb65',base:'#ad651d',layers:[
  ['#633817','M-106 -21Q-40 0 0 -23T101 -38L107 8Q65 -9 19 15T-105 27Z M-78 81Q-20 53 27 63T79 43L52 104 -46 110Z'],
  ['#f5ad33','M-99 -74Q-61 -38 -14 -52T98 -58L100 -33Q51 -52 -5 -28T-103 -40Z M-101 13Q-77 49 -7 22T103 14L103 31Q72 15 7 44T-109 35Z'],
  ['#ffda77bd','M-95 -22Q-54 -6 13 -26Q-52 4 -95 -13Z M-72 54Q-34 71 26 40Q-22 75 -72 62Z M-59 -86Q-17 -64 47 -82L29 -108 -49 -104Z']
 ]},
 palatine:{rim:'#d9d4ec',base:'#a69fac',layers:[
  ['#766e80','M-104 8L-63 -9 -28 0 -10 38 -44 78 -89 49Z M11 -92L54 -51 72 -42 93 -9 54 0 32 -25 12 -34Z'],
  ['#e0dae3','M-76 -34a26 24 0 1 0 52 0a26 24 0 1 0 -52 0 M6 14a18 17 0 1 0 36 0a18 17 0 1 0 -36 0 M-34 51a11 10 0 1 0 22 0a11 10 0 1 0 -22 0'],
  ['#655d72','M-76 -37a25 22 0 1 0 50 0a25 22 0 1 0 -50 0 M5 11a17 16 0 1 0 34 0a17 16 0 1 0 -34 0 M-35 49a10 9 0 1 0 20 0a10 9 0 1 0 -20 0 M-4 -59a8 8 0 1 0 16 0a8 8 0 1 0 -16 0']
 ]},
 byblos:{rim:'#97c6ff',base:'#856557',layers:[
  ['#4d4840','M-115 -17L-72 -49 -35 -46 -26 -28 12 -27 34 -59 54 -44 48 -21 79 -4 114 -9 98 42 26 26 -40 72 -65 42Z M-35 -75L-9 -87 28 -66 -15 -59Z'],
  ['#9d995c','M-97 -4L-78 -31 -36 -11 -25 11 10 13 -9 33 -49 37 -73 24Z M31 -12L72 -6 64 19 39 10Z'],
  ['#dc9069','M-84 11L-51 -14 -21 -6 -11 -20 16 -23 38 -43 18 -16 -4 -15 -17 4 -51 -7Z M10 -21L34 5 56 9 32 12Z'],
  ['#ece1db','M-108 -59L-67 -55 -41 -69 -22 -61 16 -78 62 -64 91 -69 24 -112 -45 -110Z M-68 77L-11 64 21 83 58 65 104 96 -43 113Z']
 ]},
 geomeles:{rim:'#c6d0d6',base:'#8b8e8f',layers:[
  ['#555e65','M-112 -46L-55 -71 -14 -47 -9 -22 25 -14 42 25 18 41 -19 23 -55 26 -79 -8Z M42 -66L92 -39 78 -16 38 -26Z M-75 68L-32 47 -7 65 24 103 -41 109Z'],
  ['#caced0','M-94 60L-67 11 -46 7 -64 -14 -35 -1 -29 -35 -26 -1 11 -18 -19 9 15 32 -30 16 -51 53 -43 18 -64 20Z M13 -44L35 -75 59 -60 46 -41Z'],
  ['#3f474c','M-51 9a15 13 0 1 0 30 0a15 13 0 1 0 -30 0 M15 -10a9 9 0 1 0 18 0a9 9 0 1 0 -18 0 M-59 -44a7 6 0 1 0 14 0a7 6 0 1 0 -14 0']
 ]},
 earthlike:{rim:'#82ceff',base:'#234fa0',layers:[
  ['#58834d','M-83 -55L-45 -80 -19 -60 24 -75 73 -66 90 -32 69 -15 56 -23 28 -3 18 -28 -13 -22 -41 -38 -61 -15Z M-56 -8L-19 -22 19 -1 13 20 -6 27 -31 74 -48 51 -45 26 -67 9Z M49 24L78 17 80 47 46 59 31 46Z'],
  ['#d9ae6f','M-69 6L-52 -9 -19 -21 15 -1 -3 9 -27 6 -41 14Z M-9 -33L21 -56 49 -38 18 -27Z'],
  ['#f1fbffde','M-107 -10Q-51 -57 -8 -46Q-58 -44 -98 6Z M-70 32Q0 40 17 14T111 -5Q51 -5 24 22T-70 32Z M-91 -76Q-33 -66 62 -79L36 -106 -75 -102Z M-68 82L-8 77 36 87 83 74 38 108 -46 108Z']
 ]},
 mars:{rim:'#ff965e',base:'#be5d35',layers:[
  ['#f09a66','M-105 -42Q-52 -26 -19 -59T77 -59L53 -27 -17 1 -46 -13 -112 20Z M-94 66Q-10 8 35 33L86 13 85 55 -35 99Z'],
  ['#7d3728','M-100 31L-64 11 -54 -10 -18 4 12 -17 52 -21 83 -62 77 -10 52 10 13 0 -9 20 -48 12Z M-70 -43a11 10 0 1 0 22 0a11 10 0 1 0 -22 0'],
  ['#fff0d9','M-69 -82Q-39 -76 -10 -84L29 -79 66 -86 48 -110 -60 -111Z']
 ]},
 testerran:{rim:'#9eb8ff',base:'#656475',layers:[
  ['#b67a52','M-105 -23L-58 -34 -32 -12 2 -40 32 -32 29 -6 -3 7 -15 35 -47 18 -95 44Z M44 20L91 8 62 50 24 69Z'],
  ['#3a4355','M-90 -50L-59 -80 -16 -60 -34 -32Z M-90 40L-59 34 -25 64 9 47 25 80 -3 108Z'],
  ['#e3bc84','M-68 0L-27 -7 5 -29 21 -23 -19 0 -37 18Z']
 ]},
 waterplanet:{rim:'#b0eaff',base:'#3982c5',layers:[
  ['#7eb9e3','M-113 4Q-64 -12 -36 -48T92 -58Q28 -66 -11 -27T-113 4Z M-92 81Q-39 25 4 28T112 -21Q79 43 11 45T-92 81Z'],
  ['#def6ff','M-91 -12Q-47 -12 -16 -35T55 -45Q10 -47 -19 -23T-91 -12Z M-96 36Q-36 -1 0 4T100 -31Q61 15 -3 12T-96 36Z M-101 -66L-51 -79 -23 -63 25 -85 91 -65 41 -115 -46 -110Z']
 ]},
 delfos:{rim:'#ff9c52',base:'#d5522a',layers:[
  ['#93332b','M-116 -64Q-46 -9 112 -50L115 -13Q-3 21 -116 -34Z M-100 33Q-24 69 112 19L113 65Q9 95 -100 49Z'],
  ['#ffd07b','M-112 -25Q-60 -4 -24 -13Q53 7 102 -21Q21 31 -103 -13Z M-109 21Q-12 51 103 8Q4 73 -110 37Z']
 ]},
 other:{rim:'#a6c6e9',base:'#6385a4',layers:[['#b4cada','M-102 -14Q-5 2 102 -37L103 -15Q0 19 -101 4Z']]}
};
const aliases=new Map([['titan','caligo'],['marslike','mars'],['earth','earthlike'],['browndwarf','delfos']]);
const skyStyles=new Map();
function planetStyle(b){
 const name=b.name?.toLowerCase().replace(/[ _-]/g,''),key=aliases.get(name)||name;
 if(key&&Object.hasOwn(worlds,key))return worlds[key];
 const sky=b.look?.sky,moon=b.look?.moon;
 if(!/^#[0-9a-f]{6}$/i.test(sky))return moon?worlds.geomeles:worlds.other;
 const id=sky+(moon?'m':'p');
 if(!skyStyles.has(id)){
  const shade=(scale,bias=0)=>'#'+sky.slice(1).match(/../g).map(hex=>
   Math.min(255,Math.round(parseInt(hex,16)*scale+bias)).toString(16).padStart(2,'0')).join('');
  const pattern=moon?worlds.palatine:worlds.waterplanet;
  const inks=moon?[shade(.37),shade(.8,47),shade(.25,8)]:[shade(.69,22),shade(.54,100)];
  skyStyles.set(id,{rim:shade(.76,60),base:shade(.55,8),layers:pattern.layers.map(([,d],i)=>[inks[i],d])})
 }
 return skyStyles.get(id)
}
// Only large discs justify a texture. Cap the cache at two 1024² canvases
// even in modded worlds. Draw the outline at screen resolution at every zoom.
const discs=new Map();
function drawPlanet(b,r){
 const style=planetStyle(b);
 if(r<100||discs.size>=2&&!discs.has(style))planetFill(c,style,r);
 else{
  let disc=discs.get(style);
  if(!disc){
   disc=document.createElement('canvas');disc.width=disc.height=1024;
   const ctx=disc.getContext('2d');ctx.translate(512,512);
   planetFill(ctx,style,512/1.25);
   discs.set(style,disc)
  }
  c.drawImage(disc,-1.25*r,-1.25*r,2.5*r,2.5*r)
 }
 circle(0,0,r,null,style.rim)
}
function planetFill(c,{rim,base,layers},r){
 function disc(radius,fill){c.beginPath();c.arc(0,0,radius,0,Math.PI*2);c.fillStyle=fill;c.fill()}
 function gradient(x,y,r,stops){const g=c.createRadialGradient(x,y,0,x,y,r);for(const [i,col] of stops)g.addColorStop(i,col);return g}
 disc(r*1.24,gradient(0,0,r*1.24,[[0,'#0000'],[.79,rim+'75'],[1,'#0000']]));
 disc(r,base);
 c.save();c.clip();c.scale(r/100,r/100);
 for(const layer of layers){c.fillStyle=layer[0];c.fill(layer[2]??=new Path2D(layer[1]))}
 c.restore();
 disc(r,gradient(-.47*r,-.52*r,r*1.58,[[0,'#fff9'],[.31,'#ffffff08'],[.5,'#11132434'],[.74,'#070e23cb'],[1,'#02081afc']]));
 disc(r,gradient(0,0,r,[[0,'#0000'],[.88,'#0000'],[1,rim+'62']]))
}
function icon(kind,relation,b){
 const svg=document.createElementNS('http://www.w3.org/2000/svg','svg'),use=document.createElementNS(svg.namespaceURI,'use');
 if(kind==='planet'&&b){
  const {base,rim,layers}=planetStyle(b);
  svg.setAttribute('class','planetDisc');svg.setAttribute('viewBox','-100 -100 200 200');
  svg.style.backgroundColor=base;svg.style.borderColor=rim;
  for(const [color,d] of layers){
   const path=document.createElementNS(svg.namespaceURI,'path');path.setAttribute('fill',color);
   path.setAttribute('d',d);svg.append(path)
  }
  return svg
 }
 svg.setAttribute('class',kind+(relation?' '+relation:''));use.setAttribute('href',kind==='gps'?'#gps-pin':'#'+kind);svg.append(use);return svg
}
function toast(s){let n=$('#notice');n.textContent=s;n.hidden=false;clearTimeout(toast.timer);toast.timer=setTimeout(()=>n.hidden=true,2800)}
function current(){return (selected<0?visible:bodies).find(b=>b.id===selected)}
function groupOf(id){return visible.find(g=>g.members?.some(b=>b.id===id))}
function scanning(b){
 const id=data.scan?.id;
 return !!id&&(b.id===id||!!b.members?.some(m=>m.id===id))
}
function scanPanel(){
 const target=bodies.find(b=>b.id===data.scan?.id&&!b.lastSeen);
 const panel=$('#scanner');panel.hidden=!target;
 if(!target)return;
 const pct=data.scan.progress;
 panel.querySelector('small').textContent=languages.message(data.scan.phase)||(data.scan.rescan?loc('Повторный анализ'):loc('Сейчас в работе'));
 panel.querySelector('strong').textContent=target.name+' · '+lengthText(dist(target));
 panel.querySelector('b').textContent=pct+'%';
 panel.querySelector('i').style.width=pct+'%';
 panel.onclick=()=>{
  if(!matches(target)){
   $('#tagFilter').value=$('#stageFilter').value='all';
   if(!['asteroid','all'].includes(value('scope')))$('#scope').value='all';
   enabled.add('asteroid');
   if(!inHistory(target))$('#history').value='all';
   if(!oreMatches(target))$('#ore').value='all'
  }
  $('#query').value='';select(target,true);
 }
}
function groupOre(members){
 const totals=new Map();let volume=0,known=0,weighted=0;
 for(const b of members){
  const rows=materials(b);
  if(rows)known++;
  const v=mapOre(b)?.volume;
  const sized=Number.isFinite(v)&&v>=0;
  if(rows&&(sized||!rows.length))weighted++;
  for(const name of discoveries(b)||[]){
   const r=rows?.find(item=>item.name===name);
   const item=totals.get(name)||{name,hits:0,volume:0,sized:0};
   item.hits++;
   if(sized&&r){
    const amount=v*r.value/100;volume+=amount;item.volume+=amount;item.sized++
   }
   totals.set(name,item)
  }
 }
 return {known,weighted,volume,rows:[...totals.values()].sort((a,b)=>b.volume-a.volume||b.hits-a.hits||a.name.localeCompare(b.name))}
}
function groupStock(members,details){
 const byId=new Map((details||[]).map(d=>[d.id,d]));
 const blocks=new Map(),cargo=new Map();
 let known=0,partial=0,containers=0,total=0;
 function add(dest,rows){for(const r of rows)dest.set(r.name,(dest.get(r.name)||0)+r.value)}
 for(const member of members){
  total+=member.blocks||0;
  const d=byId.get(member.id);
  if(!d||!d.blocks||!d.cargo){if(d?.note)partial++;continue}
  if(languages.message(d.note))partial++;
  known++;containers+=d.containers||0;add(blocks,d.blocks);add(cargo,d.cargo)
 }
 function sorted(map){return [...map].sort((a,b)=>b[1]-a[1]||a[0].localeCompare(b[0]))}
 return {total,known,partial,containers,blocks:sorted(blocks),cargo:sorted(cargo)}
}
const openSections=new Map();
function groupSummary(b,box){
 const members=b.members,n=members.length;
 const card=el('div',null,'summary');box.append(card);
 const note=t=>card.append(el('div',t,'note'));
 function row(node,name,num){const r=el('div',null,'line');r.append(el('span',name),el('b',num));node.append(r)}
 if(b.kind==='asteroid'){
  const result=groupOre(members);
  row(card,loc('Замеры состава'),result.known+' / '+n);
  if(result.volume>0)row(card,loc('Объём ресурсов'),'≈ '+fmt(result.volume,2)+loc(' м³'));
  if(b.lastSeen)note(loc('По последним сохранённым замерам.'));
  for(const item of result.rows){
   const percent=result.volume?item.volume*100/result.volume:0;
   const share=percent<.01?'<0,01':fmt(percent,2);
   const vol=item.volume<.01?'<0,01':fmt(item.volume,2);
   row(card,item.name+' × '+item.hits,item.sized?share+'% · '+vol+loc(' м³'):loc('без объёма'))
  }
  if(result.volume)note(loc('Оценка по объёму проб без пустой породы. × показывает число астероидов с ресурсом.'));
  else if(!result.rows.length)note(result.known?loc('В изученных пробах руды не найдены.'):loc('Состав появится по мере сканирования.'));
  if(result.rows.some(r=>r.hits>r.sized))note(loc('Находки без замера входят только в число астероидов с ресурсом.'));
  if(result.weighted<result.known)note(loc('Старые пробы без объёма учтены только в числе находок. В расчёте объёма ')+result.weighted+loc(' из ')+result.known+'.');
  if(scanning(b))note(loc('В работе · ')+members.find(scanning).name+' · '+data.scan.progress+'%');
  return
 }
 const inspected=members.filter(canInspect);
 row(card,loc('Всего блоков'),fmt(members.reduce((sum,m)=>sum+(m.blocks||0),0),0));
 if(inspected.length<n)note(loc('Груз и типы блоков доступны только для своих конструкций.'));
 if(!inspected.length)return;
 const stock=groupStock(inspected,demo?Object.values(demo.details):data.members);
 row(card,loc('Прочитано объектов'),stock.known+' / '+inspected.length);
 row(card,loc('Инвентари'),fmt(stock.containers,0));
 if(stock.partial)note(loc('Неполные данные у объектов · ')+stock.partial);
 if(stock.known<inspected.length)note(loc('Суммы по типам обновляются по мере чтения.'));
 function list(key,title,items,digits){
  const wrap=el('details'),state=b.id+'/'+key;
  wrap.open=openSections.get(state)??items.length<=6;
  wrap.ontoggle=()=>{if(wrap.isConnected)openSections.set(state,wrap.open)};
  wrap.append(el('summary',title+' · '+items.length));
  for(const [name,amount] of items)row(wrap,name,fmt(amount,digits));
  box.append(wrap)
 }
 if(stock.cargo.length)list('cargo',loc('Общий груз'),stock.cargo,6);
 else if(stock.known===inspected.length&&!stock.partial)note(loc('Доступные инвентари пусты.'));
 if(stock.blocks.length)list('blocks',loc('Типы блоков'),stock.blocks,0)
}
function rowFor(b){
 const row=el('button',null,'row'+(activeId(b)?' on':''));
 if(b.piloted)row.classList.add('piloted');
 row.title=[hoverTitle(b)||b.name,relations[b.relation],b.hidden?loc('Скрыта в игре'):''].filter(Boolean).join(' · ');
 row.append(icon(b.kind,b.relation,b),el('span',b.name));
 const tags=journal.info(b)?.labels;
 if(tags?.length){
  const flag=el('span','●','tagDot');flag.style.color=tags[0].color;row.append(flag);
  row.title+=' · '+tags.map(t=>t.name).join(', ')
 }
 if(b.piloted)row.append(el('span',loc('Вы'),'badge helm'));
 if(scanning(b))row.append(el('span','◉ '+data.scan.progress+'%','badge scanning'));
 if(b.lastSeen)row.append(el('span',loc('Архив'),'badge past'));
 else if(b.source==='preview')row.append(el('span',loc('Контур'),'badge past'));
 if(b.members)row.append(el('span',b.members.length,'badge'));
 if(b.kind==='asteroid'&&!b.members&&value('ore').startsWith('ore:')){
  const sample=materials(b)?.find(r=>'ore:'+r.name===value('ore'));
  if(sample)row.append(el('span',(sample.value<.01?'<0,01':fmt(sample.value,2))+'%','badge'))
  else row.append(el('span',loc('Сигнал'),'badge scanning'))
 }
 row.append(el('small',b.kind==='player'||b.piloted?'●':lengthText(dist(b))));
 row.onclick=()=>select(b,true);return row
}
let renderKm=500;
const rangeInputs=[$('#renderKm'),$('#heatKm')];
function applyRange(km){
 renderKm=km;
 for(const input of rangeInputs)input.value=km
}
function inRange(b){return !player||!renderKm||landmark(b)||dist2(b)<=(renderKm*1000)**2}
for(const input of rangeInputs){
 input.onchange=()=>{
  if(!input.checkValidity()){applyRange(renderKm);return}
  applyRange(input.valueAsNumber);limit=120;saveSettings();filter()
 };
 input.onkeydown=e=>{if(e.key==='Enter')input.blur()}
}
function filter(){
 // Clip before physical groups and ore statistics. Camera rotation only
 // projects this subset and never alters the archive or scan limits.
 const catalog=player&&renderKm?bodies.filter(inRange):bodies;
 const hidden=bodies.length-catalog.length;
 const hint=!player&&renderKm?loc('Нет позиции игрока · показаны все'):loc('От игрока · 0 — без лимита')+(hidden?loc(' · скрыто ')+hidden:'')+
  (renderKm?loc('\nБез лимита · свои корабли и базы, планеты и спутники.'):'');
 $('#renderHint').textContent=$('#heatHint').textContent=hint;
 updateOres(catalog);
 const query=$('#query').value.trim().toLowerCase();
 const options=filterOptions(),includeEcho=$('#contactsOn').checked;
 const found=catalog.filter(b=>(!b.echo||includeEcho)&&matches(b,options)&&(!query||(b.name+' '+labels[b.kind]+(b.piloted?loc(' Вы игрок'):'')).toLowerCase().includes(query)||journal.info(b)?.search.includes(query)));
 const meters=Number(value('meters'));
 const previous=current();
 visible=cluster(found,$('#grouping').checked&&meters>=1&&meters<=1000000?meters:0);
 visible.sort(nearestFirst);
 if(selected<0&&!current()&&previous?.members){
  const survivor=previous.members.find(b=>found.some(x=>x.id===b.id));
  selected=survivor?(groupOf(survivor.id)?.id||survivor.id):0;
  if(follow<0)follow=0
 }
 if(selected>0&&!found.some(b=>b.id===selected)){if(follow===selected&&follow!==player?.id)follow=0;selected=0}
 if(follow){let tracked=(follow<0?visible:bodies).find(b=>b.id===follow);if(tracked)center=pos(tracked);else follow=0}
 $('#count').textContent=visible.length===found.length?found.length:visible.length+' / '+found.length;
 $('#count').title=loc('Строки каталога / объекты после фильтрации');
 const pending=catalog.filter(b=>isGrid(b)&&(canInspect(b)||identified(b))&&(b.armed==null||b.loot==null)).length;
 const messages=[];
 scanPanel();
 $('#survey').hidden=!data.limits&&!data.scanTotal;
 $('#survey').textContent=(!adminActive()&&!demo?loc('Детекторы · в зоне ')+(data.scanTotal||0):data.limits?.scanMeters===0?loc('Скан выключен'):!player?loc('Нет позиции игрока'):loc('В радиусе изучено ')+(data.scanned||0)+' / '+(data.scanTotal||0))+loc('   ·   В архиве ')+bodies.filter(b=>b.lastSeen).length;
 if(data.locationsPending)$('#survey').textContent+=loc(' · Уточнить координаты · ')+data.locationsPending;
 if(pending)messages.push(loc('Без полных данных о блоках: ')+pending);
 if(data.gpsReady===false)messages.push(loc('Ожидание личных GPS'));
 $('#pending').hidden=!messages.length;$('#pending').textContent=messages.join(' · ');
 $('#tune').classList.toggle('on',hideOreBelow!==300||settingIds.some(k=>value(k)!=='all'));
 for(let k in buttons){
  const count=k==='player'&&player?1:catalog.filter(b=>b.kind===k).length;
  const active=value('scope')==='all'?enabled.has(k):value('scope')===k||value('scope')==='structures'&&isGrid({kind:k});
  buttons[k].hidden=k==='grid'&&!count;
  buttons[k].lastChild.textContent=count;
  buttons[k].classList.toggle('off',!active);buttons[k].setAttribute('aria-pressed',active)
 }
 const list=$('#objects'),frag=document.createDocumentFragment();
 for(const b of visible.slice(0,limit))frag.append(rowFor(b));
 if(visible.length>limit){const more=el('button',loc('Ещё объекты…'),'row');more.onclick=()=>{limit+=120;filter()};frag.append(more)}
 if(!visible.length)frag.append(el('div',bodies.length?loc('Нет совпадений'):languages.message(data.status)||loc('Подключение…'),'note'));
 const scroll=list.scrollTop;list.replaceChildren(frag);list.scrollTop=scroll;
 expedition.update(found);showInfo()
}
const ranges=$('#ranges'),rangeForm=$('#rangeForm'),scanKm=$('#scanKm'),discoverKm=$('#discoverKm');
let editing=false,saving=false,revision=null,switching=false;
const changeMode=$('#changeMode');
changeMode.onclick=async()=>{
 if(!data.mode?.allowed||switching||saving||!connected||demo)return;
 const enable=!data.mode.admin,rev=data.mode.revision;
 if(enable&&!confirm(loc('Включить админский режим для этого одиночного мира? Станут доступны дальний скан, остановка кораблей, смена владельца и редактирование груза. Изменения останутся в мире после отключения режима.')))return;
 switching=true;changeMode.disabled=true;
 try{
  const res=await fetch('/api/mode?admin='+(enable?1:0)+'&revision='+rev,{method:'POST'});
  if(!res.ok)throw Error();
  editing=false;
  try{localStorage.setItem('orbita.modeChange',crypto.randomUUID())}catch{}
  pollSoon()
 }catch{toast(loc('Режим не изменён. Проверьте текущий мир.'))}
 finally{switching=false;changeMode.disabled=false}
};
function showLimits(limits){
 const admin=adminActive();
 changeMode.hidden=!!demo||!data.mode?.allowed;
 changeMode.setAttribute('aria-pressed',String(admin));
 changeMode.title=admin?loc('Вернуться в обычный режим'):loc('Включить админский режим');
 $('#comparisonNote').hidden=admin;
 ranges.hidden=!limits||!!demo;
 $('#rangeForm').hidden=!admin;
 $('#linkMode').disabled=!admin||!data.mode?.allowed||!!demo||!!$('#linkMode').dataset.pending;
 if(!$('#linkMode').dataset.pending)$('#linkMode').checked=data.mode?.linked!==false;
 $('#linkNote').textContent=admin?loc('Правило для обычного режима. Администратор видит все объекты.'):data.mode?.linked!==false?loc('Нужен передатчик с маршрутом до вас. Без связи наблюдения хранятся на посту.'):loc('Общая сеть всех своих радаров.');
 if(ranges.hidden)return;
 if(data.mode?.revision!==revision){revision=data.mode?.revision;editing=false;discoverKm.setCustomValidity('')}
 scanKm.max=admin||!data.mode?'10000':'1';
 discoverKm.closest('.pair').hidden=!admin;discoverKm.disabled=!admin;
 $('#scanHint').textContent=admin?loc('От игрока. Ноль отключает скан или снимает предел обнаружения.'):loc('Ноль отключает скан руды. Обнаружение зависит от радаров.');
 $('#rangeLabel').textContent=!admin?loc('Детекторы'):(admin?loc('Админ · '):'')+(limits.scanMeters?fmt(limits.scanMeters/1000,3)+loc(' км'):loc('выкл.'));
 $('#rangeLabel').style.color=admin?'#ffbe70':'';
 $('#modeNote').textContent=admin?loc('Управление доступно в карточке конструкции. При выходе из мира режим сбросится.'):loc('Личный обзор до 1 км. Для анализа нужны включённые детекторы руды.')+(data.mode?.allowed?'':loc(' Для админского режима нужен одиночный мир.'));
 if(!editing&&!saving){
  scanKm.value=limits.scanMeters/1000;
  discoverKm.value=limits.discoveryMeters/1000
 }
}
rangeForm.oninput=()=>{editing=true;discoverKm.setCustomValidity('')};
rangeForm.onsubmit=async e=>{
 e.preventDefault();
 if(saving||switching||demo)return;
 const scan=Math.round(scanKm.valueAsNumber*1000),discovery=discoverKm.disabled?0:Math.round(discoverKm.valueAsNumber*1000);
 if(discovery&&discovery<scan){
  discoverKm.setCustomValidity(loc('Радиус обнаружения должен покрывать радиус скана. 0 снимает предел.'));
  discoverKm.reportValidity();return
 }
 saving=true;for(const f of rangeForm.elements)f.disabled=true;
 try{
  const res=await fetch('/api/limits?scan='+scan+'&discovery='+discovery+(data.mode?'&revision='+revision:''),{method:'POST'});
  if(!res.ok)throw Error();
  editing=false;ranges.open=false;
  showLimits({scanMeters:scan,discoveryMeters:discovery});
  toast(loc('Радиусы сохранены'));pollSoon()
 }catch{toast(loc('Не удалось сохранить радиусы'))}
 finally{saving=false;for(const f of rangeForm.elements)f.disabled=false}
};
function saveSettings(){
 try{if(!demo)localStorage.setItem('orbita.1.1',JSON.stringify({renderKm,hideOreBelow,history:value('history'),meters:Number(value('meters')),grouping:$('#grouping').checked,gpsMode:value('gpsMode')}))}catch{}
}
try{
 const saved=!demo&&JSON.parse(localStorage.getItem('orbita.1.1'));
 if(saved){
  if(Number.isFinite(saved.hideOreBelow)&&saved.hideOreBelow>=0)oreFloor.value=hideOreBelow=saved.hideOreBelow;
  if(Number.isFinite(saved.renderKm)&&saved.renderKm>=0)applyRange(saved.renderKm);
  const meters=saved.meters??Math.round(Number(saved.km)*1000);
  if(Number.isInteger(meters)&&meters>=1&&meters<=1000000)$('#meters').value=meters;
  $('#grouping').checked=saved.grouping!==false;
  $('#history').value=['live','past'].includes(saved.history)?saved.history:'all';
  $('#gpsMode').value=saved.gpsMode==='visible'?'visible':'all';
  if(saved.meters==null&&saved.km!=null)saveSettings()
 }
}catch{}
function controls(){
 const input=$('#meters');
 input.value=Number.isFinite(input.valueAsNumber)?Math.min(1000000,Math.max(1,Math.round(input.valueAsNumber))):1000;
 $('#meters').disabled=!$('#grouping').checked;limit=120;saveSettings();filter()
}
$('#meters').disabled=!$('#grouping').checked;
for(const k of ['planet','asteroid','ship','building','grid','gps','player']){
 let b=buttons[k]=el('button',null,k);b.title=groups[k];b.setAttribute('aria-label',groups[k]);
 b.append(icon(k),el('span','0'));
 b.onclick=()=>{
  const scope=value('scope');
  if(scope!=='all'){
   enabled.clear();
   for(const key of Object.keys(labels))if(key===scope||scope==='structures'&&isGrid({kind:key}))enabled.add(key);
   $('#scope').value='all'
  }
  if(enabled.has(k))enabled.delete(k);else enabled.add(k);
  controls()
 };
 $('#filters').append(b)
}
$('#scope').onchange=()=>{if(value('scope')==='all')Object.keys(labels).forEach(k=>enabled.add(k));controls()};
for(const k of [...settingIds,'grouping','meters'])$('#'+k).onchange=controls;
$('#meters').oninput=()=>{if(value('meters')&&$('#meters').checkValidity())controls()};
$('#meters').onkeydown=e=>{if(e.key==='Enter')e.target.blur()};
$('#tune').onclick=()=>{const t=$('#settings');t.hidden=!t.hidden;$('#tune').setAttribute('aria-expanded',!t.hidden)};
function setOreFloor(n){
 oreFloor.value=hideOreBelow=n;
 oreCache=new WeakMap();siteCache=new WeakMap();
 pickedSite=siteFilter='';sitePage=0;
}
oreFloor.onchange=()=>{
 if(!oreFloor.checkValidity()){oreFloor.value=hideOreBelow;return}
 setOreFloor(oreFloor.valueAsNumber);controls()
};
oreFloor.onkeydown=e=>{if(e.key==='Enter')oreFloor.blur()};
$('#reset').onclick=()=>{setOreFloor(300);for(const k of [...settingIds,'scope'])$('#'+k).value='all';
 $('#query').value='';Object.keys(labels).forEach(k=>enabled.add(k));controls()};
$('#back').onclick=()=>select(groupOf(selected),true);
let siteHeat=false,shallow=false;
let geology=0,siteFilter='',pickedSite='',sitePage=0,sitePins=[];
function siteKey(s){return [s.name,s.x,s.y,s.z].join('|')}
function siteTint(name){
 const metal=name.trim().toLowerCase();
 if(['cu','медь','copper'].includes(metal))return '#ff9762';
 if(['co','кобальт','cobalt'].includes(metal))return '#579fff';
 if(['fe','железо','iron'].includes(metal))return '#ffda83';
 const fixed={ni:'#82d2ef',никель:'#82d2ef',nickel:'#82d2ef',
  u:'#a3ec64',уран:'#a3ec64',uranium:'#a3ec64',ice:'#b6eeff',лёд:'#b6eeff',лед:'#b6eeff',
  si:'#e3aaff',кремний:'#e3aaff',silicon:'#e3aaff',au:'#ffd75e',золото:'#ffd75e',gold:'#ffd75e'};
 const tint=fixed[name.toLowerCase()];if(typeof tint==='string')return tint;
 let hash=0;for(const ch of name)hash=(hash*31+ch.charCodeAt(0))|0;
 return 'hsl('+Math.abs(hash%360)+' 82% 70%)'
}
function siteList(sites){
 const list=mapSites(sites).filter(s=>!siteFilter||s.name===siteFilter);
 const depth=s=>s.depth>0?s.depth:Infinity;
 return shallow&&!current()?.stale?list.sort((a,b)=>depth(a)-depth(b)):list
}
function showDeposits(box,b,sites){
 const names=[...new Set(sites.map(s=>s.name))];
 if(!names.includes(siteFilter))siteFilter='';
 const visibleSites=siteList(sites),open=geology===b.id;
 box.append(el('div',loc('Области залежей · ')+visibleSites.length,'section'));
 const toggle=el('button',open?loc('Вернуться к общей карте'):loc('Показать залежи на карте'),'oreToggle');
 toggle.onclick=()=>{
  geology=open?0:b.id;
  if(!open)fit([b],10);else near(b);
  showInfo();draw()
 };
 box.append(toggle);
 const menu=el('div',null,'oreFilters');
 for(const name of ['',...names]){
  const btn=el('button',name||loc('Все'));
  if(name)btn.style.color=siteTint(name);
  btn.classList.toggle('on',name===siteFilter);
  btn.onclick=()=>{siteFilter=name;sitePage=0;pickedSite='';showInfo();draw()};
  menu.append(btn)
 }
 box.append(menu,el('div',loc('GPS указывает на примерный центр области. Размеры даны по осям мира. Одна жила может пересекать несколько областей.'),'note'));
 const depthKnown=s=>!b.stale&&Number.isFinite(s.depth)&&s.depth>0;
 const options=el('div',null,'oreFilters');
 if(open&&!b.stale){
  const heat=el('button',loc('Плотность залежей'),'localHeat');
  heat.classList.toggle('on',siteHeat);
  heat.onclick=()=>{siteHeat=!siteHeat;showInfo();draw()};
  options.append(heat)
 }
 if(visibleSites.some(depthKnown)){
  const order=el('button',loc('Сначала неглубокие'),'byDepth');
  order.classList.toggle('on',shallow);
  order.onclick=()=>{shallow=!shallow;sitePage=0;pickedSite='';showInfo();draw()};
  options.append(order)
 }
 box.append(options);
 if(open&&siteHeat&&!b.stale)box.append(el('div',loc('Теплее там, где в этой проекции больше центров областей. Каждая область имеет одинаковый вес.'),'note'));
 if(visibleSites.some(depthKnown))box.append(el('div',loc('Глубина до центра области оценена по 26 направлениям. Прочерк означает, что измерения нет.'),'note'));
 if(!data.detail?.detectorSurvey&&sites.length>=512)box.append(el('div',loc('Показаны первые 512 областей.'),'note'));
 sitePage=Math.min(sitePage,Math.floor((visibleSites.length-1)/12));
 if(visibleSites.length>12){
  const nav=el('div',null,'line'),prev=el('button','←'),next=el('button','→');
  prev.disabled=!sitePage;next.disabled=(sitePage+1)*12>=visibleSites.length;
  prev.onclick=()=>{sitePage--;showInfo()};next.onclick=()=>{sitePage++;showInfo()};
  nav.append(prev,el('span',(sitePage+1)+' / '+Math.ceil(visibleSites.length/12)),next);box.append(nav)
 }
 for(const s of visibleSites.slice(sitePage*12,sitePage*12+12)){
  const row=el('div',null,'siteRow'),go=el('button',s.name+(player?' · '+lengthText(dist(s)):'')),gps=el('button','GPS');
  go.style.color=siteTint(s.name);row.classList.toggle('on',pickedSite===siteKey(s));
  go.onclick=()=>{geology=b.id;pickedSite=siteKey(s);fit([b],10);showInfo();draw()};
  gps.title=loc('Копировать центр области');gps.disabled=!s.gps||!connected||!!demo||!!gpsPending;
  gps.onclick=()=>gpsAction(b,'copy',s);
  const depth=el('small',depthKnown(s)?loc('Глубина ≈ ')+fmt(s.depth,1)+loc(' м')+(s.depthStep?loc(' · шаг до ')+fmt(s.depthStep,1)+loc(' м'):''):loc('Глубина —'),'siteDepth');
  row.append(go,gps,el('small',[s.dx,s.dy,s.dz].map(v=>fmt(v,1)).join(' × ')+loc(' м')),depth);
  if(s.volume!=null)depth.textContent+=' · ≈ '+fmt(s.volume,2)+loc(' м³');
  const add=el('button',loc('+ В маршрут'),'siteRoute');
  add.onclick=()=>expedition.append({...s,name:b.name+' · '+s.name},'route');
  row.append(add);
  if(canAddGps(b)){
   const mark=el('button',loc('+ Маркер залежи в игре'),'siteMarker');
   mark.disabled=!connected||!s.gps||!!gpsPending||!!awaitingGps;
   mark.onclick=()=>gpsAction(b,'add',s);
   row.append(mark)
  }
  box.append(row)
 }
}
const siteEdges=[[0,1],[0,2],[0,4],[1,3],[1,5],[2,3],[2,6],[3,7],[4,5],[4,6],[5,7],[6,7]];
const siteGeometry=new WeakMap();
function drawDepositBox(s,color,active){
 let corners=siteGeometry.get(s);
 if(!corners){
  corners=Array.from({length:8},(_,i)=>[s.x+(i&1 ? .5 : -.5)*s.dx,s.y+(i&2 ? .5 : -.5)*s.dy,s.z+(i&4 ? .5 : -.5)*s.dz]);
  siteGeometry.set(s,corners)
 }
 const points=corners.map(project);
 c.globalAlpha=active ? .95 : .38;c.lineWidth=active?2:1;c.strokeStyle=color;
 c.beginPath();
 for(const [i,j] of siteEdges){
  const a=points[i],z=points[j];if(a&&z){c.moveTo(a.x,a.y);c.lineTo(z.x,z.y)}
 }
 c.stroke();c.globalAlpha=1
}
function drawDeposits(b,sites){
 const origin=project(pos(b));sitePins=[];
 c.save();
 if(origin){
  const r=b.radius*origin.k;
  circle(origin.x,origin.y,r,'#d59a5220','#e4bc8580');
  c.fillStyle='#ebc18e';c.font='12px Segoe UI';
  c.fillText(loc('Условный контур'),origin.x-48,origin.y-r-9)
 }
 const displayed=siteFilter?sites.filter(s=>s.name===siteFilter):sites;
 if(siteHeat&&!b.stale)expedition.densityMap(displayed.map(b=>({b,weight:1})));
 const items=[],tints=new Map();
 for(const s of displayed){
  const p=project(pos(s));if(!p)continue;
  const size=Math.max(s.dx,s.dy,s.dz)*p.k,margin=Math.max(8,size);
  if(p.x < -margin||p.y < -margin||p.x>width+margin||p.y>height+margin)continue;
  items.push({s,p,size,active:!!pickedSite&&siteKey(s)===pickedSite})
 }
 items.sort((a,b)=>a.active-b.active||a.p.z-b.p.z);
 const dense=items.length>96;
 for(const {s,p,size,active} of items){
  if(!tints.has(s.name))tints.set(s.name,siteTint(s.name));
  const color=tints.get(s.name);
  if(active||(!dense&&size>=6))drawDepositBox(s,s.dirty?'#ff8062':color,active);
  if(dense&&!active){
   c.fillStyle=s.dirty?'#ff8062':color;c.fillRect(p.x-2,p.y-2,4,4)
  }else{
   c.lineWidth=active?2:1;
   circle(p.x,p.y,active?7:4,color,active?'white':s.dirty?'#ff8062':'#08121d')
  }
  if(active||items.length<=8){
   c.font='600 13px Segoe UI';c.lineWidth=4;c.strokeStyle='#08121d';
   c.strokeText(s.name,p.x+10,p.y-5);c.fillStyle=color;c.fillText(s.name,p.x+10,p.y-5)
  }
  sitePins.push({s,x:p.x,y:p.y})
 }
 c.restore()
}
let forgetting=null;
function archiveButton(box,b){
 if(demo||!b.echo&&b.source!=='archive'||!b.lastSeen||!data.worldKey||!data.sessionKey)return;
 const request={id:b.id,sessionKey:data.sessionKey,worldKey:data.worldKey,lastSeen:b.lastSeen};
 const pending=forgetting?.sessionKey===request.sessionKey;
 const btn=el('button',pending&&forgetting.id===b.id?loc('Удаление…'):loc('Удалить из архива'),'forgetRock');
 btn.disabled=!connected||pending;
 btn.onclick=async()=>{
  if(!connected||forgetting||!confirm(loc('Удалить «')+b.name+loc('» из архива мира «')+data.world+'»?\n'+
    (player?loc('Расстояние от вас · ')+lengthText(dist(b))+'\n':'')+
    loc('Последнее наблюдение · ')+new Date(b.lastSeen).toLocaleString(languages.culture)+'\n\n'+
    (b.echo?loc('Последняя позиция и прогноз будут удалены. Теги и заметки сохранятся.'):loc('Запись и результаты сканирования будут удалены. Сам астероид в игре, теги и заметки сохранятся. При новом обнаружении он снова появится на карте.'))))return;
  forgetting=request;btn.disabled=true;btn.textContent=loc('Удаление…');
  try{
   const response=await fetch('/api/archive/remove',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(request)});
   if(response.status===409){toast(loc('Запись изменилась или уже удалена. Обновляю карту.'));return}
   if(!response.ok)throw Error();
   const result=await response.json();
   if(data.sessionKey!==request.sessionKey||data.worldKey!==request.worldKey)return;
   if(result.ok&&selected===b.id&&current()?.lastSeen===request.lastSeen)select(null);
   toast(result.ok?b.name+loc(' удалён из архива'):languages.message(result.message))
  }catch{toast(loc('Удаление не подтверждено. Проверьте архив после обновления карты.'))}
  finally{forgetting=null;showInfo();pollSoon()}
 };
 box.append(btn)
}
const rescans=new Set();
function rescanButton(box,b,d){
 if(demo||!adminActive()||!b.ore||b.lastSeen||!data.sessionKey||!data.mode)return;
 const key=data.sessionKey+'/'+b.id;
 const reason=rescans.has(key)?loc('Отправка запроса…'):d?.rescanBlocked??(d?loc('Порода не загружена'):loc('Проверка доступности…'));
 const btn=el('button',reason||loc('Пересканировать'),'rescan');
 btn.disabled=!!reason||!connected;
 btn.title=loc('Повторный анализ залежей, глубины и состава без кэша. Интервал — 5 минут.');
 const request={id:b.id,sessionKey:data.sessionKey,worldKey:data.worldKey,revision:data.mode.revision};
 btn.onclick=async()=>{
  if(!connected||rescans.has(key))return;
  rescans.add(key);btn.disabled=true;
  try{
   const response=await fetch('/api/rescan',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(request)});
   if(!response.ok)throw Error();
   const reply=await response.json();
   toast(languages.message(reply.message))
  }catch{toast(loc('Перескан не подтверждён. Проверьте мир и радиус сканирования.'))}
  finally{rescans.delete(key);pollSoon()}
 };
 box.append(btn)
}
function showInfo(){
 desk.sync();
 let b=current(),pane=$('#info');pane.hidden=!b;if(!b)return;
 const prev=pane.scrollTop;
 $('#kind').replaceChildren(icon(b.kind,b.relation,b),document.createTextNode(b.members?loc('ГРУППА · ')+b.members.length:labels[b.kind].toUpperCase()));
 $('#kind').className=b.piloted?'piloted':b.kind+(b.relation?' '+b.relation:'');
 $('#back').hidden=!groupOf(selected);$('#gps').hidden=!!b.members;$('#coords').hidden=!!b.members;
 $('#name').textContent=b.name;
 $('#distance').textContent=b.piloted?loc('Вы управляете этим кораблём'):b.kind==='player'?loc('Позиция игрока'):player?lengthText(dist(b))+loc(' от вас'):loc('Позиция игрока неизвестна');
 $('#gps').disabled=!connected||!b.gps||!!demo||!!gpsPending;
 $('#makeGps').hidden=!canAddGps(b);
 $('#makeGps').disabled=!connected||!b.gps||!!gpsPending||!!awaitingGps;
 $('#makeGps').textContent=awaitingGps?loc('Ожидаю подтверждения SE2…'):loc('+ Добавить маркер в игру');
 $('#makeGps').title=loc('Создать видимую личную GPS-точку на текущих координатах объекта');
 $('#gps').title=demo?loc('В демонстрации GPS отключён'):b.gps?loc('Скопировать GPS с округлением до ближайшего метра'):loc('Ожидание проверенной точки SE2');
 const coords=$('#coords');coords.replaceChildren();
 pos(b).forEach((n,i)=>coords.append(el('span','XYZ'[i]),el('span',fmt(n,2)+loc(' м'))));
 const oldList=$('#details .namesakes'),sameScroll=oldList?.dataset.id===String(b.id)?oldList.scrollTop:0;
 const d=data.detail?.id===b.id&&(!isGrid(b)||canInspect(b))?data.detail:null,box=$('#details');box.replaceChildren();
 const section=s=>box.append(el('div',s,'section')),note=s=>box.append(el('div',s,'note'));
 function line(name,n){const r=el('div',null,'line');r.append(el('span',name),el('b',n));box.append(r)}
 function summary(){
  section(loc('Конструкция'));
  line(loc('Номер на карте'),'№'+b.id);
  if(b.relation)box.append(el('div',relations[b.relation],b.relation));
  line(loc('Скорость'),b.speed==null?'—':fmt(b.speed,2)+loc(' м/с'));
  line(loc('Оружие'),b.armed==null?loc('Неизвестно'):b.armed?loc('Есть'):loc('Нет'));
  line(loc('Лут'),b.loot==null?loc('Неизвестно'):b.loot?loc('Есть'):loc('Нет'));
  if(!canInspect(b)&&!b.echo&&identified(b)===false&&(b.armed==null||b.loot==null))
   note(loc('Оружие и лут видны в пределах 1 км от игрока. У активного радара радиус распознавания равен половине заданной дальности, но не меньше 1 км от антенны.'));
  line(loc('Блоки'),fmt(b.blocks,0));
  if(b.size&&!d?.systems)line(loc('Д × Ш × В'),[b.size.z,b.size.x,b.size.y].map(n=>fmt(n,2)).join(' × ')+loc(' м'))
 }
 if(isGrid(b)&&!b.members&&!canInspect(b)){
  summary();
  note(loc('В обычном режиме подробности и 3D-схема доступны только для своих конструкций.'))
 }
 journal.card(box,b);
 frontier.card(box,b);operations.card(box,b);
 if(b.members){
  $('#distance').textContent=loc('До центра · ')+lengthText(dist(b));
  const enemies=b.members.filter(x=>x.relation==='hostile').length;
  if(enemies)box.append(el('div',loc('Враждебных объектов: ')+enemies,'hostile'));
  groupSummary(b,box);
  section(loc('Состав группы'));
  for(const m of b.members)box.append(rowFor(m));
  pane.scrollTop=prev;return
 }
 if(b.kind==='gps'){
  note(b.hidden?loc('Скрыта в игре'):loc('Видима в игре'));
  const near=bodies.filter(m=>m.kind==='asteroid'&&Math.hypot(...sub(pos(m),pos(b)))<=1000)
   .sort((u,v)=>Math.hypot(...sub(pos(u),pos(b)))-Math.hypot(...sub(pos(v),pos(b))));
  if(near.length)section(loc('Астероиды в пределах 1 км от GPS'));
  for(const a of near){
   const r=rowFor(a);r.lastChild.textContent=lengthText(Math.hypot(...sub(pos(a),pos(b))));
   r.onclick=()=>{$('#query').value='';$('#scope').value='all';$('#history').value='all';$('#ore').value='all';$('#tagFilter').value=$('#stageFilter').value='all';enabled.add('asteroid');select(a,true)};
   box.append(r)
  }
 }
 if(b.kind==='planet'){section(loc('Размеры'));line(loc('Радиус'),lengthText(b.radius));line(loc('Диаметр'),lengthText(2*b.radius));if(player)line(loc('Над средним радиусом'),lengthText(dist(b)-b.radius))}
 if(b.kind==='asteroid'){
  if(b.lastSeen){
   section(loc('Последнее наблюдение'));note(new Date(b.lastSeen).toLocaleString(languages.culture));
   note(loc('Историческая точка. Положение и состав сейчас не подтверждены.'));
   archiveButton(box,b);
  }else if(b.source==='preview')note(loc('Клиент передал положение астероида. Анализ начнётся после загрузки породы.'));
  else if(b.source)note(loc('Источник · ')+({server:loc('мир'),client:loc('клиент'),render:loc('отрисовка'),'client-generator':loc('генератор клиента'),'server-generator':loc('генератор мира')}[b.source]||b.source));
  section(loc('Полезные ресурсы'));
  if(!adminActive()&&!demo){
   line(loc('Разведка'),b.explored>0?fmt(b.explored,2)+' %':loc('Не исследован'));
   note(loc('Доля обследованных ячеек воксельного хранилища. Состав за их пределами неизвестен.'));
   if(d?.detectorSurvey&&mapSites(d.sites)?.length){
    note(loc('Золотым отмечены участки с рудой, красным — изменённые после бурения. Пустые ячейки входят только в процент разведки.'));
    const focus=el('button',loc('Показать участки с рудой'),'oreToggle');
    focus.onclick=()=>{$('#areasOn').checked=true;geology=0;fit([b],10);showInfo();draw()};
    box.append(focus)
   }
  }
  rescanButton(box,b,d);
  if(b.stale)note(loc('Порода изменилась. До повторной проверки глубина скрыта, объём и доли могут быть устаревшими.'));
  if(b.located)note(loc('Координаты залежей · ')+new Date(b.located).toLocaleString(languages.culture));
  if(b.ore?.distant)note(loc('Дальний замер · админский режим'));
  const shown=mapOre(b),m=d?.materials&&!shown?.hidden?d:shown;
  const shownSites=mapSites(d?.sites);
  const hidden=shown?.hidden||((d?.sites?.length||0)-(shownSites?.length||0));
  if(hidden){
   note(loc('Скрыто участков до ')+fmt(hideOreBelow,2)+loc(' м³ включительно · ')+hidden);
   const show=el('button',loc('Показать все объёмы'),'showAllVolumes');
   show.onclick=()=>{setOreFloor(0);controls()};box.append(show)
  }
  if(m?.step)line(loc('Шаг выборки'),(b.ore?.fineStep?lengthText(b.ore.fineStep)+' – ':'')+lengthText(m.step));
  if(shown?.volume>0)line(shown.hidden?loc('Видимый объём'):loc('Объём ресурсов'),shown.volume<.01?loc('< 0,01 м³'):'≈ '+fmt(shown.volume,2)+loc(' м³'));
  for(const name of signals(b)??[]){
   if(!m?.materials?.some(r=>r.name===name))line(name,loc('Сигнал · без объёма'))
  }
  if(m?.materials){
    for(const r of m.materials)line(r.name,(r.value<.01?'< 0,01':fmt(r.value,2))+' %');
    if(m.materials.length)note(loc('Доли среди найденных ресурсов, без пустой породы. Мелкие жилы могут не попасть в выборку.'));
    if(b.ore?.time)note(loc('Измерено ')+new Date(b.ore.time).toLocaleString(languages.culture));
    if(!d?.note&&b.ore?.note)note(languages.message(b.ore.note))
  }else if(b.lastSeen)note(loc('Замер состава не сохранён.'))
  veins.card(box,b,d);
  if(shownSites?.length)showDeposits(box,b,shownSites);
  else if(hidden)note(loc('Все измеренные участки скрыты фильтром.'));
  else if(b.ore?.detectorUnavailable)note(loc('Детектор не поддерживает эту породу. Доступна выборка состава.'));
  else if(b.ore&&!b.ore.detected)note(loc('Доступна только выборка. Координат залежей нет.'));
  else if(b.ore?.detected?.length===0)note(loc('Детектор не выделил отдельные залежи.'));
 }
 if(isGrid(b)){
  if(b.echo){
   section(loc('Последнее наблюдение'));
   line(loc('Давность'),fmt(b.echo.ageMs/60000,1)+loc(' мин игрового времени'));
   note(b.echo.sources.join(' · ')+(b.echo.delayed?loc(' · получено с задержкой'):''));
   if(b.echo.pinned)note(loc('Закреплено тегом'));
   if(frontier.movingEcho(b))note(loc('GPS указывает последнее подтверждённое положение. Пунктир — прогноз без учёта манёвров.'));
   archiveButton(box,b)
  }
  if(canInspect(b)){
   if(b.exposure!=null){
    section(loc('РЭБ · модель радара 50 км'));
    line(loc('Обнаружение излучения'),lengthText(b.signalRadius));
    line(loc('Сопровождение цели'),lengthText(b.exposure));
    note(loc('Модель «Орбиты». На ИИ противников и наведение оружия SE2 не влияет.'))
   }
   for(const sensor of b.detectors||[]){
    line(loc('Детектор · ')+lengthText(sensor.range),!sensor.working?(languages.message(sensor.inactiveReason)||loc('Нет поиска')):sensor.connected?loc('Работает'):loc('Нет связи'));
    if(sensor.signals?.length)note(loc('Сигналы SE2 · ')+sensor.signals.join(', '))
   }
   aerial.card(box,b);
   shipLayout.card(box,b);
   gridActions.card(box,b);
   fleet.card(box,b,d?.systems)
  }
  const name=b.name.trim();
  const same=bodies.filter(m=>isGrid(m)&&m.name.trim()===name).sort(nearestFirst);
  if(same.length>1){
   const block=el('div',null,'namesakes');
   block.dataset.id=String(b.id);
   section(loc('Одинаковое имя · ')+same.length);
   for(const m of same){
    const row=rowFor(m);
    row.querySelector('span').textContent='№'+m.id+' · '+labels[m.kind];
    row.onclick=()=>{
     if(!matches(m))$('#reset').click();
     else if($('#query').value.trim()&&!m.name.toLowerCase().includes($('#query').value.trim().toLowerCase()))$('#query').value='';
     select(m,true)
    };
    block.append(row)
   }
   box.append(block);block.scrollTop=sameScroll
  }
  if(canInspect(b))summary();
  if(d?.owners){for(const owner of d.owners)note(owner);if(!d.owners.length)note(loc('Нет данных о владельце или фракции'))}
  if(d?.cargo){section(loc('Груз · инвентарей ')+d.containers);for(const r of d.cargo)line(r.name,fmt(r.value,6));if(!d.cargo.length)note(loc('В доступных инвентарях предметов нет'))}
  if(d?.blocks){section(loc('Типы блоков'));for(const r of d.blocks)line(r.name,fmt(r.value,0))}
 }
 if(d?.note)note(languages.message(d.note)+(d.progress<100?' · '+d.progress+' %':''));
 if(!d&&(adminActive()&&b.kind==='asteroid'&&!b.lastSeen&&b.source!=='preview'&&!b.ore||canInspect(b)))note(loc('Запрос данных…'));
 if(!demo && !b.gps && connected && d)note(loc('GPS пока не прошёл проверку игры.'));
 pane.scrollTop=prev
}
function openCluster(b){
 // Reproject around the actual objects, even if the badge was moved to avoid the player.
 const before=scale;
 fit(b.items,1);
 if(scale<before*1.5){
  const nearest=b.items.reduce((a,v)=>dist2(v)<dist2(a)?v:a);
  center=pos(nearest);scale=Math.min(16,before*2.5)
 }
 draw()
}
function select(b,recenter=false){
 if(b&&!b.items&&!b.members&&!inRange(b)){toast(loc('За пределами прорисовки · ')+lengthText(dist(b))+loc(' от вас'));return}
 if(b?.id!==selected){
  veins.reset();
  geology=sitePage=0;siteFilter=pickedSite='';
  if(!demo&&data.detail?.systems&&data.detail.id!==b?.id)data.detail=null
 }
 if(b?.items){openCluster(b);return}
 selected=b?.id||0;$('#info').scrollTop=0;
 if(b && width<850)$('#catalog').hidden=true;
 if(width<850 && b){if(expedition.open())expedition.fold();desk.active('off',false);$('#show').hidden=false}
 if(recenter&&b){center=pos(b);follow=b.id}
 else follow=0;
 if(demo)data.detail=demo.details[selected];
 filter();pollSoon()
}
function near(b){if(!b)return;if(b.items){openCluster(b);return}if(b.members){fit(b.members,1);return;}center=pos(b);follow=b.id;scale=Math.min(width,height)/Math.max(200, b.kind==='player'||b.piloted?8000:b.radius*4||500);draw()}
function fit(all=visible,minRadius=200){
 if(!all.length)return;
 let lo=[Infinity,Infinity,Infinity],hi=lo.map(x=>-x);
 for(const b of all)pos(b).forEach((x,i)=>{lo[i]=Math.min(lo[i],x-(b.radius||0));hi[i]=Math.max(hi[i],x+(b.radius||0))});
 center=lo.map((x,i)=>(x+hi[i])/2);follow=0;
 const r=all.reduce((n,b)=>Math.max(n,Math.hypot(...sub(pos(b),center))+(b.radius||0)),minRadius);
 scale=Math.min(16,Math.min(space(),height-125)*.405/r);draw()
}
function space(){
 const left=!desk.pane.hidden?desk.pane:expedition.open()?$('#tools'):$('#catalog');
 const l=left.hidden?(width>=850?66:0):left.offsetWidth+left.offsetLeft+10,r=$('#info').offsetWidth?$('#info').offsetWidth+30:0;
 ox=width/2+(width-l-r>210?(l-r)/2:0);oy=height*.47;return Math.max(width*.39,width-l-r)
}
function axes(){
 const a=Math.cos(yaw),s=Math.sin(yaw),p=Math.cos(pitch),t=Math.sin(pitch);
 return mode==='XY'?[[1,0,0],[0,1,0],[0,0,1]]:mode==='XZ'?[[1,0,0],[0,0,1],[0,-1,0]]:mode==='YZ'?[[0,1,0],[0,0,1],[1,0,0]]:[[a,0,-s],[-t*s,p,-t*a],[p*s,t,p*a]]
}
function project(v){
 const x=v[0]-center[0],y=v[1]-center[1],w=v[2]-center[2];
 const [u,t,a]=basis,z=(x*a[0]+y*a[1]+w*a[2])*scale,f=Math.max(height,width)*1.15;
 if(mode==='3D'&&z>f*.97)return null;
 const k=scale*(mode==='3D'?f/(f-z):1);
 return {x:ox+k*(x*u[0]+y*u[1]+w*u[2]),y:oy-k*(x*t[0]+y*t[1]+w*t[2]),k,z}
}
function circle(x,y,r,fill,stroke){
 c.beginPath();c.arc(x,y,r,0,Math.PI*2);if(fill){c.fillStyle=fill;c.fill()}if(stroke){c.strokeStyle=stroke;c.stroke()}
}
function path(points,color,fill){
 c.beginPath();points.forEach(([x,y],i)=>i?c.lineTo(x,y):c.moveTo(x,y));c.strokeStyle=color;if(fill){c.fillStyle=fill;c.fill()}c.stroke()
}
function backdrop(){
 stars=document.createElement('canvas');stars.width=width;stars.height=height;const g=stars.getContext('2d');
 const bg=g.createRadialGradient(width*.5,height*.45,0,width*.5,height*.45,width*.79);
 bg.addColorStop(0,'#102138');bg.addColorStop(.64,'#080f1c');bg.addColorStop(1,'#040910');
 g.fillStyle=bg;g.fillRect(0,0,width,height);
 let seed=77;function random(){seed=seed*16807%2147483647;return seed/2147483647}
 for(let i=0;i<width*height/660;i++){const s=random()**4*1.45+.45;g.fillStyle='rgba(187,219,255,'+(random()*.55+.08)+')';g.fillRect(random()*width,random()*height,s,s)}
}
function rulerStep(){
 let step=10**Math.floor(Math.log10(145/scale));if(step*scale<38)step*=5;else if(step*scale<76)step*=2;
 return step
}
function grid(){
 c.lineWidth=1;
 const step=rulerStep();
 const h=mode==='3D'?'XZ':mode,i='XYZ'.indexOf(h[0]),j='XYZ'.indexOf(h[1]);
 const mid=center.map(x=>Math.round(x/step)*step);if(mode==='3D')mid[1]=center[1]-step*1.55;
 const size=mode==='3D'?11:Math.ceil(Math.max(width,height)/step/scale)+2;
 c.save();c.lineWidth=.8;
 for(let k=-size;k<=size;k++){
   for(const [u,v] of [[i,j],[j,i]]){
    let a=mid.slice(),b=mid.slice();a[u]=b[u]=mid[u]+k*step;a[v]-=size*step;b[v]+=size*step;
    if(mode==='3D'){
     const z=q=>dot(sub(q,center),basis[2])*scale,cut=Math.max(height,width)*.95;
     if(z(a)>cut&&z(b)>cut)continue;
     const clip=(s,t)=>s.map((x,n)=>x+(t[n]-x)*(cut-z(s))/(z(t)-z(s)));
     if(z(a)>cut)a=clip(a,b);if(z(b)>cut)b=clip(b,a)
    }
    const p=project(a),q=project(b);
    if(p&&q)path([[p.x,p.y],[q.x,q.y]],k%5?'#577ca324':'#6994bb43')
   }
 }
 c.restore();
}
function drawScale(){
 const step=rulerStep(),pixels=step*scale,x=24,y=height-31;
 path([[x,y-4],[x,y],[x+pixels,y],[x+pixels,y-4]],'#92aec9');
 c.fillStyle='#a6bbce';c.font='12px Consolas';c.fillText(lengthText(step),x,y-10);
 if(width>720){
 const u=width-73-($('#info').hidden?0:$('#info').offsetWidth+20),v=height-133;
 for(let i=0;i<3;i++){
 const x=basis[0][i],y=-basis[1][i],col=['#fc9e94','#68dec0','#83bbff'][i];
 if(Math.hypot(x,y)<.08)continue;
 path([[u,v],[u+x*28,v+y*28]],col);c.fillStyle=col;c.fillText('XYZ'[i],u+x*39-3,v+y*39+4)
 }}
}
function drawShip(b,col){
 // Local forward and up are expressed in world coordinates by the game.
 if(!b.forward||!b.up){path([[0,-9],[8,7],[0,3],[-8,7],[0,-9]],col,col+'55');return}
 const f=b.forward,u=b.up;
 const side=[f[1]*u[2]-f[2]*u[1],f[2]*u[0]-f[0]*u[2],f[0]*u[1]-f[1]*u[0]];
 const pt=(x,y,z)=>{
  const v=f.map((d,i)=>d*x+side[i]*y+u[i]*z);
  return [dot(v,basis[0]),-dot(v,basis[1])]
 };
 const tip=pt(17,0,0),left=pt(-9,-9,-3),right=pt(-9,9,-3),fin=pt(-7,0,6),base=pt(-5,0,0);
 circle(0,0,13,'#061323a6',col+'55');
 path([tip,left,base,right,tip],col,col+'55');
 path([left,fin,right],col+'be');path([fin,tip],col);
 circle(...tip,2.6,'#ffffff',col);
 if(Math.hypot(...tip)<4){if(dot(f,basis[2])>0)circle(0,0,4,col);else{path([[-4,-4],[4,4]],col);path([[-4,4],[4,-4]],col)}}
}
function separateMarkers(){
 // Keep the true anchor and draw a leader only for screen-space collisions.
 const fronts=hits.filter(t=>t.b.kind==='player'||t.b.kind==='gps'||isGrid(t.b));
 if(!fronts.length)return;
 for(const p of hits){
  if(p.parent||p.b.kind!=='asteroid'||p.b.members||p.r>35)continue;
  const other=fronts.find(t=>Math.hypot(t.x-p.x,t.y-p.y)<p.r+12);
  if(!other)continue;
  const ax=p.x,ay=p.y,a=Math.atan2(ay-other.y,ax-other.x);
  for(const angle of [a,a+.95,a-.95,a+1.8,a-1.8,a+Math.PI]){
   const x=ax+Math.cos(angle)*(p.r+20),y=ay+Math.sin(angle)*(p.r+20);
   if(x<12||x>width-12||y<12||y>height-12||fronts.some(t=>Math.hypot(t.x-x,t.y-y)<p.r+14))continue;
   p.x=x;p.y=y;path([[ax,ay],[x,y]],'#dcbd8c99');break;
  }
 }
}
// Minimum-size asteroid icons dominate dense views. Render each variation
// once at 2x resolution. Selection, tags and hit testing remain independent.
const rockIcons=new Map();
function drawRock(ctx,angle,r,archive,col){
 const pts=[];
 ctx.beginPath();
 for(let i=0;i<8;i++){
  const a=i*Math.PI/4+angle,n=r*(.78+.19*Math.sin(i*37+angle));
  const x=Math.cos(a)*n,y=Math.sin(a)*n;
  pts.push([x,y]);ctx.lineTo(x,y)
 }
 ctx.closePath();ctx.fillStyle=archive?'#30455a':'#805736';ctx.fill();
 ctx.strokeStyle=col;if(archive)ctx.setLineDash([3,3]);ctx.stroke();
 if(archive)ctx.setLineDash([]);
 ctx.beginPath();ctx.moveTo(...pts[3]);ctx.lineTo(0,0);ctx.lineTo(...pts[6]);
 ctx.moveTo(0,0);ctx.lineTo(...pts[0]);ctx.strokeStyle='#dfac79';ctx.stroke()
}
function rockIcon(b,col){
 const angle=b.id&31,key=angle+(b.lastSeen?32:0);
 if(!rockIcons.has(key)){
  const image=document.createElement('canvas');image.width=image.height=32;
  const ctx=image.getContext('2d');ctx.scale(2,2);ctx.translate(8,8);ctx.lineWidth=1.5;
  drawRock(ctx,angle,6,!!b.lastSeen,col);rockIcons.set(key,image)
 }
 return rockIcons.get(key)
}
function marker(p){
 const {x,y,b,r}=p,col=tint(b);
 c.save();c.translate(x,y);c.lineWidth=1.5;
 if(b.echo)c.globalAlpha=.55;
 if(b.items){
  const line=b.relation==='hostile'?colors.hostile:b.gpsOnly?colors.gps:'#7cdbf6';
  const a=r+2;
  path([[-a+6,-14],[a-6,-14],[a,-7],[a,7],[a-6,14],[-a+6,14],[-a,7],[-a,-7],[-a+6,-14]],line,hover===b.id?'#245066':'#102637');
  c.fillStyle=line;c.font='bold 13px Consolas';c.textAlign='center';c.fillText(b.count,0,4);
 }else if(b.members){
  circle(0,0,r+4,'#0b1527dd',col);circle(0,0,r+1,'#122237',col);
  c.fillStyle=col;c.font='bold 12px Consolas';c.textAlign='center';c.fillText(b.members.length,0,4);
 }else if(b.piloted){
  circle(0,0,17,'#e5f5ff18','#ffffff99');drawShip(b,col)
 }else if(b.kind==='gps'){
  path([[0,10],[7,-2],[5,-8],[0,-10],[-5,-8],[-7,-2],[0,10]],col,'#362f18');
  circle(0,-3,2.5,col)
 }else if(b.kind==='building'){
  path([[-8,8],[-8,-4],[0,-10],[8,-4],[8,8],[-8,8]],col,col+'30');path([[-2,8],[-2,1],[2,1],[2,8]],col)
 }else if(b.kind==='grid'){path([[-7,7],[-7,-7],[7,-7],[7,7],[-7,7]],col,col+'30')}
 else if(b.kind==='planet'){
  drawPlanet(b,r)
 }else if(b.kind==='player'){circle(0,0,14,'#ffffff10','#daeaff60');circle(0,0,8,'#102839',col);circle(0,0,3.5,'white')}
 else if(b.kind==='ship'){drawShip(b,col)}
 else{
   if(r===6&&!b.relation)c.drawImage(rockIcon(b,col),-8,-8,16,16);
   else drawRock(c,b.id&31,r,!!b.lastSeen,col)
 }
 const flags=journal.info(b)?.labels;
 if(flags?.length)flags.slice(0,3).forEach((t,i)=>circle(r+2+i*6,-r,3.6,t.color,'#061224'));
 if(activeId(b)||hover===b.id){
  c.lineWidth=1.5;let d=r+7;
  for(let i=0;i<4;i++){c.rotate(Math.PI/2);path([[d-6,d],[d,d],[d,d-6]],'#e0fcff')}
 }
 c.restore()
}
// Screen-space expansion is independent of the physical grouping threshold.
// Keep the same group object for selection, the catalogue and the summary.
const expandedGroups=new Set();
function mapHits(){
 const next=new Set(),out=[];
 function add(b,p,parent=null){
  if(!p)return null;
  const r=b.members?(b.members.length>99?16:13):b.kind==='planet'?Math.min(Math.max(12,b.radius*p.k),Math.max(width,height)*2):b.kind==='asteroid'?Math.min(parent?29:56,Math.max(6,b.radius*p.k)):10;
  if(p.x+r<0||p.y+r<0||p.x-r>width||p.y-r>height)return null;
  const hit={...p,b,r,parent};out.push(hit);return hit
 }
 for(const b of visible){
  const p=project(pos(b));
  if(!b.members){add(b,p);continue}
  // Hysteresis avoids rapid open/close transitions for moving ships.
  // The lower bound lets even coincident projections expand at high zoom.
  const span=(p?.k??scale)*Math.max(10,b.span);
  const open=span>=(expandedGroups.has(b.id)?68:90);
  const badge=add(b,p);
  if(!open)continue;
  next.add(b.id);
  if(badge)badge.expanded=true;
  for(const member of b.members)add(member,project(pos(member)),b)
 }
 expandedGroups.clear();for(const id of next)expandedGroups.add(id);
 return compactHits(out)
}
// Only the canvas is aggregated. Catalogue, group summaries, follow targets
// and server requests always refer to bodies or physical proximity groups.
function compactHits(input){
 const overview=rulerStep()>=10000;
 if(input.length<2||(!overview&&mode!=='3D'))return input;
 const dense=input.length>160;
 const keepBadges=!dense||input.filter(h=>h.expanded).length<=40;
 const unit=Math.max(52,Math.ceil(Math.sqrt(width*height/180)));
 // Use the world-space focus, not projected depth or player position.
 // At close zoom no density limit may collapse the inner 50 km.
 const bins=new Map(),out=[];
 for(const h of input){
  const b=h.b;
  const d2=focusDist2(b);
  if(b.kind==='player'||landmark(b)||activeId(b)||scanning(b)||
    (!overview&&d2<=50000**2)||
    (overview&&h.expanded&&keepBadges)||(overview&&!dense&&(h.parent||h.k>=.025))){out.push(h);continue}
  // GPS pins have their own colour and counts. Never count an expanded
  // group's badge in addition to its members.
  if(h.expanded)continue;
  const band=overview?1:d2>250000**2?2:d2>100000**2?1:0;
  const size=band===2?unit*1.25:band===1?unit:unit*.55;
  const gpsOnly=b.kind==='gps',key=(gpsOnly?'g':'b')+band+':'+Math.floor(h.x/size)+','+Math.floor(h.y/size);
  let cell=bins.get(key);
  if(!cell){cell={first:h,items:[],x:0,y:0,count:0,gpsOnly,hostile:false};bins.set(key,cell)}
  const weight=b.members?.length||1;
  cell.items.push(b);cell.count+=weight;cell.x+=h.x*weight;cell.y+=h.y*weight;
  if(b.relation==='hostile')cell.hostile=true
 }
 for(const [key,cell] of bins){
  const {first,items,count,x,y,gpsOnly,hostile}=cell;
  if(items.length===1){out.push(first);continue}
  const b={items,count,id:'zoom:'+key,kind:'cluster',name:loc('Приблизить'),gpsOnly,relation:hostile?'hostile':null};
  out.push({x:x/count,y:y/count,z:first.z,b,r:count>999?22:count>99?18:15})
 }
 return out
}
function spaceGroups(){
 // Give every projected member its own hit target, even directly along the
 // viewing axis. Retain the true anchor with a leader for displaced icons.
 const cells=new Map(),unit=72;
 function cell(x,y){return Math.floor(x/unit)+','+Math.floor(y/unit)}
 function keep(h){
  const k=cell(h.x,h.y);
  if(!cells.has(k))cells.set(k,[]);
  cells.get(k).push(h)
 }
 function radius(h){return h.b.members?h.r+5:h.b.kind==='ship'?16:Math.max(12,h.r)}
 function clear(x,y,r){
  for(let i=-1;i<=1;i++)for(let j=-1;j<=1;j++){
   const found=cells.get(cell(x+i*unit,y+j*unit));if(!found)continue;
   for(const a of found)if((x-a.x)**2+(y-a.y)**2<(r+radius(a)+5)**2)return false
  }
  return true
 }
 const move=[],pins=hits.filter(p=>p.b.kind==='player'||p.b.piloted||p.b.kind==='gps');
 for(const h of hits){
  if(h.b.items||h.parent||h.expanded||(ownGrid(h.b)&&!h.b.piloted)||
    h.b.members&&pins.some(p=>Math.hypot(h.x-p.x,h.y-p.y)<h.r+18))move.push(h);
  else if(h.b.kind!=='planet')keep(h)
 }
 move.sort((a,b)=>Number(!!a.expanded)-Number(!!b.expanded)||(Number(a.b.id)||0)-(Number(b.b.id)||0));
 for(const h of move){
  const {x,y}=h,r=radius(h);
  if(!clear(x,y,r)){
   for(let i=0;i<100;i++){
    const angle=i*2.39996323-Math.PI/2,offset=r+19+2.05*i;
    const u=x+Math.cos(angle)*offset,v=y+Math.sin(angle)*offset;
    if(u<r||v<r||u>width-r||v>height-r||!clear(u,v,r))continue;
    h.x=u;h.y=v;h.anchor=[x,y];break
   }
  }
  keep(h)
 }
 c.save();c.lineWidth=1;
 for(const h of move){
  if(h.anchor)path([h.anchor,[h.x,h.y]],'#b3ced47a')
 }
 c.restore()
}
function paint(){
 raf=0;space();basis=axes();c.drawImage(stars,0,0);grid();sitePins=[];
 if(geology&&selected===geology&&current()&&data.detail?.id===selected&&(veins.visible()||mapSites(data.detail.sites)?.length)){
  hits=[];drawDeposits(current(),veins.visible()?[]:mapSites(data.detail.sites));veins.paint();expedition.paths();expedition.pins();drawScale();return
 }
 geology=0;hits=mapHits();
 function layer(b){return b.piloted?3:b.kind==='planet'?0:b.kind==='player'?2:1}
 hits.sort((a,b)=>layer(a.b)-layer(b.b)||a.z-b.z);
 // A planet is a backdrop, not an occluder for map overlays or labels.
 if(discs.size===2)for(const style of discs.keys()){
  if(!hits.some(h=>h.b.kind==='planet'&&h.r>=100&&planetStyle(h.b)===style))discs.delete(style)
 }
 for(const h of hits)if(h.b.kind==='planet')marker(h);
 expedition.heatmap();frontier.paint();expedition.paths();
 separateMarkers();spaceGroups();
 for(const h of hits)if(h.b.kind!=='planet')marker(h);
 // Draw above clustered and overlapping markers. Redraw only on map updates.
 const busyMarker=hits.find(h=>h.b.id===data.scan?.id)||hits.find(h=>scanning(h.b));
 if(busyMarker){
  const {x,y,r,b}=busyMarker,d=r+(b.members?8:5),a=-Math.PI/2;
  c.save();c.translate(x,y);c.lineWidth=3;
  circle(0,0,d,null,'#1e555d');c.beginPath();c.arc(0,0,d,a,a+Math.PI*2*data.scan.progress/100);c.strokeStyle='#69ffde';c.stroke();
  c.translate(-d*.75,-d*.75);c.lineWidth=1.4;
  circle(0,0,9,'#0d303a','#67eddf');circle(0,0,5,null,'#5fcaba');
  path([[0,0],[5,-5]],'#8effec');circle(-2,2,1.5,'#8effec');c.restore()
 }
 let boxes=[];c.font='600 13px "Segoe UI",Arial';c.lineWidth=4;c.lineJoin='round';
 function priority(b){return b.piloted?11:b.id===hover?10:activeId(b)||scanning(b)?9:b.relation==='hostile'?8:b.kind==='gps'?7:ownGrid(b)?6:b.kind==='planet'?5:b.kind==='player'?4:b.kind==='ship'?3:1}
 for(const {b,x,y,r,expanded} of hits.filter(h=>!h.b.items).sort((a,b)=>priority(b.b)-priority(a.b)||focusDist2(a.b)-focusDist2(b.b)).slice(0,220)){
  if(expanded&&b.id!==selected&&b.id!==hover)continue;
  let name=(scanning(b)&&!expanded?'◉ '+data.scan.progress+'%  ':b.lastSeen?'◷ ':'')+caption(b,true),px=x+r+10,py=y+4,w=c.measureText(name).width;
  const candidates=[[px,py],[x-r-10-w,py],[x-w/2,y-r-10],[x-w/2,y+r+19]];
  const slot=candidates.find(([u,v])=>u>=0&&u+w<width&&v>=14&&v<height-12&&
   !boxes.some(([a,b,l])=>Math.abs(b-v)<20&&u<a+l+9&&u+w+9>a)&&
   !hits.some(t=>t.b.kind!=='planet'&&t.b.id!==b.id&&Math.max(u-t.x,0,t.x-u-w)**2+(t.y-v+4)**2<(t.r+7)**2));
  if(!slot)continue;
  [px,py]=slot;
  boxes.push([px,py,w]);c.strokeStyle='#091324';c.strokeText(name,px,py);c.fillStyle=b.relation==='hostile'?tint(b):activeId(b)?'white':tint(b);c.fillText(name,px,py);
  if(boxes.length>=70)break
 }
 expedition.pins();drawScale()
}
function draw(){if(!raf)raf=requestAnimationFrame(paint)}
function resize(){
 width=canvas.clientWidth;height=canvas.clientHeight;let d=Math.min(devicePixelRatio||1,2);
 canvas.width=width*d;canvas.height=height*d;c.setTransform(d,0,0,d,0,0);backdrop();space();basis=axes();draw()
}
function pixel(e){const r=canvas.getBoundingClientRect();return [e.clientX-r.left,e.clientY-r.top]}
function pick(x,y){
 const possible=hits.filter(p=>Math.hypot(p.x-x,p.y-y)<Math.max(14,p.r));
 possible.sort((a,b)=>Number(a.b.kind==='planet')-Number(b.b.kind==='planet')||Math.hypot(a.x-x,a.y-y)-Math.hypot(b.x-x,b.y-y)||a.r-b.r);
 return possible[0]?.b
}
function pan(dx,dy){center=center.map((n,i)=>n+(-dx*basis[0][i]+dy*basis[1][i])/scale);follow=0}
function zoom(f,x=ox,y=oy){
 const old=scale;scale=Math.min(16,Math.max(1e-10,scale*f));
 // Cursor anchoring pans the free camera. A tracked target stays at the viewport centre.
 if(!follow&&(x!==ox||y!==oy))pan((ox-x)*(scale/old-1),(oy-y)*(scale/old-1));draw()
}
let rightDrag=false;
canvas.onpointerdown=e=>{rightDrag=false;let [x,y]=pixel(e);drag={x,y,pan:mode!=='3D'||e.shiftKey||e.button!==0,moved:0};canvas.setPointerCapture(e.pointerId)};
canvas.onpointermove=e=>{
 let [x,y]=pixel(e);
 if(!drag){
  const target=pick(x,y),id=target?.id||0;
  if(hover!==id){hover=id;canvas.style.cursor=typeof id==='string'?'zoom-in':id?'pointer':'grab';canvas.title=hoverTitle(target);draw()}
  return
 }
 let dx=x-drag.x,dy=y-drag.y;drag.moved+=Math.hypot(dx,dy);drag.x=x;drag.y=y;
 if(e.buttons&2&&drag.moved>=4)rightDrag=true;
 if(drag.moved>3){if(drag.pan)pan(dx,dy);else{yaw-=dx*.008;pitch=Math.max(-1.53,Math.min(1.53,pitch+dy*.008))}draw()}
};
canvas.onpointerup=e=>{
 if(drag?.moved<4&&e.button===0){
  const [x,y]=pixel(e);
  if(geology){
   const pin=sitePins.filter(v=>Math.hypot(v.x-x,v.y-y)<14).sort((a,b)=>Math.hypot(a.x-x,a.y-y)-Math.hypot(b.x-x,b.y-y))[0];
   if(expedition.click(x,y,pin?.s)){drag=null;return}
   if(pin){
    pickedSite=siteKey(pin.s);sitePage=Math.floor(siteList(data.detail.sites).indexOf(pin.s)/12);
    showInfo();$('#details .siteRow.on')?.scrollIntoView({block:'nearest'});draw()
   }
  }else{const b=pick(x,y);if(!expedition.click(x,y,b))select(b)}
 }
 drag=null
};
canvas.onpointercancel=()=>drag=null;
canvas.ondblclick=e=>{if(!expedition.capturing())near(pick(...pixel(e)))};
canvas.addEventListener('wheel',e=>{e.preventDefault();zoom(Math.exp(Math.max(-1,Math.min(1,-e.deltaY*.0018))),...pixel(e))},{passive:false});
$('#mode').onclick=e=>{if(!e.target.dataset.mode)return;mode=e.target.dataset.mode;
 for(const b of $('#mode').children)b.classList.toggle('on',b===e.target);
 $('#hint').textContent=(mode==='3D'?loc('Вращение — мышь     ·     Сдвиг — Shift + мышь'):loc('Сдвиг — мышь'))+loc('     ·     Масштаб — колесо или клик по кластеру');basis=axes();draw()};
$('#query').oninput=()=>{limit=120;filter()};
$('#close').onclick=()=>select(null);
$('#zoom').onclick=()=>near(current());
$('#home').onclick=()=>{geology=0;showInfo();if(player)near(player);else toast(loc('Позиция игрока недоступна'))};
$('#all').onclick=()=>{geology=0;showInfo();fit()};$('#plus').onclick=()=>zoom(1.8);$('#minus').onclick=()=>zoom(1/1.8);
function panel(hidden){$('#catalog').hidden=hidden;$('#show').hidden=!hidden;if(!hidden&&width<850)select(null);draw()}
$('#hide').onclick=()=>desk.go('off');$('#show').onclick=()=>desk.go('objects');
window.onkeydown=e=>{
 if(['INPUT','SELECT','TEXTAREA'].includes(e.target.tagName)||e.ctrlKey||e.altKey||e.metaKey||e.isComposing||e.target.isContentEditable||document.querySelector('dialog[open]'))return;
 if(e.key==='Escape'&&expedition.capturing()){expedition.stop();return}
 if(e.key==='Escape'&&geology){geology=0;showInfo();draw()}else if(e.key==='Escape')select(null);
 if(e.code==='KeyF')$('#all').click();
 if(e.code==='Space'&&e.target.tagName!=='BUTTON'){e.preventDefault();$('#home').click()}
};
let gpsPending=null,awaitingGps=null;
function canAddGps(b){
 return !demo&&!!data.mode?.allowed&&data.gpsReady===true&&!!data.sessionKey&&!b.members&&b.kind!=='gps'
}
function checkMarker(){
 const expected=awaitingGps;
 if(!expected)return;
 if(data.sessionKey!==expected.session){awaitingGps=null;return}
 const point=bodies.find(b=>b.kind==='gps'&&b.name===expected.name&&
  pos(b).every((n,i)=>Math.abs(n-expected.xyz[i])<=.5));
 if(point){
  awaitingGps=null;
  toast(loc('GPS добавлен в игру · ')+point.name)
 }else if(Date.now()>=expected.until){
  awaitingGps=null;toast(loc('GPS пока не появился в списке игры. Проверьте личные метки.'))
 }
}
async function gpsAction(b,action,site=null){
 const gps=site?site.gps:b?.gps;
 if(!gps||!connected||demo||gpsPending||!data.sessionKey||b.members||(action==='add'&&awaitingGps))return;
 const request={action,id:b.id,sessionKey:data.sessionKey,worldKey:data.worldKey};
 if(site)request.site=gps;
 gpsPending=request;showInfo();
 try{
  const response=await fetch('/api/gps',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(request)});
  if(data.sessionKey!==request.sessionKey||data.worldKey!==request.worldKey)return;
  if(response.status===409){toast(loc('Данные GPS изменились. Обновляю карточку.'));return}
  if(!response.ok)throw Error();
  const result=await response.json();
  if(!result.ok)throw Error(languages.message(result.message));
  if(action==='copy'){
   toast(loc('SE2 проверила GPS в буфере · для новой точки выберите добавление из буфера'))
  }else{
   if(!result.marker||!pos(result.marker).every(Number.isFinite))throw Error();
   awaitingGps={session:request.sessionKey,name:result.marker.name,xyz:pos(result.marker),until:Date.now()+8000};
   toast(loc('Ожидаю появления метки в игре…'));checkMarker()
  }
 }catch(err){
  if(data.sessionKey!==request.sessionKey)return;
  if(action==='copy'){
   const m=$('#manual'),i=m.querySelector('input');i.value=gps;
   if(!document.querySelector('dialog[open]')){m.showModal();i.select()}
   toast(languages.message(err.message)||loc('Не удалось проверить буфер SE2. Скопируйте строку вручную.'))
  }else toast(languages.message(err.message)||loc('Создание GPS не подтверждено. Проверьте список в игре.'))
 }finally{gpsPending=null;showInfo();pollSoon()}
}
$('#gps').onclick=()=>gpsAction(current(),'copy');
$('#makeGps').onclick=()=>gpsAction(current(),'add');
$('#manual button').onclick=()=>$('#manual').close();
function apply(next){
 languages.game(next.culture);
 if(next.sessionKey===data.sessionKey&&next.mode?.revision===data.mode?.revision&&selected>0){
  const track=current()?.track,b=track&&next.bodies.find(v=>v.track===track);
  if(b&&b.id!==selected){if(follow===selected)follow=b.id;selected=b.id}
 }
 if(next.sessionKey!==data.sessionKey||next.worldKey!==data.worldKey){skyStyles.clear();discs.clear()}
 if(next.worldKey!==data.worldKey){selected=follow=geology=0;siteFilter=pickedSite='';started=false;openSections.clear();expandedGroups.clear()}
 journal.update(next.journal);
 if(next.mode?.revision!==data.mode?.revision){
  veins.reset();
  geology=0;siteFilter=pickedSite='';hover=null;canvas.title='';awaitingGps=null;
  if(adminActive()&&!next.mode?.admin){
   $('#query').value='';
   for(const key of [...settingIds,'scope'])$('#'+key).value='all';
   Object.keys(labels).forEach(k=>enabled.add(k))
  }
  if(selected<0||!next.bodies.some(b=>b.id===selected))selected=0;
  if(!next.bodies.some(b=>b.id===follow))follow=0;
  $('#details').replaceChildren();$('#notice').hidden=true
 }
 if(next.world!==data.world||next.mode?.revision!==data.mode?.revision){rockCache=null;$('#ore').value='all';openSections.clear();expandedGroups.clear()}
 const prior=player;
 if(languages.id!=='ru-RU')for(const b of next.bodies){
  if(b.kind==='asteroid'&&b.name==='Астероид '+b.id)b.name=loc('Астероид')+' '+b.id;
  if(b.kind==='player'&&b.name==='Вы')b.name=loc('Вы')
 }
 data=next;connected=true;showLimits(next.limits);
 desk.profileChanged();
 const controlled=data.bodies.find(b=>b.piloted&&isGrid(b));
 bodies=controlled?data.bodies.filter(b=>b.kind!=='player'):data.bodies;
 shipLayout.session(next.sessionKey);
 player=controlled||bodies.find(b=>b.kind==='player');
 checkMarker();
 if(hover&&typeof hover==='number')canvas.title=hoverTitle(bodies.find(b=>b.id===hover));
 journal.refreshRanges();
 if(prior&&player&&prior.id!==player.id){
  if(follow===prior.id)follow=player.id;
  if(selected===prior.id&&prior.kind==='player')selected=player.id
 }
 $('#world').textContent=data.world||loc('Нет активного мира');
 let stale=data.time&&Date.now()-data.time>7000;
 $('#live').textContent=stale?loc('Нет обновлений'):languages.message(data.status);$('#live').classList.toggle('ready',!stale&&!!bodies.length);
 if(stale)connected=false;
 aerial.update();gridActions.update();economy.update();operations.update();
 fleet.update(next,stale);
 $('#missing').hidden=!data.omitted;$('#missing').textContent=loc('Пропущено объектов: ')+(data.omitted||0);

 if(!bodies.length){started=false;follow=selected=0}
 filter();
 if(!started&&bodies.length){
   started=true;
   if(player&&!demo){near(player);if(!bodies.some(b=>b!==player&&inRange(b)&&dist(b)<3500))fit()}else fit()
 }
 desk.update()
}
const viewId=crypto.randomUUID();
let cursor='',catalogue;
function unpack(packet){
 const patch=packet.changes;
 if(!patch){cursor='';catalogue=null;return packet}
 if(patch.since&&(patch.since!==cursor||!catalogue||packet.sessionKey!==data.sessionKey||packet.worldKey!==data.worldKey||packet.mode?.revision!==data.mode?.revision)){
  cursor='';catalogue=null;throw Error(loc('Нужен полный снимок'))
 }
 if(!patch.since)catalogue=new Map();
 for(const id of patch.removed)catalogue.delete(id);
 for(const b of packet.bodies)catalogue.set(b.id,b);
 cursor=patch.cursor;
 return {...packet,bodies:Array.from(catalogue.values())}
}
let timer,busy=false;
window.addEventListener('storage',e=>{if(e.key==='orbita.modeChange')pollSoon()});
document.addEventListener('visibilitychange',()=>{if(!document.hidden)pollSoon()});
function pollSoon(){if(!demo&&!busy){clearTimeout(timer);timer=setTimeout(poll,25)}}
async function poll(){
 if(busy)return;busy=true;
 const id=selected,controller=new AbortController(),timeout=setTimeout(()=>controller.abort(),4500);
 try{
  const group=id<0?current():null;
  const ids=group&&isGrid(group)?group.members.filter(canInspect).map(b=>b.id):[];
  const extra=ids.length?'&members='+ids.join(','):'';
  let response=await fetch('/api/world?focus='+Math.max(0,id)+extra+fleet.query()+'&view='+viewId,{cache:'no-store',signal:controller.signal,headers:{'X-Orbita-Since':cursor||'0'}});
  if(!response.ok)throw Error('HTTP '+response.status);
  apply(unpack(await response.json()))
 }catch{connected=false;aerial.update();expedition.refresh();gridActions.update();economy.update();operations.update();$('#live').classList.remove('ready');$('#live').textContent=loc('Нет связи');$('#gps').disabled=true;$('#world').textContent=loc('Сервер недоступен')}
 finally{clearTimeout(timeout);busy=false;timer=setTimeout(poll,id!==selected?40:document.hidden?3000:800)}
}
frontier.init();operations.init();expedition.init();journal.init();fleet.init();desk.init();window.onresize=resize;resize();panel(width<720);$('#mode button').click();
if(demo){apply(demo);if(width>940){select(bodies.find(b=>b.kind==='ship'));fit()}}else poll();
