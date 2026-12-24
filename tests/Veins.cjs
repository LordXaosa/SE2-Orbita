const {chromium}=require('playwright'),path=require('node:path'),assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-gpu','--disable-background-networking','--disable-extensions']});
 try{
 const p=await browser.newPage({viewport:{width:1320,height:850}});
 p.setDefaultTimeout(4000);
 const errors=[];p.on('pageerror',e=>{console.log(e.stack);errors.push(e.message)});
 const rock={id:90,name:'Астероид 90',kind:'asteroid',x:500,y:0,z:0,radius:64,explored:50,
  ore:{time:Date.now(),step:2,volume:1200,initialVolume:2200,materials:[{name:'Fe',value:100}]}};
 const frame={sessionKey:'s1',worldKey:'w1',world:'Fixture',gpsReady:true,status:'Локальный мир',
  mode:{allowed:true,admin:false,revision:3},limits:{scanMeters:1000,discoveryMeters:50000},
  bodies:[{id:1,name:'Вы',kind:'player',x:0,y:0,z:0},rock],detail:{id:90,detectorSurvey:true,gridVersion:7,sites:[]}};
 const xyz=(x,y,z)=>({x,y,z});
 const cell=(i,j,name,initial,left)=>({i,j,k:0,name,initial,left,x:500-j*16,y:i*16,z:0});
 const grid={frame:{nx:4,ny:4,nz:4,origin:xyz(500,0,0),u:xyz(0,16,0),v:xyz(-16,0,0),w:xyz(0,0,16)},
  covered:Buffer.from([255,255,255,255,0,0,0,0]).toString('base64'),
  cells:[{...cell(0,0,'Fe',600,400),history:[{time:1000,delta:-200}]},cell(1,0,'Fe',400,400),
   cell(2,1,'Fe',400,400),cell(1,0,'Ni',800,0)],surface:[xyz(470,20,0),xyz(500,0,7)]};
 let gets=0,request;
 await p.route('**/*',r=>{
  const url=new URL(r.request().url()),a=url.pathname;
  if(a==='/api/world')return r.fulfill({json:{...frame,time:Date.now()}});
  if(a==='/api/geology'){gets++;return r.fulfill({json:grid})}
  if(a==='/api/gps'){request=r.request().postDataJSON();return r.fulfill({json:{ok:true,marker:{name:'Drill 90',...grid.surface[1]}}})}
  if(a==='/'||/^\/[a-z]+\.(js|css)$/.test(a))return r.fulfill({path:path.resolve(__dirname,'../src/web',a==='/'?'index.html':a.slice(1))});
  return r.abort()
 });
 await p.goto('http://127.0.0.1:18743/');
 await p.waitForFunction(()=>data.world==='Fixture');
 await p.evaluate(()=>select(bodies.find(b=>b.id===90),true));
 await p.waitForSelector('.veinsOpen');
 assert.equal(gets,0);
 await p.click('.veinsOpen');await p.waitForSelector('.vein');
 assert.equal(await p.locator('.vein').count(),3);
 assert.equal(await p.evaluate(g=>veins.gaps(g,0).length,grid),0);
 assert.equal(await p.evaluate(g=>veins.gaps(g,2).length,grid),16);
 assert.equal(await p.evaluate(g=>veins.gaps(g,-1).length,grid),32);
 await p.click('.unknownLayer');await p.locator('.vein').first().click();
 await p.locator('.veinDetails').scrollIntoViewIfNeeded();
 assert.match(await p.innerText('.veinDetails'),/20 %/);
 assert.match(await p.innerText('.veinDetails'),/-200/);
 assert.equal(await p.innerText('.drillCoords'),'500 · 0 · 7');
 if(process.argv[2])await p.screenshot({path:path.join(process.argv[2],'veins.png')});
 await p.click('.drillGps');await p.waitForFunction(()=>!!awaitingGps);
 assert.equal(request.site,'surface/7/1');
 await p.locator('.vein').nth(2).click();
 assert.match(await p.innerText('.veinDetails'),/100 %/);
 assert.equal(await p.locator('.drillPoint').count(),0);
 assert.equal(gets,1);
 grid.cells[0].left=150;frame.detail.gridVersion=8;
 await p.evaluate(()=>pollSoon());await p.waitForFunction(()=>data.detail.gridVersion===8);
 await p.waitForSelector('.vein');assert.equal(gets,2);
 await p.evaluate(()=>select(null));
 assert.equal(await p.evaluate(()=>veins.visible()),false);
 assert.deepEqual(errors,[]);
 console.log('Veins: lazy fetch, rotated 6-neighbours, separate ore types, empty areas, depletion, drill GPS, version, reset OK')
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
