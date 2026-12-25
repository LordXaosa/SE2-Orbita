// Run with Node.js and Playwright. All HTTP requests use synthetic data.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
(async()=>{
const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-gpu','--disable-extensions']});
try{
 const page=await browser.newPage({viewport:{width:1480,height:940}});
 const errors=[];
 page.on('pageerror',error=>errors.push(error.message));
 const rock={id:4,name:'Астероид 4',kind:'asteroid',x:500,y:0,z:0,radius:128,preview:['Fe','U']};
 const sites=[{name:'Fe',x:540,y:26,z:22,dx:15,dy:24,dz:8,gps:'iron',depth:12.5,depthStep:2},
              {name:'U',x:475,y:-42,z:-20,dx:30,dy:18,dz:12,gps:'uranium'}];
 const data={world:'Fixture',status:'Тест',bodies:[{id:1,name:'Вы',kind:'player',x:0,y:0,z:0,radius:0},rock],
  detail:{id:4,sites,progress:22},scan:{id:4,phase:'Оценка объёма',progress:22},scanTotal:1};
 data.worldKey='test';
 data.journal={world:'test',version:0,tags:[],entries:{}};
 rock.discovered=Date.now();
 const tabIds=new Set();
 const changes=[];
 const radioRequests=[];
 const rescans=[];
 const removals=[];
 const gpsRequests=[];
 const guid='00000000-0000-0000-0000-000000000024';
 const ice={id:guid,name:'Лёд',type:'Ore',mass:1,divisible:true};
 const stores=[7,5,0].map((n,i)=>({grid:i+2,ship:'Скат',key:String(i).repeat(32),name:'Отсек '+i,
  current:n,max:200,cargo:n?[{stack:0,item:ice,amount:n}]:[]}));
 const panels={
  stop:{members:[{name:'Дозор',speed:12,spin:0},{name:'Bullfrog',speed:12,spin:0.4}]},
  owner:{current:[{name:'Я',count:8}],options:{'9007199254740993':'Фракция',npc:'NPC'}},
  cargo:{items:[{id:guid,name:'Лёд',divisible:true}],containers:[
   {index:0,name:'Контейнер A',max:1000,current:0,amounts:{},protected:[]},
   {index:1,name:'Контейнер B',max:1000,current:80,amounts:{[guid]:80},protected:[]}]}
 };
 data.mode={admin:false,allowed:true,revision:3};
 data.limits={scanMeters:1000,discoveryMeters:50000};
 await page.route('**/*',r=>{
  const u=new URL(r.request().url());
  if(u.hostname!=='127.0.0.1')return r.abort();
  if(u.pathname==='/api/deposits')return r.fulfill({json:{sessionKey:'scan14',sites:{50:[
   {name:'Fe',x:1000,y:0,z:0,dx:2,dy:2,dz:2,depth:3,volume:15},
   {name:'Fe',x:1001,y:0,z:0,dx:1,dy:2,dz:2,depth:22,volume:5},
   {name:'U',x:1010,y:0,z:0,dx:1,dy:2,dz:2,depth:14,volume:10}]}}});
  if(u.pathname==='/api/economy')return r.fulfill({json:{time:Date.now(),sessionKey:'single',ships:3,stores,
    flows:[{item:ice,received:9,spent:2}],observedMs:1800000}});
  if(u.pathname==='/api/blueprints')return r.fulfill({json:[{name:'Скат',key:'ship',count:5}]});
  if(u.pathname==='/api/blueprint')return r.fulfill({json:{bill:{blocks:5,unknown:1,items:[{item:ice,amount:10}]}}});
  if(u.pathname==='/api/gps'){
   const req=r.request().postDataJSON();gpsRequests.push(req);
   assert.equal(r.request().method(),'POST');
   if(req.action==='copy')return r.fulfill({json:{ok:true}});
   if(req.site)return r.fulfill({json:{ok:false,message:'Такая метка уже есть в ваших GPS.'}});
   return r.fulfill({json:{ok:true,marker:{name:rock.name,x:500,y:0,z:0}}})
  }
  if(u.pathname==='/api/archive/remove'){
   assert.equal(r.request().method(),'POST');
   removals.push(r.request().postDataJSON());
   return removals.length===1?r.fulfill({status:409}):r.fulfill({json:{ok:true}})
  }
  if(u.pathname==='/api/rescan'){
   rescans.push(r.request().postDataJSON());
   return r.fulfill({json:{ok:true,message:'Добавлен в очередь'}})
  }
  if(u.pathname==='/api/antenna'){
   radioRequests.push(r.request().postDataJSON());
   return r.fulfill({json:{ok:true}})
  }
  if(u.pathname==='/api/admin'){
   const body=r.request().postDataJSON();
   if(body.action==='removeShip'&&!body.confirm)
    return r.fulfill({json:{ok:true,ticket:'7'.repeat(32),panel:{total:1,members:[{name:'Aquila',id:body.id,count:body.expectedBlocks}]}}});
   if(!body.confirm&&['finish','restore','charge','refuel','oxygen','pilot','jump','cleanup'].includes(body.action))
    return r.fulfill({json:{ok:true,ticket:'3'.repeat(32),panel:{total:2,members:[{name:'Флот',count:2}]}}});
   if(body.action==='transfer'&&!body.confirm)return r.fulfill({json:{ok:true,ticket:'2'.repeat(32),
    panel:{name:'Лёд',before:7,target:0,to:'Отсек 2',amount:body.amount}}});
   if(body.confirm){changes.push(body);return r.fulfill({json:{ok:true,message:'Готово'}})}
   return r.fulfill({json:{ok:true,ticket:'1'.repeat(32),panel:panels[body.action]}})
  }
  if(u.pathname==='/api/mode'){
   if(+u.searchParams.get('revision')!==data.mode.revision||r.request().method()!=='POST')return r.fulfill({status:403});
   data.mode.admin=u.searchParams.get('admin')==='1';data.mode.revision++;
   data.limits.scanMeters=data.mode.admin?25000:1000;
   return r.fulfill({status:204})
  }
  if(u.pathname==='/api/journal'){
   const draft=r.request().postDataJSON();
   if(draft.version!==data.journal.version)return r.fulfill({status:409});
   data.journal={...draft,version:draft.version+1};return r.fulfill({status:204})
  }
  if(u.pathname==='/api/world'){
   tabIds.add(u.searchParams.get('view'));return r.fulfill({json:{...data,time:Date.now()}})
  }
  if(!['/','/style.css','/words.js','/locale.js','/desk.js','/veins.js','/map.js','/journal.js','/fleet.js','/admin.js','/economy.js','/frontier.js','/operations.js','/layout.js','/aerial.js','/expedition.js'].includes(u.pathname))return r.abort();
  return r.fulfill({path:path.join(__dirname,'../src/web',u.pathname==='/'?'index.html':u.pathname.slice(1))})
 });
 await page.goto('http://127.0.0.1:18743/');
 await page.waitForSelector('#scanner:not([hidden])');
 await page.click('#ranges summary');
 assert.equal(await page.locator('#scanKm').getAttribute('max'),'1');
 page.once('dialog',d=>d.dismiss());await page.click('#changeMode');
 assert.equal(data.mode.admin,false);
 page.once('dialog',d=>d.accept());await page.click('#changeMode');
 await page.waitForFunction(()=>document.querySelector('#scanKm').value==='25');
 await page.click('#changeMode');
 await page.waitForFunction(()=>document.querySelector('#scanKm').value==='1');
 assert.equal(data.mode.admin,false);
 await page.click('#ranges summary');
 await page.evaluate(()=>{
  clearTimeout(timer);poll=()=>{};
  select(bodies[1],true)
 });
 assert.equal(await page.locator('#scanner small').textContent(),'Оценка объёма');
 assert.deepEqual(await page.locator('.siteDepth').allTextContents(),['Глубина ≈ 12,5 м · шаг до 2 м','Глубина —']);
 await page.evaluate(()=>{bodies[1].stale=true;showInfo()});
 assert.deepEqual(await page.locator('.siteDepth').allTextContents(),['Глубина —','Глубина —']);
 await page.evaluate(()=>{bodies[1].stale=false;showInfo()});
 assert.match(await page.locator('#details').innerText(),/Сигнал · без объёма/);
 assert.deepEqual(await page.evaluate(()=>{
   const old=scale,results=[];
   const samples=Array.from({length:360},(_,i)=>({x:20,y:20,z:0,k:.001,b:{kind:'asteroid',id:i+400,x:center[0]+i,y:center[1],z:center[2]}}));
   for(const v of [.02,.012,.006]){
    scale=v;results.push([rulerStep(),compactHits(samples).length])
   }
   scale=old;return results
 }),[[5000,360],[10000,1],[20000,1]]);
 await page.evaluate(()=>{
  const snapshot={...data,mode:{...data.mode,admin:true},gpsReady:true,sessionKey:'scan-test',bodies:bodies.map(b=>b.id===4?{...b,gps:'rock',ore:{time:Date.now()}}:b),
    detail:{...data.detail,rescanBlocked:'Повтор через 45 с'}};
  apply(snapshot);select(bodies.find(b=>b.id===4))
 });
 assert.equal(await page.locator('.rescan').isDisabled(),true);
 await page.evaluate(()=>{data.detail.rescanBlocked='';showInfo()});
 await page.click('.rescan');
 await page.waitForFunction(()=>rescans.size===0);
 assert.deepEqual(rescans,[{id:4,sessionKey:'scan-test',worldKey:'test',revision:data.mode.revision}]);
 await page.evaluate(()=>{data.mode.admin=false;showInfo()});
 assert.equal(await page.locator('.rescan').count(),0);
 await page.evaluate(()=>{delete bodies[1].ore;showInfo()});
 assert.deepEqual(await page.evaluate(()=>{
  const base={worldKey:data.worldKey,sessionKey:data.sessionKey,mode:data.mode};
  unpack({...base,changes:{cursor:'a',removed:[]},bodies:[{id:1},{id:2}]});
  const next=unpack({...base,changes:{cursor:'b',since:'a',removed:[1]},bodies:[{id:2,x:3},{id:5}]});
  let reset=false;
  try{unpack({...base,changes:{cursor:'c',since:'bad',removed:[]},bodies:[]})}catch{reset=!cursor}
  return [next.bodies,reset]
 }),[[{id:2,x:3},{id:5}],true]);
 console.log('Manual scan, cooldown, 10 km threshold and differential updates OK');
 assert.deepEqual(await page.evaluate(()=>{
  const a=bodies[1],test={...a,preview:null,ore:{volume:5,materials:[{name:'Fe',value:100}],detected:['Fe','U']}};
  const group=groupOre([a,test]);$('#ore').value='ore:U';
  return [oreMatches(a),oreMatches(test),group.known,group.volume,group.rows.find(x=>x.name==='U').hits,
    discoveries({preview:[]}),discoveries({ore:{materials:[]}})]
 }),[true,true,1,5,2,null,[]]);
 await page.click('.oreToggle');
 await page.click('.localHeat');
 await page.click('.byDepth');
 assert.deepEqual(await page.evaluate(()=>siteList([...data.detail.sites].reverse()).map(s=>s.name)),['Fe','U']);
 assert.equal(await page.evaluate(()=>siteHeat),true);
 for(const mode of ['XY','XZ','YZ','3D']){
  await page.click('[data-mode="'+mode+'"]');
  assert.equal(await page.evaluate(()=>{paint();return sitePins.length}),2);
 }
 if(process.argv[2])await page.screenshot({path:process.argv[2]});
 await page.click('.oreFilters button:text-is("U")');
 await page.waitForFunction(()=>sitePins.length===1);
 const pin=await page.evaluate(()=>{const r=canvas.getBoundingClientRect();return [sitePins[0].x+r.left,sitePins[0].y+r.top]});
 await page.mouse.click(...pin);
 await page.click('.siteRow.on button:text-is("GPS")',{timeout:3000});
 await page.waitForFunction(()=>!gpsPending&&$('#notice').textContent.includes('проверила GPS'));
 assert.deepEqual(gpsRequests[0],{action:'copy',site:'uranium',id:4,sessionKey:'scan-test',worldKey:'test'});
 await page.click('.siteRow.on .siteMarker');
 await page.waitForFunction(()=>!gpsPending&&$('#notice').textContent.includes('уже есть'));
 assert.equal(gpsRequests[1].action,'add');assert.equal(gpsRequests[1].site,'uranium');
 await page.click('#gps');await page.waitForFunction(()=>!gpsPending);
 assert.deepEqual(gpsRequests[2],{action:'copy',id:4,sessionKey:'scan-test',worldKey:'test'});
 await page.click('#makeGps');await page.waitForFunction(()=>!gpsPending&&!!awaitingGps);
 assert.deepEqual(gpsRequests[3],{action:'add',id:4,sessionKey:'scan-test',worldKey:'test'});
 await page.evaluate(()=>apply({...data,bodies:[...bodies,{...bodies[1],kind:'gps',id:700,hidden:false}]}));
 await page.waitForFunction(()=>!awaitingGps&&$('#notice').textContent.includes('добавлен в игру'));
 console.log('GPS: native copy, site, personal marker, duplicate rejection and replicated confirmation OK');
 await page.click('.oreToggle');
 assert.equal(await page.evaluate(()=>geology),0);
 assert.equal(await page.evaluate(()=>siteTint('Copper')!==siteTint('Cobalt')&&siteTint('Медь')===siteTint('Copper')),true);
 await page.click('.recordAction');
 await page.fill('.tagForm input[placeholder]','Богатая жила');
 await page.fill('#book textarea','Повторить замер после добычи');
 await page.click('#book .primary.full');
 await page.waitForSelector('.record .chip');
 assert.equal(Object.values(data.journal.entries)[0].tags.length,1);
 data.bodies.push({...rock,id:7,x:560,name:'Астероид 7',preview:[],stale:true,edited:Date.now()});
 await page.reload();
 await page.waitForFunction(()=>data.journal?.version===1);
 await page.evaluate(()=>{clearTimeout(timer);poll=()=>{};$('#grouping').checked=true;controls();select(visible.find(x=>x.members),true)});
 await page.click('.recordAction');
 assert(await page.locator('.assignTags input').evaluate(n=>n.indeterminate));
 await page.fill('.tagForm input[placeholder]','Проверить');
 await page.click('#book .primary.full');
 await page.waitForFunction(()=>$('#book').open===false);
 const entries=Object.values(data.journal.entries);
 assert.equal(entries.length,2);
 assert.equal(entries[0].tags.length,2);assert.equal(entries[1].tags.length,1);
 assert.match(entries[0].note,/добычи/);
 await page.click('#openLog');
 await page.selectOption('.logTools select','notes');
 assert.equal(await page.locator('.event').count(),2);
 await page.fill('#book input[type=search]','добычи');
 await page.click('.event');
 assert.equal(await page.evaluate(()=>selected),4);
 await page.click('#tune');
 await page.selectOption('#tagFilter',{label:'Богатая жила'});
 assert.equal(await page.evaluate(()=>visible.length),1);
 await page.selectOption('#tagFilter','all');
 await page.selectOption('#stageFilter','dirty');
 assert.deepEqual(await page.evaluate(()=>visible.map(b=>b.id)),[7]);
 await page.click('#reset');
 await page.click('#openLog');
 await page.click('.logTools button');
 await page.locator('.tagEdit button').first().click();
 await page.fill('.tagForm input[placeholder]','Рудник');
 await page.click('#book .primary.full');
 await page.waitForSelector('.event .chip:text-is("Рудник")',{timeout:3000});
 assert(await page.evaluate(()=>[...document.querySelectorAll('.event')].every(b=>b.scrollHeight<=b.clientHeight+1)));
 assert.equal((await page.locator('.event .chip').allTextContents()).includes('Рудник'),true);
 assert(tabIds.size>=2&&!tabIds.has(null));
 if(process.argv[3])await page.screenshot({path:process.argv[3]});
 console.log('Journal: create, edit, group merge, filter, note search and restore OK');
 await page.click('#book .close');
 const ships=[
  {id:27,name:'Бур',kind:'ship',x:500000,y:0,z:0,radius:8},
  {id:45,name:'Бур',kind:'ship',x:24,y:0,z:0,radius:8},
  {id:57,name:'Дозор',kind:'ship',relation:'own',x:240,y:0,z:0,radius:8,key:'grid:Дозор'}
 ];
 const labels=await page.evaluate(s=>{
  $('#grouping').checked=false;
  apply({...data,bodies:[player,...s],scan:null,detail:null});
  select(s[1],true);scale=3;
  const drawn=[],fill=c.fillText;
  c.fillText=function(t,...args){drawn.push(t);fill.call(this,t,...args)};
  paint();c.fillText=fill;
  return drawn
 },ships);
 assert(labels.includes('Бур · 24 м'),labels.join(' / '));
 assert.deepEqual(await page.locator('.namesakes small').allTextContents(),['24 м','500 км']);
 assert.equal(await page.locator('.recordAction').count(),0);
 await page.locator('.namesakes .row').last().click();
 assert.deepEqual(await page.evaluate(()=>[selected,follow,center[0]]),[27,27,500000]);
 await page.click('#openLog');
 await page.selectOption('.logTools select','ships');
 await page.fill('#book input[type=search]','бур');
 assert.deepEqual(await page.locator('.event b').allTextContents(),['Бур · 24 м','Бур · 500 км']);
 await page.evaluate(()=>apply({...data,bodies:data.bodies.map(b=>b.kind==='player'?{...b,x:499970}:b)}));
 assert.equal(await page.locator('.event b').first().textContent(),'Бур · 30 м');
 assert.equal(await page.locator('.event small').first().textContent(),'№27');
 await page.locator('.event').last().click();
 assert.equal(await page.evaluate(()=>selected),45);
 await page.evaluate(()=>{apply({...data,bodies:data.bodies.map(b=>b.kind==='player'?{...b,x:0}:b)});select(bodies.find(b=>b.id===57),true)});
 await page.click('.recordAction');
 await page.fill('#book textarea','База');
 assert.equal(await page.textContent('#bookTitle'),'Дозор · 240 м');
 await page.evaluate(()=>apply({...data,bodies:data.bodies.map(b=>b.id===57?{...b,x:1500}:b)}));
 assert.equal(await page.textContent('#bookTitle'),'Дозор · 1,5 км');
 await page.click('#book .primary.full');
 await page.waitForFunction(()=>!$('#book').open);
 assert.equal(data.journal.entries['grid:Дозор'].name,'Дозор');
 assert.equal(data.journal.entries['grid:Дозор'].note,'База');
 await page.click('#openLog');
 await page.selectOption('.logTools select','notes');
 await page.fill('#book input[type=search]','Дозор');
 assert.equal(await page.textContent('.event b'),'Дозор · 1,5 км');
 await page.evaluate(()=>apply({...data,bodies:data.bodies.filter(b=>b.kind!=='player')}));
 assert.equal(await page.textContent('.event b'),'Дозор');
 await page.evaluate(()=>apply({...data,bodies:data.bodies.map(b=>b.id===57?{...b,piloted:true}:b)}));
 assert.equal(await page.textContent('.event b'),'Вы · Дозор');
 console.log('Ships: map labels, namesakes, live distance order, journal and pilot OK');
 await page.click('#book .close');
 const sample={...require('./demo.json').details[4].systems,weapons:2,working:1,loaded:22,
  reachable:[{name:'Кассеты',value:8}],mass:10000,energy:{value:80,capacity:100,flow:-50,count:2}};
 await page.evaluate(s=>{
  window.shipSample=(seconds,charge,extra={})=>{
   const systems={...s,energy:{...s.energy,value:charge},time:window.startSample+seconds*1000,...extra};
   apply({...data,sessionKey:'flight',detail:{id:57,systems},fleet:{57:systems}})
  };
  window.startSample=Date.now()-16000;shipSample(0,80);select(bodies.find(b=>b.id===57))
 },sample);
 assert.equal(await page.locator('.forces span').count(),28);
 assert.match(await page.textContent('#details'),/Кассеты8 шт/);
 assert.match(await page.textContent('#details'),/19,88 g/);
 await page.evaluate(()=>shipSample(.1,80,{physical:{count:2,mass:15000,anchored:false,outsideTerminal:['Bullfrog'],terminalOnly:0}}));
 assert.match(await page.textContent('#details'),/В физической связке2Масса связки15 т/);
 assert.match(await page.textContent('#details'),/Вне сети терминала · 1Bullfrog/);
 assert.doesNotMatch(await page.textContent('#details'),/Предел вверх/);
 await page.evaluate(()=>shipSample(.2,80,{physical:{count:2,anchored:true}}));
 assert.match(await page.textContent('#details'),/Есть статическое крепление/);
 assert.doesNotMatch(await page.textContent('#details'),/Предел вверх/);
 await page.evaluate(()=>shipSample(.3,80,{physical:null}));
 assert.match(await page.textContent('#details'),/Физическая связкаНет данных/);
 assert.doesNotMatch(await page.textContent('#details'),/Предел вверх/);
 await page.evaluate(()=>shipSample(.4,80,{physical:{count:1,anchored:false}}));
 assert.match(await page.textContent('#details'),/19,88 g/);
 await page.evaluate(()=>shipSample(.5,80));
 await page.click('.watchBtn');
 assert.equal(await page.evaluate(()=>fleet.query()),'&watch=57');
 await page.evaluate(()=>{
  for(const [sec,charge,value] of [[1,75,620],[7,74,610],[13,73,600]])
   shipSample(sec,charge,{oxygen:{value,capacity:1000,count:1,flow:-1.67}})
 });
 assert.match(await page.textContent('#details'),/До разряда7 мин/);
 assert.match(await page.textContent('#details'),/Кислород × 160 %.*Поток O₂-1,67 л\/сДо опустошения6 мин/);
 await page.click('#openFleet');
 assert.match(await page.textContent('.alertRow'),/Автономность/);
 await page.click('[data-tab=ships]');
 assert.equal(await page.locator('.fleetShip').count(),1);
 await page.evaluate(()=>shipSample(13.1,99.6,{
  energy:{value:29666.6667,capacity:29666.6667,count:8,flow:0},
  energySources:[{name:'Battery',value:7},{name:'Subspace Generator',value:1}],
  hydrogen:{value:47801.201742,capacity:48000,flow:0,count:6},
  oxygen:{value:750,capacity:2000,flow:1.25,count:2},producedO2:2.5,
  ammo:[
    {name:'Rocket',item:'A',loaded:4,onBoard:214,local:0,external:40,available:40,unreachable:214,
     paths:[{container:'A',amount:50,reason:'Контейнер вне сети'},{container:'B',amount:164,reason:'Фильтр маршрута блокирует предмет'}]},
    {name:'Gatling Ammo Box',item:'B',loaded:18,onBoard:99,local:99,external:0,available:99,unreachable:0}
  ]
 }));
 assert.equal(await page.locator('.readings b').nth(1).textContent(),'99,6 %');
 assert.match(await page.textContent('#details'),/Водород × 699,6 %/);
 const gases=await page.textContent('#details');
 assert.match(gases,/Водород × 6.*Кислород × 237,5 %750\s*\/\s*2\s*000 лПоток O₂\+1,25 л\/с.*Выработка O₂2,5 л\/с/);
 assert.equal(await page.locator('#details .reading').filter({hasText:'Кислород'}).locator('progress').evaluate(p=>p.value),37.5);
 assert.match(gases,/Поток O₂\+1,25 л\/сДо опустошения—/);
 assert.match(await page.textContent('#details'),/Накопители × 8100 %/);
 assert.match(await page.textContent('#details'),/Battery× 7Subspace Generator× 1/);
 assert.equal(await page.locator('.ammoType').count(),2);
 assert.match(await page.locator('.ammoType').first().textContent(),/RocketЗаряжено4 ед.*В запасе на борту214 шт.*Доступно орудиям40 шт.*Из других конструкций40 шт/);
 assert.match(await page.textContent('.blockedAmmo'),/214 шт/);
 assert.match(await page.textContent('.ammoType'),/50 шт.*Контейнер вне сети.*164 шт.*Фильтр маршрута/);
 assert.match(await page.locator('.ammoType').last().textContent(),/Gatling Ammo BoxЗаряжено18 ед.*Доступно орудиям99 шт/);
 await page.evaluate(()=>shipSample(13.2,99.99,{hydrogen:{value:1,capacity:5000,flow:0,count:1}}));
 assert.match(await page.textContent('#details'),/Кислород—/);
 assert.doesNotMatch(await page.textContent('#details'),/Поток O₂|Выработка O₂/);
 assert.equal(await page.locator('.readings b').first().textContent(),'>99,9 %');
 assert.equal(await page.locator('.readings b').nth(1).textContent(),'<0,1 %');
 console.log('Fleet UI: oxygen tanks, flow, production, endurance, absent data, percentage consistency, ammo paths OK');
 await page.click('[data-tab=rules]');
 await page.fill('input[name=energy1]','35');
 await page.click('#fleetRules button');
 assert.match(await page.textContent('#ruleError'),/критический/);
 await page.fill('input[name=energy1]','10');
 await page.fill('input[name=minutes0]','0');await page.fill('input[name=minutes1]','0');
 await page.click('#fleetRules button');
 await page.click('[data-tab=log]');
 assert.equal(await page.locator('.alertRow .critical').count(),1);
 assert.match(await page.textContent('.alertRow .critical'),/Водород · <0,1 %/);
 await page.evaluate(()=>{shipSample(14,24);shipSample(15,26);shipSample(16,24)});
 assert.equal(await page.locator('.alertRow').count(),3);
 await page.evaluate(()=>{shipSample(17,9);shipSample(18,9);shipSample(19,40);shipSample(20,24)});
 assert.equal(await page.locator('.alertRow').count(),5);
 assert.equal(await page.locator('.alertRow .critical').count(),2);
 await page.evaluate(()=>{shipSample(21,50,{linked:2,physical:{count:2}});shipSample(22,50,{blocks:480,damaged:5,physical:{count:1}})});
 assert.equal(await page.locator('.alertRow').count(),8);
 assert.match(await page.textContent('#fleetList'),/в физической связке стало меньше/);
 await page.evaluate(()=>{shipSample(22.1,50,{blocks:480,damaged:5,physical:{count:2}});shipSample(22.2,50,{blocks:480,damaged:5,physical:{count:1}})});
 assert.equal(await page.locator('.alertRow').count(),9);
 await page.evaluate(()=>{shipSample(23,0,{partial:true});apply({...data,bodies:[],fleet:null,detail:null})});
 assert.equal(await page.locator('.alertRow').count(),9);
 await page.click('[data-tab=ships]');
 assert.match(await page.textContent('#fleetList'),/Вне наблюдения/);
 await page.evaluate(()=>apply({...data,worldKey:'other',sessionKey:'new'}));
 assert.equal(await page.evaluate(()=>fleet.query()),'');
 await page.click('#openFleet');await page.click('[data-tab=log]');
 assert.equal(await page.locator('.alertRow').count(),0);
 console.log('Fleet: thrust, ammunition, endurance, thresholds, hysteresis, missing data and world switch OK');
 await page.click('#fleet .close');
 await page.evaluate(()=>{
  apply({...data,worldKey:'test',sessionKey:'adminTest',mode:{allowed:true,admin:false,revision:10},
   bodies:[{id:57,name:'Дозор',x:0,y:0,z:0,kind:'ship',radius:12,blocks:100}]});
  select(bodies[0])
 });
 assert.equal(await page.locator('.adminButtons').count(),0);
 await page.evaluate(()=>apply({...data,mode:{allowed:true,admin:true,revision:11}}));
 async function openAdmin(action){
  await page.click('.adminButtons [data-action='+action+']');
  await page.waitForSelector('#adminApply:enabled')
 }
 async function sendAdmin(){
  page.once('dialog',d=>d.accept());await page.click('#adminApply');
  await page.waitForFunction(()=>$('#adminResult').textContent==='Готово');
  await page.click('#admin .close')
 }
 await openAdmin('stop');
 assert.match(await page.textContent('#adminPanel'),/Bullfrog/);
 page.once('dialog',d=>d.dismiss());await page.click('#adminApply');assert.equal(changes.length,0);
 await sendAdmin();
 await openAdmin('owner');await page.selectOption('#adminOwner','9007199254740993');await sendAdmin();
 await openAdmin('cargo');await page.selectOption('#adminBox','1');
 assert.equal(await page.inputValue('#adminAmount'),'80');
 await page.fill('#adminAmount','12.125');await sendAdmin();
 assert.deepEqual(changes.map(c=>c.action),['stop','owner','cargo']);
 assert.equal(changes[1].owner,'9007199254740993');
 assert.equal(changes[2].container,1);assert.equal(changes[2].amount,12.125);assert.equal(changes[2].item,guid);
 assert(changes.every(c=>c.ticket.length===32&&c.id===57&&c.sessionKey==='adminTest'&&c.worldKey==='test'&&c.revision===11));
 await openAdmin('cargo');
 await page.evaluate(()=>apply({...data,mode:{admin:false,allowed:true,revision:12}}));
 assert.equal(await page.locator('#admin[open], .adminButtons').count(),0);
 console.log('Admin: mode, preview, cancellation, stop, owner ID, quantity and revocation OK');
 // Expedition tests use only browser snapshots. No timeouts or clock-dependent motion.
 await page.evaluate(()=>{
  const rock=(id,x,v,percent)=>({id,kind:'asteroid',name:'Руда '+id,x,y:0,z:0,radius:16,
   ore:{volume:v,materials:[{name:'Fe',value:percent},{name:'Ni',value:100-percent}]}});
  const time=Date.now()-3000;
  window.trip=(step,x,gx,worldKey='nav',sessionKey='flight')=>apply({time:time+1000*step,worldKey,sessionKey,world:'Survey',
   status:'OK',bodies:[{id:1,name:'Вы',kind:'player',x,y:0,z:0,radius:1},
    {id:2,name:'Цель',kind:'ship',x:gx,y:0,z:0,radius:8},rock(3,500,200,20),rock(4,900,400,50),
    {...rock(5,1200,500,99),stale:true},{...rock(6,1300,100,100),ore:null,preview:['Fe']}],
    detail:{id:3,sites:[{name:'Fe',x:501,y:3,z:2,dx:2,dy:3,dz:4}]}});
  $('#reset').click();trip(0,0,1000);select(bodies[2]);fit()
 });
 await page.click('#openTools');await page.check('#heatOn');await page.selectOption('#mineral','Fe');
 assert.match(await page.innerText('#totals'),/240 м³/);
 assert.match(await page.innerText('#totals'),/без оценки · 1/);
 assert.match(await page.innerText('#prospects .waypoint:first-child'),/Руда 4/);
 await page.selectOption('#metric','signals');
 assert.match(await page.innerText('#totals'),/Астероидов · 3/);
 await page.evaluate(()=>{$('#query').value='Руда 3';filter()});
 assert.match(await page.innerText('#totals'),/Астероидов · 1/);
 await page.evaluate(()=>{$('#query').value='';filter()});
 await page.click('.siteRoute');
 assert.match(await page.innerText('#legs'),/Руда 3 · Fe/);
 await page.click('#erase');
 await page.click('#addMeasure');await page.click('#fromMe');
 assert.match(await page.innerText('#reading'),/ΔX -500/);
 await page.click('#erase');
 await page.click('[data-mode="XY"]');await page.click('#capture');
 await page.evaluate(()=>{center=[0,0,0];follow=0;scale=1;draw()});
 await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>resolve())));
 const [mx,my]=await page.evaluate(()=>[ox,oy+canvas.getBoundingClientRect().top]);
 await page.mouse.click(mx+50,my+50);await page.mouse.click(mx+80,my+90);
 assert.match(await page.innerText('#reading'),/Напрямую · 50 м/);
 await page.keyboard.press('Escape');assert.equal(await page.isVisible('#stopCapture'),false);
 await page.evaluate(()=>{select(bodies[1]);$('#addRoute').click();trip(1,100,1010)});
 assert.match(await page.innerText('#plan'),/910 м/);
 assert.match(await page.innerText('#pursuit'),/Сближение · 90 м\/с/);
 assert.match(await page.innerText('#pursuit'),/Перехват .*11 с/);
 await page.evaluate(()=>{ $('#predictOn').checked=true;paint() });
 await page.fill('#cruise','5');
 assert.match(await page.innerText('#pursuit'),/невозможен/);
 await page.click('[data-tool="track"]');await page.check('#trailOn');await page.check('#predictOn');
 await page.evaluate(()=>{trip(1,100,1010);trip(2,200,1020)});
 assert.match(await page.innerText('#tracks'),/Путь · 200 м/);
 assert.match(await page.innerText('#tracks'),/По курсу · 3 км/);
 await page.evaluate(()=>trip(3,10000000,1030));
 assert.match(await page.innerText('#tracks'),/Вы · нет замера\s+Путь · 200 м/);
 await page.click('[data-tool="route"]');
 await page.evaluate(()=>trip(4,0,42,'elsewhere'));
 assert.equal(await page.locator('#legs .waypoint').count(),0);
 await page.evaluate(()=>trip(5,0,42,'nav','second'));
 assert.match(await page.innerText('#legs'),/последняя позиция/);
 assert.match(await page.innerText('#plan'),/1,03 км/);
 await page.evaluate(()=>{select(bodies[2]);$('#addRoute').click()});
 await page.click('#nearest');
 assert.match(await page.innerText('#legs .waypoint:first-child'),/Руда 3/);
 await page.click('#advance');assert.equal(await page.locator('#legs .waypoint').count(),1);
 await page.click('#frame');await page.click('#undoPoint');
 assert.equal(await page.locator('#legs .waypoint').count(),0);
 await page.evaluate(()=>{
  apply({...data,time:Date.now(),bodies:[{...bodies[1],piloted:true,velocity:{x:0,y:3,z:-4}},bodies[2]]});
  select(bodies[1]);$('#addRoute').click()
 });
 assert.match(await page.innerText('#pursuit'),/Ваша скорость · 5 м\/с/);
 assert.match(await page.innerText('#pursuit'),/Нет сближения/);
 console.log('Expedition: heat weights, filter, deposits, ruler, moving target, ETA, jump, reorder and session isolation OK');
 assert.equal(await page.inputValue('#renderKm'),'500');
 const clip=await page.evaluate(()=>{
  $('#grouping').checked=false;
  const rock=(id,x,y,z,volume)=>({id,name:'Rock '+id,kind:'asteroid',x,y,z,radius:8,ore:{volume,materials:[{name:'Fe',value:100}]}});
  apply({time:Date.now(),worldKey:'depth',sessionKey:'d',world:'Depth',bodies:[
   {id:1,name:'Me',kind:'player',x:0,y:0,z:0,radius:0},
   rock(2,300000,400000,0,10),rock(3,300000,400000,1,10000),
   rock(4,1000,1000,0,10),{id:5,name:'Planet',kind:'planet',x:900,y:1000,z:0,radius:4600}
  ]});
  $('#toolsMini').click();$('[data-tool=heat]').click();$('#heatOn').checked=true;$('#metric').value='volume';filter();
  return [visible.map(b=>b.id).sort(),bodies.length,$('#totals').textContent]
 });
 assert.deepEqual(clip.slice(0,2),[[1,2,4,5],5]);
 assert.match(clip[2],/Объём · ≈ 20 м³/);
 await page.fill('#heatKm','0');await page.press('#heatKm','Enter');
 assert.equal(await page.inputValue('#renderKm'),'0');
 assert.equal(await page.evaluate(()=>visible.length),5);
 assert.equal(await page.evaluate(()=>JSON.parse(localStorage.getItem('orbita.1.1')).renderKm),0);
 const layers=await page.evaluate(()=>{
  $('#trailOn').checked=$('#predictOn').checked=false;
  mode='XY';center=[0,0,0];scale=.05;follow=0;
  expedition.append({name:'A',x:-1300,y:-800,z:0},'measure',false);
  expedition.append({name:'B',x:3200,y:-800,z:0},'measure',false);
  const texts=[],original=c.fillText;
  c.fillText=function(t,...args){texts.push(t);original.call(this,t,...args)};
  paint();c.fillText=original;
  const pixel=(dx,dy)=>Array.from(c.getImageData(Math.floor(ox+dx),Math.floor(oy+dy),1,1).data);
  const line=pixel(60,40),hot=pixel(50,-85),picked=pick(ox+45,oy-50)?.id;
  $('#heatOn').checked=false;paint();const cold=pixel(50,-85);
  return {line,hot,cold,picked,texts}
 });
 assert.equal(layers.picked,4);
 assert(layers.texts.includes('Rock 4'));
 assert(layers.line[0]>225&&layers.line[1]>180&&layers.line[2]<160,JSON.stringify(layers));
 assert.notDeepEqual(layers.hot,layers.cold);
 const projected=await page.evaluate(()=>{
  mode='3D';yaw=pitch=0;scale=.02;basis=axes();
  const far=Array.from({length:3000},(_,i)=>({id:i+10,kind:'asteroid',radius:10,x:i%100,y:0,z:-1000000-i}));
  const front=[{id:6,kind:'asteroid',radius:5,x:0,y:0,z:0},{id:7,kind:'ship',radius:5,x:2,y:0,z:-100}];
  const input=[...front,...far].map(b=>({...project(pos(b)),b,r:6}));
  const out=compactHits(input);
  const alpha=rich=>{
   c.clearRect(0,0,width,height);
   const items=[{b:front[0],weight:1}];
   if(rich)items.push({b:{x:15000,y:0,z:0},weight:1e9});
   expedition.densityMap(items,1);
   return Array.from(c.getImageData(Math.round(ox),Math.round(oy),1,1).data)
  };
  const weak=alpha(false),bright=alpha(true);
  const group=out.find(h=>h.b.items);if(group)openCluster(group.b);
  return {ids:out.map(h=>h.b.id).slice(0,2),total:out.reduce((n,h)=>n+(h.b.count||1),0),
    num:out.length,weak,bright,zoom:scale}
 });
 assert.deepEqual(projected.ids,[6,7]);assert.equal(projected.total,3002);
 assert(projected.num<10&&projected.zoom>.02);
 assert.deepEqual(projected.weak,projected.bright);assert(projected.weak[3]>100);
 console.log('Depth: 500 km sphere, heat and catalogue, foreground, 3000 distant rocks, selection, labels and ruler over planet OK');
 const focus=await page.evaluate(()=>{
  // Two dense layers on the same sightline. The camera is far from the player.
  const a=Array.from({length:360},(_,i)=>({id:100+i,kind:'asteroid',x:0,y:0,z:-1600000-i}));
  const pair=[{id:9,kind:'asteroid',x:0,y:0,z:-1650000},{id:10,kind:'asteroid',x:0,y:0,z:-1650001},
   {id:11,kind:'asteroid',x:0,y:0,z:-1650002}];
  const results=[];
  mode='3D';yaw=pitch=0;basis=axes();
  for(const z of [-1600000,-1600002,0]){
   center=[0,0,z];
   for(const k of [.018,.096]){
    scale=k;
    const out=compactHits([...a,...pair].map(b=>({...project(pos(b)),b,r:6})));
    const cell=out.find(h=>h.b.items);
    results.push([rulerStep(),out.filter(h=>!h.b.items).length,cell?.b.count||0])
   }
  }
  return results
 });
 assert.deepEqual(focus,[[5000,361,2],[1000,361,2],[5000,363,0],[1000,363,0],[5000,0,363],[1000,0,363]]);
 const landmarks=await page.evaluate(()=>{
  applyRange(1);
  const far=(id,kind,relation)=>({id,name:'Test '+id,kind,relation,x:2000000,y:id,z:0,radius:10});
  apply({world:'Test',worldKey:'orientation',sessionKey:'view',time:Date.now(),bodies:[
   {id:1,kind:'player',name:'Me',x:0,y:0,z:0,radius:0},
   far(2,'planet'),far(3,'planet'),far(4,'ship','own'),far(5,'building','own'),far(6,'grid','own'),
   far(7,'ship','ally'),far(8,'building','hostile'),far(9,'asteroid')
  ]});
  fit();paint();
  const shown=hits.map(h=>h.b.id).sort();
  select(bodies[4],true);
  const choice=selected;
  $('#scope').value='asteroid';filter();
  return [shown,choice,visible.length]
 });
 assert.deepEqual(landmarks,[[1,2,3,4,5,6],5,0]);
 console.log('Camera focus: 50 km boundary, pan, dense foreground, distant landmarks and explicit filters OK');
 await page.evaluate(()=>{
  $('#reset').click();applyRange(0);
  const a={id:18,name:'Астероид 18',kind:'asteroid',x:50000000000,y:0,z:0,radius:20,source:'archive',lastSeen:1234567890000};
  apply({world:'Test',worldKey:'archive',sessionKey:'single',time:Date.now(),mode:{admin:false,revision:1},bodies:[
   {id:1,kind:'player',name:'Me',x:0,y:0,z:0,radius:0},a,{...a,id:19,name:'Астероид 19',source:'server',lastSeen:null,x:1}
  ]});
  select(bodies[2])
 });
 assert.equal(await page.locator('.forgetRock').count(),0);
 await page.evaluate(()=>select(bodies[1]));
 page.once('dialog',d=>d.dismiss());await page.click('.forgetRock');
 assert.equal(removals.length,0);
 page.once('dialog',d=>d.accept());await page.click('.forgetRock');
 await page.waitForFunction(()=>forgetting===null&&$('#notice').textContent.includes('изменилась'));
 assert.equal(await page.evaluate(()=>selected),18);
 page.once('dialog',d=>d.accept());await page.click('.forgetRock');
 await page.waitForFunction(()=>forgetting===null&&$('#info').hidden);
 assert.equal(removals.length,2);
 assert.deepEqual(removals[1],{id:18,worldKey:'archive',sessionKey:'single',lastSeen:1234567890000});
 assert.match(await page.innerText('#notice'),/Астероид 18 удалён из архива/);
 console.log('Archive card: historical only, cancel, stale conflict, confirmed single removal in normal mode OK');
 await page.evaluate(()=>apply({...data,mode:{allowed:true,admin:false,revision:11},bodies:[bodies[0],...[2,3,4].map(id=>
  ({id,kind:'ship',relation:'own',name:'Скат',x:id*10,y:0,z:0,radius:10}))]}));
 page.setDefaultTimeout(4000);
 if(await page.isVisible('#toCatalog'))await page.click('#toCatalog');
 if(await page.isVisible('#show'))await page.click('#show');
 await page.click('#openEconomy');
 await page.waitForSelector('#ecoBody .ecoLink');
 assert.equal(await page.innerText('#ecoBody tr:nth-child(1) td:nth-child(2)'),'12');
 await page.click('#ecoBody .ecoLink');
 assert.equal(await page.locator('#ecoBody tbody tr').count(),2);
 assert.equal(await page.locator('.ecoMove').count(),0);
 await page.fill('#ecoFind','отсек 1');
 assert.equal(await page.locator('#ecoBody tbody tr').count(),1);
 await page.click('[data-page=build]');
 await page.waitForSelector('#ecoPlan option[value=ship]',{state:'attached'});
 await page.selectOption('#ecoPlan','ship');await page.waitForSelector('#ecoBody td');
 await page.fill('#ecoCopies','2');
 assert.equal(await page.innerText('#ecoBody td:last-child'),'8');
 assert.match(await page.innerText('#ecoBody'),/без рецепта 2/);
 await page.click('[data-page=flow]');
 assert.equal(await page.innerText('#ecoBody td:last-child'),'+7');
 await page.evaluate(()=>apply({...data,mode:{allowed:true,admin:true,revision:12}}));
 await page.click('[data-page=bins]');await page.locator('.ecoMove').first().click();
 await page.selectOption('#ecoDest','2'.repeat(32));await page.fill('#ecoAmount','2.5');
 const before=changes.length;await page.click('#ecoSubmit');
 await page.waitForFunction(()=>$('#ecoSubmit')?.textContent==='Подтвердить перенос');
 assert.equal(changes.length,before);
 await page.click('#ecoSubmit');await page.waitForSelector('#ecoBody .ecoMove');
 assert.equal(changes.at(-1).toId,4);assert.equal(changes.at(-1).amount,2.5);
 assert.equal(changes.at(-1).ticket,'2'.repeat(32));
 await page.setViewportSize({width:390,height:780});
 assert.ok(await page.evaluate(()=>$('#economy').scrollWidth<=$('#economy').clientWidth));
 await page.locator('#ecoBody .ecoLink').first().click();
 assert.equal(await page.evaluate(()=>selected),2);
 console.log('Economy: warehouse, search, blueprint shortage, flows, preview and transfer, mobile and map links OK');
 await page.setViewportSize({width:1440,height:900});
 await page.waitForFunction(()=>width>=850);
 await page.evaluate(()=>{
  panel(false);select(null);$('#reset').click();
  const own={id:42,kind:'ship',relation:'own',piloted:true,name:'Скат',x:0,y:0,z:0,radius:0,blocks:10,
   forward:[1,0,0],up:[0,1,0],velocity:{x:10,y:0,z:0},radar:{range:600,hull:8,detector:250,guns:2,loaded:1,operational:2}};
  const bodies=[own,{...own,id:43,relation:'hostile',name:'Корсар',piloted:false,x:300,velocity:{x:-10,y:0,z:0}},
   {id:50,kind:'asteroid',name:'Руда 50',x:1000,y:0,z:0,radius:30,ore:{volume:30,initialVolume:60,materials:[{name:'Fe',value:66},{name:'U',value:34}]}},
   {id:51,kind:'planet',name:'Планета',x:4000,y:4000,z:0,radius:300,gravity:800},
   {id:52,kind:'ship',name:'Обломок',x:100,y:100,z:0,blocks:2,loot:false,armed:false,debris:true},
   {id:53,kind:'gps',name:'GPS',x:5000,y:0,z:0}];
  const time=Date.now();
  apply({world:'Test',worldKey:'frontier',sessionKey:'scan14',time,mode:{allowed:true,admin:true,revision:40},bodies,
   fleet:{42:{time,thrust:Array(6).fill(100),brake:Array(6).fill(200),mass:100,linked:1}},limits:{scanMeters:1000,discoveryMeters:50000}});
  select(bodies[2]);fit();paint()
 });
 assert.match(await page.innerText('#details'),/Выработка .*50/);
 assert.deepEqual(await page.evaluate(()=>[frontier.impact([100,0,0],[-10,0,0],10),frontier.impact([100,0,0],[10,0,0],10),
   frontier.leg(100,20,1,1),frontier.leg(200,10,1,1),frontier.depleted({ore:{initialVolume:200,volume:1}})]),[9,null,20,30,true]);
 await page.click('#openTools');await page.click('[data-tool=mines]');await page.check('#coverage');
 await page.fill('#minVolume','8');await page.fill('#maxDepth','10');await page.click('#findVein');
 await page.waitForSelector('.mineEntry');assert.equal(await page.locator('.mineEntry').count(),1);
 await page.fill('#maxDepth','');await page.click('#miningOres button:text-is("Fe")');await page.click('#miningOres button:text-is("U")');
 await page.click('#planMine');await page.click('#mineList button:text-is("Загрузить маршрут")');
 assert.equal(await page.locator('#legs .waypoint').count(),2);
 await page.check('#brakeOn');await page.click('#deskSettings');await page.check('#gravityOn');
 await page.click('#deskRoute');await page.check('#autoLeg');
 assert.match(await page.innerText('#flightNote'),/25 м/);
 await page.click('[data-tool=tactical]');await page.check('#weaponsOn');await page.check('#radarOn');
 assert.match(await page.innerText('#threats'),/Корсар/);
 assert.match(await page.innerText('#versus'),/600 м/);
 await page.evaluate(()=>{apply({...data,time:data.time+1000,bodies:data.bodies.filter(b=>b.id!==43).map(b=>b.piloted?{...b,x:999}:b)});paint()});
 assert.match(await page.innerText('#lostContacts'),/Корсар/);
 await page.click('[data-tool=route]');assert.equal(await page.locator('#legs .waypoint').count(),1);
 await page.click('#toCatalog');await page.click('#manageGrids');await page.click('#opAll');
 await page.click('#opCheck');await page.click('#opConfirm');await page.waitForFunction(()=>$('#opResult').textContent==='Готово');
 assert.equal(changes.at(-1).action,'restore');assert.equal(changes.at(-1).ids.split(',').length,2);
 await page.selectOption('#opKind','jump');await page.locator('#opList input').first().check();
 await page.selectOption('#opPoint','53');await page.click('#opCheck');await page.waitForSelector('#opConfirm');
 await page.fill('#opX','9999');assert.equal(await page.isHidden('#opConfirm'),true);
 await page.selectOption('#opKind','cleanup');await page.click('#opAll');await page.click('#opCheck');
 const beforeCleanup=changes.length;page.once('dialog',d=>d.dismiss());await page.click('#opConfirm');
 assert.equal(changes.length,beforeCleanup);
 await page.evaluate(()=>{
  const ship={kind:'ship',relation:'own',name:'Aquila',x:player.x+9161000,y:player.y,z:player.z,blocks:2,loot:false,armed:false};
  apply({...data,time:Date.now(),bodies:[...data.bodies, {...ship,id:3},{...ship,id:65,x:50,blocks:2501},{...ship,id:33}]})
 });
 await page.fill('#opKm','10000');
 assert.equal(await page.locator('#opList input').count(),1);
 assert.doesNotMatch(await page.innerText('#opList'),/Aquila/);
 await page.click('#opOwned');await page.fill('#opFind','№3');
 assert.equal(await page.locator('#opList input').count(),1);
 assert.match(await page.innerText('#opList'),/Aquila · #3 · 2 бл/);
 assert.equal(await page.isHidden('#opAll'),true);
 await page.locator('#opList label').first().click();await page.click('#opCheck');await page.waitForSelector('#opConfirm');
 assert.match(await page.innerText('#opResult'),/#3 · 2 бл.*9\s?161 км/);
 page.once('dialog',d=>d.dismiss());await page.click('#opConfirm');assert.equal(changes.length,beforeCleanup);
 await page.fill('#opFind','65');assert.equal(await page.isHidden('#opConfirm'),true);
 await page.click('#operations .close');await page.evaluate(()=>select(bodies.find(b=>b.id===3),true));
 await page.click('.removeShip');assert.equal(await page.inputValue('#opFind'),'#3');
 await page.click('#opCheck');await page.waitForSelector('#opConfirm');
 let prompt;page.once('dialog',d=>{prompt=d.message();return d.accept()});await page.click('#opConfirm');
 await page.waitForFunction(()=>$('#opResult').textContent==='Готово');
 assert.match(prompt,/Aquila · #3 · 2 бл/);
 assert.equal(changes.at(-1).action,'removeShip');assert.equal(changes.at(-1).id,3);assert.equal(changes.at(-1).expectedBlocks,2);
 assert.equal(changes.at(-1).ids,undefined);assert.equal(changes.at(-1).ticket,'7'.repeat(32));
 await page.evaluate(()=>apply({...data,time:Date.now(),bodies:data.bodies.filter(b=>b.id!==3)}));
 assert.match(await page.innerText('#opResult'),/Больше нет на карте · #3/);
 console.log('Ship deletion: distant two-block own ship, exact search, cancel, card, single confirmation and disappearance OK');
 await page.evaluate(()=>apply({...data,mode:{allowed:true,admin:false,revision:41}}));
 assert.equal(await page.isHidden('#operations'),true);
 await page.evaluate(()=>{
  const own=bodies.find(b=>b.id===42);
  const other={...own,id:43,kind:'building',name:'Корсар',piloted:false,relation:'hostile',size:{x:4,y:5,z:6},speed:12,loot:true,armed:true};
  const members=[{id:42,blocks:[],cargo:[{name:'Своё',value:8}]},{id:43,blocks:[],cargo:[{name:'Секрет',value:9}]}];
  apply({...data,bodies:[own,other],members,detail:members[1],mode:{allowed:true,admin:true,revision:42}});
  select(other)
 });
 assert.match(await page.innerText('#details'),/Секрет/);
 assert.equal(await page.isVisible('#layoutLaunch'),true);
 await page.evaluate(()=>apply({...data,mode:{allowed:true,admin:false,revision:43}}));
 const brief=await page.innerText('#details');
 assert.match(brief,/6 × 4 × 5 м/);assert.match(brief,/№43/);
 assert.doesNotMatch(brief,/Секрет|Боевая готовность|Запрос данных|инвентарей/);
 assert.equal(await page.locator('#layoutLaunch,.watchBtn').count(),0);
 const total=await page.evaluate(()=>{
  const box=document.createElement('div');groupSummary({kind:'ship',members:bodies},box);
  return box.textContent
 });
 assert.match(total,/Своё/);assert.doesNotMatch(total,/Секрет/);
 await page.click('#openTools');await page.click('[data-tool=tactical]');
 assert.doesNotMatch(await page.textContent('#leftGrid'),/Корсар/);
 assert.match(await page.textContent('#leftGrid'),/Скат/);
 assert.equal(await page.getAttribute('#changeMode','aria-pressed'),'false');
 await page.evaluate(()=>{
  const small={name:'Антенна · нос',key:'a'.repeat(32),cell:'[4, 0, 0]',maxKm:10,baseKw:15,
   requestedKw:15,flowKw:15,ready:true,settings:{mode:'radio',km:0,quiet:false},broadcastMeters:10000,
   x:0,y:0,z:0,status:'Работает'};
  const large={...small,name:'Антенна · кормовая',key:'b'.repeat(32),cell:'[1, 0, 0]',maxKm:50,baseKw:150,
   settings:{mode:'passive',km:25,quiet:false},requestedKw:405,flowKw:405,sweep:{total:12,time:Date.now()}};
  const ship={...bodies.find(b=>b.id===42),antennas:[small,large]};
  apply({...data,time:Date.now(),bodies:[ship,{id:70,kind:'ship',relation:'neutral',name:'Цель',x:9000,y:0,z:0,radius:1}]});
  select(ship)
 });
 await page.click('#aerialLaunch');
 assert.equal(await page.isHidden('#aerialControls'),true);
 for(const id of ['Mode','Km','Broadcast','Reset','Apply']){
  assert.equal(await page.isVisible('#aerial'+id),false);
  assert.equal(await page.isDisabled('#aerial'+id),true)
 }
 await page.selectOption('#aerialBlock','b'.repeat(32));
 assert.match(await page.textContent('#aerialRead'),/Пассивный радар · 25 км/);
 assert.match(await page.textContent('#aerialRead'),/Целей в зоне обзора · 12/);
 await page.evaluate(()=>{const btn=$('#aerialApply');btn.disabled=false;btn.click()});
 assert.equal(radioRequests.length,0);
 await page.selectOption('#aerialBlock','a'.repeat(32));
 await page.evaluate(()=>apply({...data,mode:{allowed:true,admin:true,revision:44}}));
 assert.equal(await page.isVisible('#aerialControls'),true);
 assert.equal(await page.isChecked('#aerialBroadcast'),true);
 assert.equal(await page.textContent('.aBroadcast'),'Включить вещание');
 assert.equal(await page.isDisabled('#aerialApply'),true);
 assert.deepEqual(await page.locator('#aerialMode option').allTextContents(),['только антенна','пассивный радар','активный радар','РЭБ']);
 await page.selectOption('#aerialMode','jam');
 assert.match(await page.textContent('#aerialEstimate'),/93 кВт/);
 assert.doesNotMatch(await page.textContent('#aerial'),/\[ORB:/);
 await page.selectOption('#aerialMode','active');
 await page.locator('#aerialKm').fill('10');
 assert.match(await page.textContent('#aerialEstimate'),/250 кВт/);
 await page.selectOption('#aerialBlock','b'.repeat(32));
 assert.match(await page.textContent('#aerialRead'),/Целей в зоне обзора · 12/);
 assert.equal(await page.locator('#aerialKm').getAttribute('max'),'50');
 await page.selectOption('#aerialMode','active');await page.locator('#aerialKm').fill('50');
 await page.uncheck('#aerialBroadcast');
 assert.match(await page.textContent('#aerialEstimate'),/5.000 кВт/);
 assert.doesNotMatch(await page.textContent('#aerial'),/\[ORB:/);
 assert.match(await page.textContent('#aerialWarning'),/Другие антенны/);
 if(process.env.RADIO_SHOT)await page.screenshot({path:process.env.RADIO_SHOT});
 await page.click('#aerialApply');
 await page.waitForFunction(()=>document.querySelector('#aerialResult').textContent.includes('приняты'));
 assert.deepEqual(radioRequests.at(-1).settings,{mode:'active',km:50,quiet:true});
 assert.equal(radioRequests.at(-1).revision,44);
 await page.setViewportSize({width:360,height:740});
 assert.ok(await page.evaluate(()=>$('#aerial').scrollWidth<=$('#aerial').clientWidth));
 await page.click('#aerialReset');assert.equal(await page.isChecked('#aerialBroadcast'),true);
 assert.equal(await page.textContent('#aerialWarning'),'');
 await page.click('#aerialApply');
 await page.waitForFunction(()=>document.querySelector('#aerialResult').textContent.includes('приняты'));
 assert.deepEqual(radioRequests.at(-1).settings,{mode:'radio',km:0,quiet:false});
 await page.evaluate(()=>apply({...data,mode:{allowed:true,admin:false,revision:45}}));
 assert.equal(await page.isVisible('#aerialRead'),true);
 assert.equal(await page.isHidden('#aerialControls'),true);
 assert.equal(await page.isDisabled('#aerialApply'),true);
 assert.equal(radioRequests.length,2);
 await page.evaluate(()=>apply({...data,bodies:data.bodies.map(b=>({...b,relation:'ally'}))}));
 assert.equal(await page.isVisible('#aerial'),false);
 assert.equal(await page.locator('#aerialLaunch').count(),0);
 await page.setViewportSize({width:1440,height:900});
 console.log('Antenna UI: normal read-only, admin broadcast, range, reset, mobile, downgrade, ownership change OK');
 await page.evaluate(()=>{
  const station={id:2,name:'Узел',kind:'building',relation:'own',x:0,y:0,z:0,antennas:[
   {key:'a',cell:'[0,1,0]',x:0,y:0,z:0,settings:{mode:'active',km:8},maxKm:10,ready:true},
   {key:'p',cell:'[1,1,0]',x:0,y:0,z:0,settings:{mode:'passive',km:9},maxKm:10,ready:false,status:'Нет питания'}]};
  const contact={id:45,name:'Сигнал',kind:'ship',x:7000,y:0,z:0,contact:{time:Date.now(),close:false,sources:['a']}};
  apply({...data,time:Date.now(),worldKey:'radar21',bodies:[station,contact]});
  resize();select(contact);expedition.tactical();
 });
 await page.check('#networkOn');
 assert.match(await page.innerText('#networkCount'),/1 \/ 2/);
 assert.match(await page.innerText('#details'),/Неизвестно/);
 assert.match(await page.innerText('#details'),/Узел · \[0,1,0\]/);
 await page.evaluate(()=>{
  paint();apply({...data,time:data.time+1000,bodies:[{...bodies[0],antennas:[]}]});paint()
 });
 assert.equal(await page.innerText('#networkCount'),'Работают · 0 / 0');
 assert.equal(await page.isDisabled('#linkMode'),true);
 await page.evaluate(()=>{
  apply({...data,mode:{allowed:true,admin:true,revision:90},bodies:[...bodies,{id:33,kind:'ship',name:'Скрытый',relation:'hostile',x:1,y:2,z:3}]});
  expedition.append(bodies[1],'route');
  apply({...data,mode:{allowed:true,admin:false,revision:91},bodies:[bodies[0]]});
  expedition.tactical()
 });
 assert.doesNotMatch(await page.innerText('#lostContacts'),/Скрытый/);
 await page.click('[data-tool=route]');
 assert.equal(await page.locator('#legs .waypoint').count(),0);
 console.log('Radar UI: live coverage only, identification, admin contacts and routes isolated OK');
 await page.evaluate(()=>{
  window.scenario=(n,x,lost=false)=>{
   const me={id:1,name:'Пилот',kind:'player',x:0,y:0,z:0};
   const contact={id:lost?260:26,track:'gridid:80',key:'gridid:80',kind:'ship',relation:'hostile',name:'Зонд',x,y:0,z:0,blocks:6,speed:10,velocity:{x:-10,y:0,z:0}};
   if(lost)Object.assign(contact,{echo:{ageMs:120000,sources:['Пост'],pinned:false,forecast:true},source:'contact',lastSeen:Date.now()-120000});
   apply({...data,worldKey:'protection',sessionKey:'fly',gameMs:n*1000,time:Date.now()+n*1000,bodies:[me,contact],detail:null})
  };
  scenario(1,8000);expedition.tactical()
 });
 await page.click('#guard summary');
 await page.selectOption('#guardCenter','player');await page.click('#guardAdd');
 assert.match(await page.innerText('#guardList'),/обзор 0 %/);
 await page.evaluate(()=>{scenario(2,5800);scenario(3,4100);select(bodies[1]);scenario(4,4100,true);paint()});
 assert.match(await page.innerText('#guardEvents'),/Приближение/);
 assert.match(await page.innerText('#guardEvents'),/Вход/);
 assert.match(await page.innerText('#guardEvents'),/потерян/);
 assert.match(await page.innerText('#details'),/игрового времени/);
 assert.equal(await page.locator('.forgetRock').count(),1);
 assert.doesNotMatch(await page.innerText('#threats'),/Зонд/);
 assert.deepEqual(await page.evaluate(()=>{
  const echo=current(),stroke=c.stroke,counts=[];
  let rings=0;
  c.stroke=function(...args){if(this.getLineDash().join(',')==='4,5')rings++;return stroke.apply(this,args)};
  const count=()=>{rings=0;frontier.paint();counts.push(rings>0)};
  try{
   fit([player,echo],10);count();
   select(null);count();
   select(echo);echo.speed=.03;echo.velocity={x:.03,y:0,z:0};count();
   echo.speed=10;echo.velocity={x:-10,y:0,z:0};count();
   echo.echo.forecast=false;count();delete echo.echo.forecast;count()
  }finally{c.stroke=stroke}
  return counts
 }),[true,false,false,true,false,false]);
 await page.evaluate(()=>{scenario(5,4500);paint()});
 assert.match(await page.innerText('#guardEvents'),/восстановлен/);
 assert.equal(await page.evaluate(()=>current().id),26);
 await page.evaluate(()=>{
   const b={id:55,kind:'asteroid',name:'Проба',x:100,y:0,z:0,radius:100,explored:12.5,ore:{materials:[],volume:0}};
   apply({...data,bodies:[player,b],detail:{id:55}});select(b);fit([b],10);paint()
 });
 assert.match(await page.innerText('#details'),/12,5 %/);
 assert.equal(await page.locator('.rescan').count(),0);
 assert.equal(await page.locator('.oreToggle').count(),0);
 assert.deepEqual(await page.evaluate(()=>{
   const sites=Array.from({length:128},(_,i)=>({name:i%2?'Ice':'Fe',x:100+(i%16-8)*6,y:(Math.floor(i/16)-4)*6,z:0,dx:6,dy:6,dz:6}));
   apply({...data,detail:{id:55,detectorSurvey:true,sites}});
   const original=drawDepositBox;let boxes=0;
   try{
    drawDepositBox=(...args)=>{boxes++;original(...args)};
    geology=55;siteFilter=pickedSite='';paint();
    const counts=[sitePins.length,boxes];
    pickedSite=siteKey(sites[0]);paint();counts.push(boxes);
    siteFilter='Fe';paint();counts.push(sitePins.length);
    return counts
   }finally{drawDepositBox=original;geology=0;siteFilter=pickedSite=''}
 }),[128,0,1,64]);
 console.log('Ore rendering: empty grid suppressed, dense markers, selected box, ore filter OK');
 assert.deepEqual(await page.evaluate(()=>{
   const b={...current(),explored:100,preview:['Fe','Cu','Ice'],siteVolumes:{Fe:[300,300],Cu:[600]},
     ore:{materials:[{name:'Fe',value:50},{name:'Cu',value:50}],volume:1200}};
   const sites=[300,300,600].map((volume,i)=>({name:i===2?'Cu':'Fe',volume,x:95+i*5,y:0,z:0,dx:5,dy:5,dz:5}));
   apply({...data,bodies:[player,b],detail:{id:55,detectorSurvey:true,sites}});select(b);fit([b],10);
   geology=55;paint();
   return [hideOreBelow,sitePins.length,discoveries(b),groupOre([b]).volume,materials(b),
     mapSites([{volume:null},{volume:300},{volume:300.01}]).length]
 }),[300,1,['Ice','Cu'],600,[{name:'Cu',value:100}],2]);
 await page.click('.showAllVolumes',{timeout:3000});
 assert.deepEqual(await page.evaluate(()=>{
   paint();return [hideOreBelow,sitePins.length,groupOre([current()]).volume,data.detail.sites.length]
 }),[0,3,1200,3]);
 assert.deepEqual(await page.evaluate(()=>{
   oreFloor.value=600;oreFloor.dispatchEvent(new Event('change'));paint();
   const result=[mapOre(current()).volume,mapSites(data.detail.sites).length,current().ore.volume,discoveries(current())];
   setOreFloor(300);controls();geology=0;
   return result
 }),[0,0,1200,['Ice']]);
 console.log('Ore floor: inclusive per site, partial and full exclusion, unknown signals, group volume and reset OK');
 console.log('Guard: boundary, approach, loss, forecast, reacquisition and partial survey OK');
 await page.evaluate(()=>{
  const names=['Verdure','Kemik','Caligo','Palatine','Geomeles','Byblos','EarthLike','Mars','Testerran','Water Planet','Delfos'];
  const planets=names.map((name,i)=>({kind:'planet',id:i+20,name,x:i*400,y:0,z:0,radius:100}));
  apply({...data,limits:null,status:'Локальный мир',bodies:planets});fit();paint()
 });
 assert.equal(await page.evaluate(()=>new Set(bodies.map(tint)).size),11);
 assert.ok(await page.evaluate(()=>bodies.every(b=>tint({...b,id:77})===tint(b)&&rowFor(b).querySelector('svg.planetDisc path'))));
 assert.ok(await page.evaluate(()=>{
  const b={kind:'planet',name:'Custom',look:{sky:'#7CFF9E'}};
  const style=planetStyle(b);
  drawPlanet(b,50);
  drawPlanet(b,210);
  const cached=discs.get(style);
  drawPlanet(b,420);
  if(!cached||cached!==discs.get(style))return false;
  drawPlanet({name:'Verdure'},120);drawPlanet({name:'Kemik'},160);
  if(discs.size!==2)return false;
  const a={kind:'asteroid',id:90};
  if(rockIcon(a,tint(a))!==rockIcon(a,tint(a))||rockIcon(a,tint(a))===rockIcon({...a,lastSeen:1},'#a9bdd8'))return false;
  if(style!==planetStyle(b)||style===worlds.other||style===planetStyle({...b,look:{...b.look,moon:true}}))return false;
  if(planetStyle({...b,look:{sky:'bad'}})!==worlds.other||planetStyle({...b,name:'Caligo'})!==worlds.caligo)return false;
  apply({...data,sessionKey:'second'});
  return discs.size===0&&skyStyles.size===0&&planetStyle(b)!==style
 }));
 for(const width of [1240,768,390,320]){
  await page.setViewportSize({width,height:760});
  const button=await page.locator('#changeMode').boundingBox(),nav=await page.locator('#mode').boundingBox();
  assert.ok(button&&button.x+button.width<=width&&button.x>nav.x+nav.width,'Header at '+width)
 }
 console.log('Privacy: restricted summary, mixed cargo, tactical comparison, global switch OK');
 console.log('Planets: 10 vanilla generators, Delfos, dynamic palette, defaults and session reset OK');
 console.log('Frontier: survey, route, braking, advances, tactical overlays, hostile loss, batch, teleport preview and cleanup cancellation OK');
 assert.deepEqual(errors,[]);
 console.log('UI: preliminary ore filter, no false volume, four projections, site selection and GPS OK');
}finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
