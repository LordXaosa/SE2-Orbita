const {chromium}=require('playwright'),path=require('node:path'),assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-gpu','--disable-background-networking','--disable-extensions']});
 try{
 const p=await browser.newPage({viewport:{width:1260,height:800}});
 p.setDefaultTimeout(4000);
 const errors=[],writes=[];p.on('pageerror',e=>{console.log(e.stack);errors.push(e.message)});
 const ship={id:11,name:'Aquila',kind:'ship',track:'gridid:400',x:100,y:0,z:0,relation:'own'};
 const enemy={...ship,id:12,track:'gridid:401',relation:'hostile',x:8000};
 const frame={sessionKey:'s1',worldKey:'w1',world:'Fixture',status:'Локальный мир',
  mode:{allowed:true,admin:false,revision:3},limits:{scanMeters:1000,discoveryMeters:50000},
  bodies:[{id:1,name:'Вы',kind:'player',x:0,y:0,z:0},ship,enemy]};
 await p.route('**/*',r=>{
  const url=new URL(r.request().url()),a=url.pathname;
  if(r.request().method()!=='GET'||a.startsWith('/api/')&&!['/api/world'].includes(a))writes.push(a);
  if(a==='/api/world')return r.fulfill({json:{...frame,time:Date.now()}});
  if(a==='/'||/^\/[a-z]+\.(js|css)$/.test(a))return r.fulfill({path:path.resolve(__dirname,'../src/web',a==='/'?'index.html':a.slice(1))});
  return r.abort()
 });
 await p.goto('http://127.0.0.1:18743/');
 await p.waitForFunction(()=>data.world==='Fixture');
 await p.evaluate(()=>{clearTimeout(timer);pollSoon=()=>{};expedition.tactical()});
 await p.click('#guard summary');await p.selectOption('#guardCenter','player');await p.click('#guardAdd');
 await p.click('#openFleet');await p.click('[data-tab=custom]');
 const add=async(kind,threshold,text)=>{
  await p.selectOption('#whenAlert',kind);
  if(threshold!==null)await p.fill('#limitAlert',String(threshold));
  await p.fill('#sayAlert',text);await p.click('#customAlerts .primary')
 };
 await add('energy',15,'Батарея на исходе');await add('ice',100,'Пополнить лёд');
 await add('dock',null,'Стыковка завершена');await add('enemy',null,'Охрана базы');
 assert.equal(await p.locator('#savedAlerts>div').count(),4);
 if(process.argv[2])await p.screenshot({path:path.join(process.argv[2],'alerts.png')});
 assert.equal(await p.evaluate(()=>fleet.query()),'&watch=11');
 const sample=(n,v,ice,count,x,partial=false,echo=false)=>p.evaluate(([n,v,ice,count,x,partial,echo])=>{
  const time=Date.now()+n*100;
  const s={time,ice,capacity:500,partial,energy:{value:v,capacity:100},physical:{count}};
  apply({...data,time,gameMs:n*1000,bodies:[bodies[0],bodies[1],{...bodies[2],x,echo:echo?{ageMs:100}:null}],fleet:{11:s}})
 },[n,v,ice,count,x,partial,echo]);
 const logs=()=>p.evaluate(()=>JSON.parse(localStorage.getItem('orbita.alerts.radar.w1')).logs.map(r=>r.msg));
 await sample(1,25,200,1,8000);
 await sample(2,10,50,2,100,true,true);
 assert.equal((await logs()).length,0);
 await sample(3,15,100,2,100);
 const events=await logs();
 for(const t of ['Батарея на исходе','Пополнить лёд','Стыковка завершена','Охрана базы'])assert.equal(events.filter(v=>v.includes(t)).length,1);
 await sample(4,14,90,2,100);
 assert.equal((await logs()).length,4);
 await sample(5,30,200,1,8000);
 await sample(6,10,60,2,100);
 assert.equal((await logs()).length,8);
 await p.click('#savedAlerts>div:first-child button:first-of-type');
 await sample(7,50,50,2,100);
 await sample(8,10,50,2,100);
 assert.equal((await logs()).length,8);
 await p.click('#savedAlerts>div:first-child button:nth-of-type(2)');
 await p.fill('#sayAlert','Новый текст');await p.click('#customAlerts .primary');
 await p.click('#savedAlerts>div:last-child button:last-child');
 assert.equal(await p.locator('#savedAlerts>div').count(),3);
 await p.reload();await p.waitForFunction(()=>data.world==='Fixture');
 await p.click('#openFleet');await p.click('[data-tab=custom]');
 assert.match(await p.innerText('#savedAlerts'),/Новый текст/);
 await p.evaluate(()=>apply({...data,mode:{...data.mode,admin:true,revision:4}}));
 await p.click('#openFleet');await p.click('[data-tab=custom]');
 assert.equal(await p.locator('#savedAlerts>div').count(),0);
 assert.deepEqual(writes,[]);assert.deepEqual(errors,[]);
 console.log('Alerts: 4 types, partial and echo rejection, rearming, edit, disable, delete, reload and isolation. Only GET /api/world.')
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
