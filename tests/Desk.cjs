'use strict';
const assert=require('node:assert/strict'),path=require('node:path'),fs=require('node:fs');
const {chromium}=require('playwright');
const root=path.resolve(__dirname,'../src/web');
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-gpu','--disable-extensions','--disable-background-networking']});
 try{
 const page=await browser.newPage({viewport:{width:1440,height:900},serviceWorkers:'block'});
 page.setDefaultTimeout(4000);
 const errors=[];
 page.on('pageerror',e=>{errors.push(e.message);console.error(e.stack)});
 const a={key:'a',cell:'[1,0,0]',settings:{mode:'active',km:10},x:0,y:0,z:0,ready:true,uplink:true,maxKm:50};
 const frame={world:'Aquila',worldKey:'desk',sessionKey:'s1',culture:'de-DE',status:'Локальный мир',
   mode:{allowed:true,admin:false,revision:1,linked:true},journal:{world:'desk',version:0,tags:[],entries:{}},
   limits:{scanMeters:1000,discoveryMeters:50000},bodies:[
   {id:1,kind:'player',name:'Вы',x:0,y:0,z:0,radius:0},
   {id:4,kind:'asteroid',x:500,y:0,z:0,radius:45,name:'Астероид 4'},
   {id:6,name:'Aquila №1',kind:'ship',x:-2500,y:0,z:0,radius:6,relation:'own',antennas:[a]},
   {id:9,name:'Base',kind:'building',x:4000,y:0,z:0,radius:14,relation:'own',antennas:[{...a,key:'b',x:4000,ready:false,settings:{mode:'passive',km:50}}]}]};
 let edits=0;
 await page.route('**/*',route=>{
  const url=new URL(route.request().url()),p=url.pathname;
  if(url.protocol==='file:')return route.continue();
  if(p==='/api/world')return route.fulfill({json:{...frame,time:Date.now()}});
  if(p==='/api/link'){
   edits++;frame.mode.linked=url.searchParams.get('enabled')==='1';frame.mode.revision++;
   return route.fulfill({status:204})
  }
  if(p==='/'||/^\/[a-z]+\.(css|js)$/.test(p))return route.fulfill({path:path.join(root,p==='/'?'index.html':p.slice(1))});
  return route.abort()
 });
 const ready=()=>page.waitForFunction(()=>document.querySelector('#world').textContent==='Aquila');
 await page.addInitScript(()=>{
  const key='orbita.explore.radar.desk';
  if(!localStorage.getItem(key))localStorage.setItem(key,JSON.stringify({radarZones:[{key:'old',x:0,y:0,z:0,radius:3700}]}))
 });
 await page.goto('http://127.0.0.1:18743/');
 await ready();
 const keys=await page.evaluate(()=>Object.keys(orbitaWords.translations['en-US']));
 const absent=new Set();
 for(const file of fs.readdirSync(root).filter(f=>f.endsWith('.js')&&f!=='words.js')){
  const code=fs.readFileSync(path.join(root,file),'utf8');
  for(const [,raw] of code.matchAll(/\bloc\('([^'\\]*(?:\\.[^'\\]*)*)'\)/g)){
   const key=raw.replaceAll('\\n','\n').trim();
   if(/[а-яё]/i.test(key)&&!keys.includes(key))absent.add(key)
  }
 }
 assert.deepEqual([...absent],[]);
 const invalid=await page.evaluate(()=> {
  const {translations,names}=orbitaWords,source=Object.keys(translations['en-US']);
  return Object.keys(names).filter(code=>{
   if(code==='ru-RU')return false;
   const table=translations[code];
   return !table||Object.keys(table).length!==source.length||source.some(key=>!table[key]?.trim())
  })
 });
 assert.deepEqual(invalid,[]);
 const choose=async code=>{
  if(!await page.isVisible('#language'))await page.click('#deskSettings');
  await Promise.all([page.waitForEvent('load'),page.selectOption('#language',code)]);
  await ready()
 };
 await page.keyboard.press(',');
 assert.equal(await page.innerText('#deskTitle'),'Настройки');
 assert.equal(await page.locator('#deskOptions #linkMode, #deskOptions #gravityOn').count(),2);
 assert.equal(await page.locator('#tactical #linkMode,#route #gravityOn,#tactical #linkNote').count(),0);
 assert.equal(await page.isVisible('#linkNote'),true);
 assert.equal(await page.isDisabled('#linkMode'),true);
 assert.equal(await page.isChecked('#linkMode'),true);
 await page.check('#gravityOn');assert.equal(edits,0);
 if(process.argv[2])await page.locator('#deskPane').screenshot({path:path.join(process.argv[2],'settings-ru.png')});
 await page.keyboard.press('5');await page.check('#networkOn');
 assert.equal(await page.innerText('#networkCount'),'Работают · 1 / 2');
 const circles=()=>page.evaluate(()=>{
  const prev=circle,radii=[];
  try{
   circle=(x,y,r)=>{if(r>20)radii.push(Math.round(r/scale))};
   frontier.paint()
  }finally{circle=prev}
  return radii.sort((a,b)=>a-b)
 });
 assert.deepEqual(await circles(),[1000,10000]);
 assert.equal(await page.evaluate(()=>Object.hasOwn(JSON.parse(localStorage.getItem('orbita.explore.radar.desk')),'radarZones')),false);
 await page.evaluate(()=>{scale=.031;paint()});
 if(process.argv[2])await page.screenshot({path:path.join(process.argv[2],'tactics.png')});
 frame.bodies[2].antennas[0].uplink=false;
 await page.evaluate(()=>pollSoon());
 await page.waitForFunction(()=>document.querySelector('#networkCount').innerText.includes('0 / 2'));
 assert.deepEqual(await circles(),[1000]);
 frame.bodies[2].antennas[0].uplink=true;
 await page.keyboard.press('1');await page.fill('#query','B');await page.keyboard.press('2');
 assert.equal(await page.inputValue('#query'),'B2');await page.fill('#query','');await page.locator('#query').blur();
 const pt=await page.evaluate(()=>{select(bodies.find(b=>b.id===4),true);near(current());paint();
  const p=hits.find(h=>h.b.id===4),r=canvas.getBoundingClientRect();return [p.x+r.left,p.y+r.top]});
 await page.mouse.click(...pt,{button:'right'});
 await page.locator('#mapMenu button').filter({hasText:'Добавить в избранное'}).click();
 assert.equal(await page.textContent('#favorite'),'★');
 await page.keyboard.press('2');assert.equal(await page.locator('.favoriteRow').count(),1);
 await page.keyboard.press('b');assert.equal(await page.locator('.favoriteRow').count(),0);
 await page.keyboard.press('b');await page.click('.favoriteRow button:first-child');
 await page.keyboard.press(',');await page.selectOption('#panelWidth','wide');
 await page.keyboard.press('5');await page.reload();await ready();
 assert.equal(await page.isVisible('#tactical'),true);
 assert.equal(await page.inputValue('#panelWidth'),'wide');
 await page.keyboard.press(',');
 assert.equal(await page.isChecked('#gravityOn'),true);
 frame.mode.admin=true;frame.mode.revision++;
 await page.evaluate(()=>pollSoon());await page.waitForFunction(()=>!document.querySelector('#linkMode').disabled);
 assert.equal(await page.isChecked('#gravityOn'),false);
 await page.uncheck('#linkMode');await page.waitForFunction(()=>data.mode.linked===false);assert.equal(edits,1);
 await page.keyboard.press('2');assert.equal(await page.locator('.favoriteRow').count(),0);
 frame.mode.admin=false;frame.mode.revision++;
 await page.evaluate(()=>pollSoon());await page.waitForSelector('.favoriteRow');
 await page.keyboard.press('5');assert.equal(await page.isDisabled('#linkMode'),true);
 assert.equal(await page.isChecked('#gravityOn'),true);
 const locales=await page.evaluate(()=>Object.keys(orbitaWords.names));
 frame.bodies.push({id:311,kind:'building',name:'Prospector Base',x:1568.5,y:0,z:0,radius:14,
  relation:'neutral',blocks:420,armed:null,loot:null,contact:{time:Date.now(),sources:['a'],close:false,identified:false}});
 for(const code of [...locales,'auto']){
  await choose(code);
  const want=code==='auto'?'de-DE':code;
  await page.waitForFunction(c=>languages.id===c&&data.world==='Aquila',want);
  assert.equal(await page.evaluate(()=>bodies.find(b=>b.id===6).name),'Aquila №1');
  assert.equal(await page.innerText('#live'),await page.evaluate(()=>loc('Локальный мир')));
  assert.equal(await page.isVisible('#tactical'),true);
  const contact=await page.evaluate(()=>{
   const b=bodies.find(x=>x.id===311);
   select(b);
   const root=$('#details'),hint=loc('Оружие и лут видны в пределах 1 км от игрока. У активного радара радиус распознавания равен половине заданной дальности, но не меньше 1 км от антенны.');
   const row=key=>[...root.querySelectorAll('.line')].find(n=>n.firstElementChild.textContent===loc(key));
   const result={
    unknown:['Оружие','Лут'].every(key=>row(key)?.lastElementChild.textContent===loc('Неизвестно')),
    adjacent:row('Лут')?.nextElementSibling?.textContent===hint,
    count:[...root.querySelectorAll('.note')].filter(n=>n.textContent===hint).length
   };
   b.contact.identified=true;
   showInfo();
   result.incomplete=root.textContent.includes(hint);
   b.armed=false;b.loot=true;
   showInfo();
   result.active=row('Оружие')?.lastElementChild.textContent===loc('Нет')&&row('Лут')?.lastElementChild.textContent===loc('Есть');
   b.armed=b.loot=null;b.contact.identified=false;
   showInfo();
   result.lost=root.textContent.includes(hint)&&row('Лут')?.lastElementChild.textContent===loc('Неизвестно');
   b.contact.close=b.contact.identified=true;
   showInfo();
   result.near=root.textContent.includes(hint);
   b.contact.close=b.contact.identified=false;
   select(null);
   return result
  });
  assert.deepEqual(contact,{unknown:true,adjacent:true,count:1,incomplete:false,active:true,lost:true,near:false},want);
  if(want==='en-US')assert.deepEqual(await page.evaluate(()=>['Разведан','Нет питания','Лут','Тяга'].map(k=>loc(k))),
   ['Surveyed','No power','Loot','Thrust']);
  if(want!=='ru-RU'&&want!=='uk-UA')assert.doesNotMatch(await page.innerText('#tactical'),/[а-яё]/i);
  await page.click('#deskSettings');
  assert.equal(await page.innerText('#deskTitle'),await page.evaluate(()=>loc('Настройки')));
  assert.equal(await page.getAttribute('#deskSettings','aria-label'),await page.innerText('#deskTitle')+' (,)');
  assert.equal(await page.isVisible('#linkMode'),true);assert.equal(await page.isVisible('#gravityOn'),true);
  assert.equal(await page.isDisabled('#linkMode'),true);
  if(!['ru-RU','uk-UA'].includes(want)){
   const labels=await page.evaluate(()=>{
    const options=$('#deskOptions').cloneNode(true);
    options.querySelector('#language').remove();
    return options.textContent
   });
   assert.doesNotMatch(labels,/[а-яё]/i)
  }
 }
 await page.setViewportSize({width:390,height:844});
 assert.equal(await page.isVisible('#language'),true);
 assert.ok(await page.evaluate(()=>$('#deskPane').scrollWidth<=$('#deskPane').clientWidth));
 assert.equal(edits,1);
 if(process.argv[2])await page.screenshot({path:path.join(process.argv[2],'mobile.png')});
 if(process.argv[3]){
  await page.goto(require('node:url').pathToFileURL(path.resolve(process.argv[3])).href);
  await page.waitForFunction(()=>typeof bodies!=='undefined'&&bodies.length>0);
  await page.click('#deskStars')
 }
 assert.deepEqual(errors,[]);
 console.log('Desk: '+locales.length+' languages + game setting, shortcuts, context, persistence, favorites, admin radio, mobile OK')
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
