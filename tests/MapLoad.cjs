// Run with two local snapshots: a large archive and a populated radar session.
// Intercept all requests, including /api/world. Never poll the player's server.
const {chromium}=require('playwright'),fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const [archiveFile,sessionFile]=process.argv.slice(2);
const read=file=>JSON.parse(fs.readFileSync(file,'utf8').replace(/^\uFEFF/,''));
const session=read(sessionFile),archive=read(archiveFile);
const src=path.resolve(__dirname,'../src/web');
const rocks=archive.bodies.filter(b=>b.kind==='asteroid').map((b,i)=>({...b,id:i+1000000,lastSeen:b.lastSeen||archive.time}));
assert.ok(rocks.length>=5000);
assert.ok(session.bodies.some(b=>b.antennas?.some(a=>a.ready&&a.settings.mode==='active')));
assert.ok(session.bodies.some(b=>b.detectors?.some(a=>a.working)));
const frame={...session,changes:null,bodies:[...session.bodies,...rocks]};
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-gpu','--disable-extensions','--disable-background-networking']});
 try{
  const page=await browser.newPage({viewport:{width:1920,height:1080},serviceWorkers:'block'});
  const errors=[];page.on('pageerror',e=>errors.push(e.message));
  await page.route('**/*',route=>{
   const req=route.request(),u=new URL(req.url());
   if(u.origin!=='http://127.0.0.1:18743'||req.method()!=='GET')return route.abort();
   if(u.pathname==='/api/world')return route.fulfill({json:{...frame,time:Date.now()}});
   if(!/^\/(?:[a-z]+\.(?:js|css))?$/.test(u.pathname))return route.abort();
   return route.fulfill({path:path.join(src,u.pathname.slice(1)||'index.html')});
  });
  await page.goto('http://127.0.0.1:18743/');
  await page.waitForSelector('#live.ready',{timeout:6000});
  const results=await page.evaluate(async()=>{
   clearTimeout(timer);poll=pollSoon=()=>{};
   for(const id of ['networkOn','radarOn','heatOn'])$('#'+id).checked=true;
   renderKm=0;follow=0;
   const stats=times=>{times.sort((a,b)=>a-b);return [0.5,.95].map(q=>+times[Math.ceil(q*times.length)-1].toFixed(2))};
   const runs=[];
   for(const grouped of [false,true]){
    $('#grouping').checked=grouped;filter();
    for(const overview of [true,false]){
     if(overview)fit();else{center=pos(player);scale=.015}
     const samples=[],updates=[],counts=[],intervals=[];
     let last;
     let heat=0;
     const drawImage=c.drawImage.bind(c);
     c.drawImage=(...args)=>{
      if(args[0].width===Math.ceil(width/8)&&args[0].height===Math.ceil(height/8))heat++;
      drawImage(...args)
     };
     for(let i=-6;i<36;i++){
      // Give the compositor a turn between frames. A synchronous loop causes
      // Chromium to flush many frames of deferred canvas work at once.
      await new Promise(resolve=>requestAnimationFrame(()=>resolve()));
      const now=performance.now();
      if(i>=0)intervals.push(now-last);
      last=now;
      yaw=2*Math.PI*i/36;pitch=.14+.22*Math.sin(yaw);
      if(i%6===0){
       const t=performance.now();apply({...data,time:Date.now()});
       if(i>=0)updates.push(performance.now()-t)
      }
      cancelAnimationFrame(raf);
      const t=performance.now();paint();
      if(i>=0){samples.push(performance.now()-t);counts.push(hits.length)}
     }
     c.drawImage=drawImage;
     runs.push({grouped,overview,objects:bodies.length,heat,icons:[Math.min(...counts),Math.max(...counts)],paintMs:stats(samples),intervalMs:stats(intervals),updateMs:stats(updates)})
    }
   }
   return runs
  });
  assert.deepEqual(errors,[]);
  for(const r of results){console.log(JSON.stringify(r));assert.ok(r.heat>0&&r.icons[0]>0)}
  if(process.argv.includes('--soak')){
   const client=await page.context().newCDPSession(page);
   const samples=[];
   for(let cycle=0;cycle<7;cycle++){
    await page.evaluate(async n=>{
     for(let i=0;i<40;i++){
      if(i%10===0){desk.go(['objects','heat','tactical','settings'][i/10]);$('#grouping').checked=i%20===0}
      const next={...data,time:Date.now(),bodies:data.bodies.map(b=>({...b}))};
      if(i===0){next.sessionKey='session-'+n;next.mode={...next.mode,revision:10+n,admin:n%2===1}}
      apply(next);
      await new Promise(resolve=>requestAnimationFrame(resolve))
     }
     desk.go('objects');
    },cycle);
    await client.send('HeapProfiler.collectGarbage');
    const {usedSize}=await client.send('Runtime.getHeapUsage');
    const {nodes,jsEventListeners}=await client.send('Memory.getDOMCounters');
    samples.push({cycle,heapMiB:+(usedSize/1048576).toFixed(2),nodes,jsEventListeners});
   }
   console.log(JSON.stringify(samples));
   assert.deepEqual(errors,[]);
  }
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
