// Runs without SE2. Intercept every request, including the preview endpoint.
const {chromium}=require('playwright'),path=require('node:path'),assert=require('node:assert/strict');
(async()=>{
 const soft=process.argv.includes('--canvas');
 const browser=await chromium.launch({channel:'chrome',headless:true,args:[soft?'--disable-webgl':'--enable-unsafe-swiftshader','--disable-extensions']});
 try{
  const p=await browser.newPage({viewport:{width:1240,height:760}}),errors=[];
  p.setDefaultTimeout(6000);
  p.on('pageerror',e=>{console.error(e);errors.push(e.message)});
  p.on('console',m=>{if(m.type()==='error')console.log(m.text())});
  const ship={id:42,kind:'ship',piloted:true,relation:'own',name:'Тестовая сборка',blocks:5,x:0,y:0,z:0,radius:4};
  const data={world:'Preview',worldKey:'mock',sessionKey:'test',time:Date.now(),bodies:[ship],limits:{scanMeters:1000,discoveryMeters:25000},mode:{allowed:true,admin:false,revision:1}};
  const model={time:Date.now(),network:true,missing:0,paint:[1,2,1,3,0],palette:[null,'#E82630','#27DA73','#000000'],shapes:[
   {name:'Наклонная броня',size:[10,10,10],parts:Array.from({length:10},(_,i)=>[0,i,0,10-i,i+1,10]).flat()},
   {name:'Блок',size:[10,10,10]},{name:'Модовый контейнер',size:[10,10,10]}],
   cells:[0,0,0,1,1000,1000, 10,0,0,0,1000,1000, -10,0,0,2,750,1000, -10,10,0,1,1000,400, -10,0,10,1,1000,1000],
   nodes:[{id:1,block:2,enabled:true,edges:[2,1,3,0]},{id:2,block:0,enabled:true,edges:[1,1]},{id:3,block:3,enabled:false,edges:[1,0]},{id:4,block:4,enabled:true,edges:[]}],
   stock:[{block:2,key:'ice',name:'Лёд',amount:20},{block:0,key:'fe',name:'Iron',amount:30}]};
  let calls=0;
  await p.route('**/*',r=>{
   const u=new URL(r.request().url());
   if(u.pathname==='/api/world')return r.fulfill({json:data});
   if(u.pathname==='/api/layout'){
    assert.match(u.search,/^\?42&test&[a-f0-9]{32}$/);
    return r.fulfill({json:++calls===1?{progress:5}:{progress:100,model}})
   }
   if(!/^\/(?:[a-z]+\.(?:css|js))?$/.test(u.pathname))return r.abort();
   return r.fulfill({path:path.resolve(__dirname,'../src/web',u.pathname==='/'?'index.html':u.pathname.slice(1))})
  });
  await p.goto('http://127.0.0.1:18743/');
  await p.waitForFunction(()=>connected);
  await p.evaluate(()=>{select(bodies.find(b=>b.id===42));paint()});
  await p.click('#layoutLaunch');await p.waitForSelector('#layoutStatus:empty',{state:'attached'});
  const gl=await p.evaluate(()=>!!document.querySelector('#shipCanvas').getContext('webgl'));
  console.log('WebGL',gl);assert.equal(gl,!soft);
  assert.match(await p.innerText('#layoutCount'),/5 блоков/);
  await p.click('[data-face=XY]');
  await p.waitForTimeout(160);
  if(process.env.LAYOUT_SHOT)await p.screenshot({path:process.env.LAYOUT_SHOT});
  const pos=await p.locator('#shipCanvas').boundingBox();
  const click=(x,y)=>p.mouse.click(pos.x+pos.width/2+x,pos.y+pos.height/2+y);
  const k=Math.min(pos.width,pos.height)*.925/Math.hypot(30,20,20);
  async function pixel(x,y){
   await p.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
   const image=await p.screenshot({clip:{x:Math.round(pos.x+pos.width/2+x),y:Math.round(pos.y+pos.height/2+y),width:1,height:1}});
   return p.evaluate(async bytes=>{
    const bmp=await createImageBitmap(new Blob([new Uint8Array(bytes)],{type:'image/png'}));
    const c=document.createElement('canvas').getContext('2d');c.drawImage(bmp,0,0);bmp.close();
    return Array.from(c.getImageData(0,0,1,1).data).slice(0,3)
   },Array.from(image))
  }
  const before=await pixel(0,k*5);
  assert.ok(before[2]>before[0]);
  await p.check('#layoutPaint');
  assert.match(await p.innerText('#layoutLegend'),/Окрашено · 4 из 5/);
  const painted=await pixel(0,k*5),slope=await pixel(k*6,k*9);
  assert.ok(painted[0]>painted[2]*3&&slope[1]>slope[0]*3);
  assert.deepEqual(await pixel(-k*10,-k*5),[0,0,0]);
  await p.uncheck('#layoutPaint');assert.deepEqual(await pixel(0,k*5),before);
  await p.check('#layoutPaint');
  await click(0,k*5);assert.match(await p.innerText('#layoutPicked'),/Блок/);
  assert.match(await p.innerText('#layoutPicked'),/#E82630/);
  await click(k*13,k*2);assert.match(await p.innerText('#layoutPicked'),/Выберите/);
  await click(k*6,k*9);assert.match(await p.innerText('#layoutPicked'),/Наклонная/);
  await p.click('[data-layer=health]');
  assert.ok(await p.isHidden('#layoutPaint'));
  assert.match(await p.innerText('#layoutLegend'),/Повреждены · 1[\s\S]*Недостроены · 1/);
  await p.click('[data-layer=net]');
  assert.match(await p.innerText('#layoutLegend'),/Участков сети · 2[\s\S]*разрыв · 2[\s\S]*активных соседей · 1/);
  await p.click('[data-layer=cargo]');await p.selectOption('#layoutItem','ice');
  await p.waitForFunction(()=>document.querySelectorAll('#layoutMatches button').length===1);
  await p.click('#layoutMatches button');
  assert.match(await p.innerText('#layoutPicked'),/Модовый контейнер[\s\S]*Лёд · 20/);
  await p.selectOption('#sliceMode','single');await p.click('#sliceNext');
  await p.waitForSelector('#layoutStatus:not(:empty)');
  await p.click('#slicePrev');await p.waitForSelector('#layoutMatches button');
  assert.equal(calls,2);
  if(!soft){
   // Measure browser rendering separately from game-side collection.
   model.cells=[];model.paint=Array.from({length:18376},(_,i)=>i%4);
   for(let i=0;i<18376;i++)model.cells.push(i%64*10,Math.floor(i/64)%16*10,Math.floor(i/1024)*10,i%8?1:0,1000,1000);
   await p.click('[data-layer=hull]');
   assert.ok(await p.isChecked('#layoutPaint'));
   const start=Date.now();
   await p.click('#layoutReload');
   await p.waitForFunction(()=>document.querySelector('#layoutCount').textContent.replace(/\s/g,'').startsWith('18376'));
   await p.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
   console.log('18,376 synthetic blocks · preview refresh (ms)',Date.now()-start);
   await p.click('[data-face=XZ]');await p.click('[data-layer=cargo]');
   await p.waitForSelector('#layoutMatches button');
  }
  // All 3 shapes cover the same 2x2x2 cell box. A coarse corner even has
  // occupied cells outside its true tetrahedron. Physics must take priority.
  const corners=Array.from({length:8},(_,i)=>[i&1?2:0,i&2?2:0,i&4?2:0]);
  const solid=(name,indices,parts=null)=>({name,size:[2,2,2],parts,solids:[indices.flatMap(i=>corners[i])]});
  model.shapes=[solid('Slope',[0,1,2,4,5,6]),solid('Corner',[0,1,2,4],[0,0,0,2,2,1,0,0,1,2,1,2,0,1,1,1,2,2]),
   solid('Inverted',[0,1,2,3,4,5,6])];
  model.cells=[0,0,0,0,1000,1000,2,0,0,1,1000,1000,4,0,0,2,1000,1000];
  model.nodes=[];model.stock=[];model.paint=[0,0,0];
  await p.click('[data-layer=hull]');await p.click('#layoutReload');
  await p.waitForFunction(()=>document.querySelector('#layoutCount').textContent.startsWith('3 блок'));
  await p.click('[data-face=XY]');
  const cell=Math.min(pos.width,pos.height)*.925/Math.hypot(6,2,2);
  const sample=(x,y)=>pixel((x-3)*cell,(1-y)*cell);
  const pick=async(x,y,re)=>{await click((x-3)*cell,(1-y)*cell);assert.match(await p.innerText('#layoutPicked'),re)};
  assert.notDeepEqual(await sample(4.4,.5),await sample(5.6,1.5));
  if(process.env.ARMOR_SHOT){
   await p.click('[data-face="3D"]');await p.waitForTimeout(160);
   await p.screenshot({path:process.env.ARMOR_SHOT});await p.click('[data-face=XY]')
  }
  await pick(.4,.4,/Slope/);await pick(1.6,1.6,/Выберите/);
  await pick(2.4,.4,/Corner/);await pick(3.6,1.6,/Выберите/);
  await pick(5.6,1.6,/Inverted/);
  // The same slope spans its extrusion axis, unlike the corner.
  await p.click('[data-face=XZ]');
  await pick(.4,1.6,/Slope/);await pick(3.6,.4,/Выберите/);
  console.log('Armor: physical wedge, tetrahedron and clipped corner pixel and picking checks OK');
  await p.setViewportSize({width:390,height:760});
  assert.ok(await p.evaluate(()=>document.querySelector('#layout').scrollWidth<=document.querySelector('#layout').clientWidth));
  await p.click('#layout .close');await p.waitForSelector('#layout',{state:'hidden'});
  data.mode.admin=true;data.mode.revision++;
  ship.relation='hostile';
  await p.evaluate(next=>{apply(next);select(bodies[0])},data);
  await p.click('#layoutLaunch');await p.waitForSelector('#layoutControls');
  data.mode.admin=false;data.mode.revision++;
  await p.evaluate(next=>apply(next),data);
  assert.equal(await p.isVisible('#layout'),false);
  assert.equal(await p.locator('#layoutLaunch').count(),0);
  console.log('Privacy: open foreign preview closed on admin revocation OK');
  assert.deepEqual(errors,[]);console.log('Layout: paint pixels, toggle, inclined armor picking, cargo, network, integrity, layers, mobile OK')
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
