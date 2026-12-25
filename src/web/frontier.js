'use strict';
const frontier=(()=>{
 const norm=v=>Math.hypot(...v),diff=(a,b)=>sub(pos(a),pos(b)),range=(a,b)=>norm(diff(a,b));
 const vector=b=>b?.velocity?pos(b.velocity):[0,0,0],point=v=>({x:v[0],y:v[1],z:v[2]});
 const unit=v=>{const m=norm(v);return v.map(x=>x/(m||1))};
 const on=id=>$('#'+id).checked,num=id=>$('#'+id).valueAsNumber;
 const ctl=(label,click)=>{const b=el('button',label);b.onclick=click;return b};
 const note=t=>el('div',t,'note');
 const name=b=>b.name+' · #'+b.id;
 const cfg=['ewOn','guardOn','alertsOn','areasOn','networkOn','coverage','weaponsOn','radarOn','contactsOn','collisionOn','brakeOn','gravityOn','useForces'];
 let world,session,known=new Map(),contacts=new Map(),alarms=new Set(),risks=[],ores='',tick=0,lastWrite=0,previous;
 let ships=[],seen=[],lost=[],sampled=[],stop=null,look=0,revision;
 const stations=new Map();
 function network(){
  stations.clear();
  let ready=0;
  for(const b of bodies)if(b.relation==='own')for(const a of b.antennas||[]){
   if(!['passive','active'].includes(a.settings.mode))continue;
   const radius=a.settings.km*1000;
   stations.set(a.key,{a,radius,name:b.name+' · '+a.cell});
   if(!a.ready||a.uplink===false||!connected||!pos(a).every(Number.isFinite))continue;
   ready++;
  }
  $('#networkCount').textContent=loc('Работают · ')+ready+' / '+stations.size;
  $('#ewLegend').hidden=!on('ewOn');
  $('#networkLegend').hidden=!on('networkOn')
 }
 let guards=[],events=[],priorTargets,priorRadios,priorTime,gaps=[];
 const keyOf=b=>b.track||session+'/'+b.id;
 const unknown=b=>!b.relation||b.relation==='neutral';
 const qualifies=(zone,b)=>zone.type==='all'||zone.type===b.kind||zone.type===b.relation||zone.type==='unknown'&&unknown(b);
 function guardStatus(){
  const field=[...stations.values()].filter(s=>s.a.ready&&s.a.uplink!==false);
  const eye=data.bodies.find(b=>b.kind==='player')||player;
  gaps=[];
  $('#guardList').replaceChildren(...guards.map(g=>{
   let blind=0;
   for(let i=0;i<48;i++){
    const y=(i+.5)/24-1,r=Math.sqrt(1-y*y),t=i*2.39996323;
    const q={x:g.x+g.radius*r*Math.cos(t),y:g.y+g.radius*y,z:g.z+g.radius*r*Math.sin(t)};
    if(eye&&range(q,eye)<=1000||field.some(s=>range(q,s.a)<=s.radius))continue;
    blind++;gaps.push(q)
   }
   const item=el('div'),go=ctl(g.name,()=>{center=pos(g);follow=0;draw()});
   go.append(el('small',lengthText(g.radius)+' · '+g.label+loc(' · обзор ')+Math.round(100*(48-blind)/48)+' %'));
   const edit=ctl('✎',()=>{editingGuard=g;$('#guardRadius').value=g.radius/1000;$('#guardType').value=g.type;
    $('#guardCenter').disabled=true;$('#guardAdd').textContent=loc('Сохранить изменения')});
   edit.title=loc('Изменить радиус и тип цели');
   const remove=ctl('×',()=>{guards=guards.filter(v=>v!==g);endGuard();save();guardStatus();draw()});
   remove.title=loc('Удалить зону');item.append(go,edit,remove);return item
  }));
  $('#guardEvents').replaceChildren(...events.slice(0,25).map(e=>el('div',e)));
 }
 let editingGuard;
 function endGuard(){editingGuard=null;$('#guardCenter').disabled=false;$('#guardAdd').textContent=loc('Создать зону')}
 function configure(){
  $('#guardAdd').onclick=()=>{
   const kind=value('guardCenter'),p=editingGuard||(kind==='camera'?point(center):kind==='player'?player:current());
   if(!p)return toast(loc('Выберите объект на карте или другой центр'));
   if(!$('#guardRadius').reportValidity())return;
   if(!editingGuard&&guards.length>=24)return toast(loc('Лимит — 24 зоны'));
   const item={id:editingGuard?.id||crypto.randomUUID(),...point(pos(p)),name:p.name||loc('Зона ')+(guards.length+1),radius:num('guardRadius')*1000,
    type:value('guardType'),label:$('#guardType').selectedOptions[0].textContent};
   if(editingGuard)guards[guards.indexOf(editingGuard)]=item;else guards.push(item);
   endGuard();guardStatus();save();draw()
  };
  $('#linkMode').onchange=async e=>{
   const box=e.target;
   if(!adminActive()||!data.mode?.allowed||demo||box.dataset.pending){box.checked=data.mode?.linked!==false;return}
   box.disabled=true;box.dataset.pending='1';
   try{
    const req=await fetch('/api/link?enabled='+(box.checked?1:0)+'&revision='+data.mode.revision,{method:'POST'});
    if(!req.ok)throw Error();
    pollSoon()
   }catch{box.checked=data.mode?.linked!==false;toast(loc('Не удалось изменить сеть'))}
   finally{delete box.dataset.pending;box.disabled=!adminActive()||!data.mode?.allowed||!!demo}
  };
  $('#guard').ontoggle=()=>{if($('#guard').open)guardStatus()}
 }
 function guardTick(){
  if(!connected||!world||demo){priorTargets=priorRadios=null;return}
  const targets=new Map(ships.filter(b=>b.relation!=='own'&&!b.piloted&&!b.echo).map(b=>[keyOf(b),b]));
  fleet.guard(guards,targets);
  const radios=new Map([...stations].map(([key,s])=>[key,{name:s.name,ok:s.a.ready&&s.a.uplink!==false}]));
  const alerts=new Set(),clock=data.gameMs??data.time;
  if(priorTargets&&clock>=priorTime){
   for(const [key,b] of targets){
    const before=priorTargets.get(key); // Match by stable ID, never by display name.
    if(!before||before.echo){
     const label=before?.echo?loc('Контакт восстановлен'):b.relation==='hostile'?loc('Новый враг'):unknown(b)?loc('Неизвестный объект'):'';
     if(label)alerts.add(label+' · '+b.name)
    }
    for(const g of guards){
     if(!qualifies(g,b))continue;
     const d=range(g,b),old=before&&!before.echo?range(g,before):null;
     if(d<=g.radius&&(old==null||old>g.radius))alerts.add(g.name+' · '+(old==null?loc('Внутри зоны'):loc('Вход'))+' · '+b.name);
     if(old!=null&&old<=g.radius&&d>g.radius)alerts.add(g.name+loc(' · Выход · ')+b.name);
     if(old!=null&&old>1.3*g.radius&&d<=1.3*g.radius&&d>g.radius)alerts.add(g.name+loc(' · Приближение · ')+b.name)
    }
   }
   for(const [key,b] of priorTargets)if(!b.echo&&!targets.has(key))alerts.add(loc('Контакт потерян · ')+b.name);
   for(const [key,r] of priorRadios)if(r.ok&&!radios.get(key)?.ok)alerts.add(loc('Радар или канал недоступен · ')+r.name);
  }
  for(const b of lost)if(b.echo)targets.set(keyOf(b),b);
  priorTargets=targets;priorRadios=radios;priorTime=clock;
  if(alerts.size){
   const stamp=new Date().toLocaleTimeString(languages.culture);
   events=[...[...alerts].map(t=>stamp+' · '+t),...events].slice(0,60);
   if(on('alertsOn'))toast([...alerts][0]+(alerts.size>1?loc(' · ещё ')+(alerts.size-1):''));
   save()
  }
  if(guards.length||$('#guard').open)guardStatus()
 }
 function movingEcho(b){
  return b?.echo?.forecast===true&&!b.members&&b.kind!=='building'&&norm(vector(b))>=.1&&(b.speed==null||b.speed>=.1)
 }
 function overlays(ring){
  if(on('guardOn')){
   for(const g of guards)ring(g,g.radius,'#76d6ff','#56b0ea0a',g.name);
   for(const q of gaps){const p=project(pos(q));if(p)circle(p.x,p.y,2,'#ffb868')}
  }
  const b=on('contactsOn')&&selected?current():null;
  if(movingEcho(b)&&inRange(b)){
   const dt=b.echo.ageMs/1000,v=vector(b),t=Math.min(dt,1800);
   const estimate=point(pos(b).map((p,i)=>p+v[i]*t)),p=project(pos(b)),q=project(pos(estimate));
   if(p&&q){
    c.setLineDash([4,5]);path([[p.x,p.y],[q.x,q.y]],'#ffd486aa');
    ring(estimate,Math.max(10,dt*(2+.2*norm(v))),'#ffd48670','#ffd48609',loc('Прогноз'));
    c.setLineDash([])
   }
  }
  areas()
 }
 // Sites already carry the location and side of every ore-bearing cell.
 // Cache the distinct cells once per snapshot, even when a cell has several ores.
 let areaDetail,areaFilter,areaFloor,oreCells=[];
 function areas(){
  if(!on('areasOn')||data.detail?.id!==selected)return;
  const d=data.detail;
  if(!d.detectorSurvey||!d.sites?.length)return;
  if(areaDetail!==d||areaFilter!==siteFilter||areaFloor!==hideOreBelow){
   const cells=new Map();
   for(const s of mapSites(d.sites))if(!siteFilter||siteFilter===s.name)cells.set(s.x+'|'+s.y+'|'+s.z,s);
   oreCells=[...cells.values()];areaDetail=d;areaFilter=siteFilter;areaFloor=hideOreBelow
  }
  for(const s of oreCells){
   const p=project(pos(s));if(!p||p.x<0||p.y<0||p.x>width||p.y>height)continue;
   const r=Math.min(7,p.k*s.dx*.35);if(r<.6)continue;
   c.fillStyle=s.dirty?'#ff8062cc':'#ffca5588';
   c.fillRect(p.x-r,p.y-r,2*r,2*r)
  }
 }
 function save(){
  if(!world||demo)return;
  lastWrite=Date.now();
  try{localStorage.setItem('orbita.explore.'+world,JSON.stringify({
   guards,events,zones:[...known.values()],contacts:[...contacts.values()],layers:Object.fromEntries(cfg.map(k=>[k,on(k)])),
   distance:num('threatKm'),seconds:num('dangerTime')
  }))}catch{toast(loc('Браузер не сохранил данные разведки'))}
 }
 function reset(){
  if(world)save();
  session=data.sessionKey;world=profileKey(data);stations.clear();look++;tick=0;known.clear();contacts.clear();alarms.clear();
  previous=null;stop=null;ores='';$('#autoLeg').checked=false;
  $('#mineList').replaceChildren();$('#miningOres').replaceChildren();
  for(const id of ['leftGrid','rightGrid','versus','threats','lostContacts','oreHint'])$('#'+id).replaceChildren();
  let saved;
  try{if(world&&!demo)saved=JSON.parse(localStorage.getItem('orbita.explore.'+world))}catch{}
  guards=saved?.guards||[];events=saved?.events||[];priorRadios=priorTargets=null;endGuard();guardStatus();
  if(guards.some(g=>!g.id)){
   for(const g of guards)g.id??=crypto.randomUUID();
   if(!demo&&world)try{localStorage.setItem('orbita.explore.'+world,JSON.stringify({...saved,guards}))}catch{}
  }
  // Import only display preferences from the shared pre-radar profile.
  let prefs=saved;
  try{if(!prefs&&world&&!demo)prefs=JSON.parse(localStorage.getItem('orbita.explore.'+data.worldKey))}catch{}
  for(const id of cfg)$('#'+id).checked=prefs?.layers?.[id]??$('#'+id).defaultChecked;
  $('#threatKm').value=prefs?.distance??5;$('#dangerTime').value=prefs?.seconds??60;
  for(const zone of saved?.zones||[])known.set(zone.key,zone);
  if(data.gameMs==null)for(const b of saved?.contacts||[])if(b.blocks>5)contacts.set(b.key,b)
 }
 function explored(){
  const radius=adminActive()?data.limits?.scanMeters:0;
  if(player&&connected&&radius>0){
   const key=[radius,...pos(player).map(x=>Math.round(x/radius*2))].join('/');
   if(!known.has(key))known.set(key,{key,...point(pos(player)),radius});
   if(known.size>4000)known.delete(known.keys().next().value)
  }
  sampled=bodies.filter(b=>b.kind==='asteroid'&&b.ore&&!b.stale);
  $('#explored').textContent=!adminActive()?loc('Астероидов с замерами · ')+sampled.length+loc('. Обследованные участки видны при выборе объекта.'):loc('Позиций сканера · ')+known.size+loc(' / замеров · ')+sampled.length+loc('. Круги показывают охват при открытой карте, без гарантии полного сканирования.')
 }
 function depletion(b){
  if(b.ore?.missingMaterials)return null;
  const total=b.ore?.initialVolume??b.previous?.at(-1)?.volume;
  return total>0&&Number.isFinite(b.ore?.volume)&&!b.stale?Math.max(0,Math.min(100,100*(1-b.ore.volume/total))):null
 }
 function depleted(b){return depletion(b)>=99}
 function pickOres(){
  // Mining routes have their own minimum volume, independent of display filters.
  const names=[...new Set(sampled.flatMap(b=>(b.ore?.materials||[]).map(m=>m.name)))].sort();
  const key=JSON.stringify([names,data.locatedOres]);
  if(ores===key)return;
  ores=key;
  const unlocated=names.filter(s=>data.locatedOres&&!data.locatedOres.includes(s));
  $('#oreHint').textContent=unlocated.length?loc('Без координат · ')+unlocated.join(', ')+loc('. Старые замеры уточняются при загрузке породы в радиусе сканирования.'):'';
  const selected=new Set(chosen());
  $('#miningOres').replaceChildren(...names.map(s=>{
   const btn=ctl(s,()=>{btn.classList.toggle('on');look++;$('#mineList').replaceChildren()});
   btn.classList.toggle('on',selected.has(s));return btn
  }))
 }
 const chosen=()=>[...document.querySelectorAll('#miningOres .on')].map(b=>b.textContent);
 function prospects(rocks,all,types,min,max){
  const list=[];
  // Divide the measured total of each ore between its detected regions.
  const weight=s=>Math.max(.001,s.dx*s.dy*s.dz);
  for(const b of rocks){
   const sites=all[b.id];
   if(!sites?.length||b.stale||!(b.ore?.volume>0)||depleted(b))continue;
   const totals=new Map(),sizes=new Map();
   for(const row of b.ore?.materials||[])totals.set(row.name,row.value*b.ore.volume/100);
   for(const s of sites)sizes.set(s.name,(sizes.get(s.name)||0)+weight(s));
   for(const s of sites){
    if(types.length&&!types.includes(s.name))continue;
    if(Number.isFinite(max)&&(!Number.isFinite(s.depth)||s.depth>max))continue;
    const amount=s.volume??totals.get(s.name)*weight(s)/sizes.get(s.name);
    if(amount>0&&amount>=min)list.push({...s,rock:b.id,title:b.name,amount})
   }
  }
  return list
 }
 // Shortest open path from the player, visiting one site for each requested ore.
 function optimal(start,candidates,types){
  const count=1<<types.length,dp=Array.from({length:count},()=>new Map());
  dp[0].set(start,{cost:0,path:[]});
  for(let mask=0;mask<count-1;mask++)for(const [from,record] of dp[mask]){
   for(const to of candidates){
    const bit=1<<types.indexOf(to.name);
    if(mask&bit)continue;
    const next=dp[mask|bit],cost=record.cost+range(from,to);
    if(!next.has(to)||cost<next.get(to).cost)next.set(to,{cost,path:record.path.concat(to)})
   }
  }
  return [...dp.at(-1).values()].sort((a,b)=>a.cost-b.cost)[0]
 }
 async function search(plan){
  const list=$('#mineList'),types=chosen(),id=++look;
  const tell=t=>list.replaceChildren(note(t));
  if(!player)return tell(loc('Нет позиции игрока.'));
  if(!$('#minVolume').checkValidity()||!$('#maxDepth').checkValidity())return tell(loc('Проверьте объём и глубину.'));
  if(plan&&(!types.length||types.length>6))return tell(loc('Выберите от 1 до 6 видов руды.'));
  tell(loc('Сверяю координаты залежей…'));
  try{
   const res=demo?{sessionKey:session,sites:Object.fromEntries(Object.entries(demo.details).map(([k,v])=>[k,v.sites]))}:
    await (await fetch('/api/deposits')).json();
   if(look!==id)return;
   if(res.sessionKey!==session||res.revision!=null&&res.revision!==data.mode?.revision||!player||!res.sites)throw Error();
   const matches=prospects(sampled,res.sites,types,num('minVolume'),num('maxDepth')).sort(nearestFirst);
   const missing=types.filter(type=>!matches.some(s=>s.name===type));
   const unknown=missing.filter(t=>data.locatedOres&&!data.locatedOres.includes(t));
   if(unknown.length&&(plan||!matches.length))return tell(loc('Есть данные о составе, координат залежей пока нет · ')+unknown.join(', '));
   if(plan&&missing.length)return tell(loc('Нет подходящей залежи · ')+missing.join(', '));
   if(!matches.length)return tell(loc('Нет подходящих замеров с координатами. Проверьте ограничения или выполните повторный скан.'));
   let show=matches.slice(0,16);
   if(plan){
    const pool=types.flatMap(t=>matches.filter(s=>s.name===t).slice(0,10));
    const best=optimal(player,pool,types);show=best.path;
    tell(loc('Путь · ')+lengthText(best.cost)+loc(' · кратчайший среди 10 ближайших зон каждого вида. Точки ведут к центрам залежей.'));
    list.append(ctl(loc('Загрузить маршрут'),()=>expedition.mining(show.map(destination))))
   }else tell(loc('Найдено · ')+matches.length+loc(' · по расстоянию от вас'));
   for(const s of show){
    const depth=s.depth==null?loc('глубина неизвестна'):(s.depth<=5?loc('поверхностная'):s.depth<=20?loc('неглубокая'):loc('глубокая'))+' · ≈ '+lengthText(s.depth);
    const entry=ctl(s.name+' · '+lengthText(dist(s))+' · '+s.title,()=>{
     const b=bodies.find(b=>b.id===s.rock);
     if(!b)return;
     if(!inRange(b)){toast(loc('За пределами прорисовки. Увеличьте дальность.'));return}
     select(b,true);near(b)
    });
    entry.append(el('small','≈ '+fmt(s.amount,2)+loc(' м³ · ')+depth+(s.volume==null?loc(' · по габаритам'):'')));
    const row=el('div',null,'mineEntry');row.append(entry,ctl('+',()=>expedition.append(destination(s),'route')));list.append(row)
   }
  }catch{if(look===id)tell(loc('Не удалось прочитать залежи текущего мира.'))}
 }
 const destination=s=>({...point(pos(s)),name:s.title+' · '+s.name});
 function flight(){
  const s=player?.piloted&&canInspect(player)?(data.detail?.id===player.id?data.detail.systems:null)??data.fleet?.[player.id]:null;
  if(!s||!s.thrust||!s.brake||s.partial||!player.forward||!player.up||data.time-s.time>25000||s.physical?.anchored)return null;
  const mass=s.physical?.mass??(s.linked>1?s.linkedMass:s.mass);
  if(!(mass>0))return null;
  return {mass,s,f:player.forward,u:player.up}
 }
 function acceleration(info,v,brake=false){
  if(!info||norm(v)<1e-8)return null;
  const {mass,s,f,u}=info,d=unit(v);
  const right=[f[1]*u[2]-f[2]*u[1],f[2]*u[0]-f[0]*u[2],f[0]*u[1]-f[1]*u[0]];
  const values=brake?s.brake:s.thrust;
  let a=Infinity;
  for(const [axis,cos] of [dot(d,f),-dot(d,right),dot(d,u)].entries()){
   if(Math.abs(cos)<1e-5)continue;
   const i=axis*2+Number((cos<0)!==brake);
   a=Math.min(a,values[i]/mass/Math.abs(cos))
  }
  return Number.isFinite(a)&&a>0?a:null
 }
 function brake(info,v,from){
  const dec=acceleration(info,v,true);
  if(!dec)return null;
  const seconds=norm(v)/dec;
  return {distance:norm(v)*seconds/2,seconds,to:point(pos(from).map((x,i)=>x+v[i]*seconds/2))}
 }
 function leg(d,cruise,a,b,initial=0){
  if(!d)return 0;
  if(!(cruise>0&&a>0&&b>0)||initial*initial>2*b*d)return null;
  if(initial>cruise)return (initial-cruise)/b+(d-initial*initial/(2*b))/cruise+cruise/b;
  const peak=Math.min(cruise,Math.sqrt((2*d*a*b+initial*initial*b)/(a+b)));
  const flat=Math.max(0,d-(peak*peak-initial*initial)/(2*a)-peak*peak/(2*b));
  return (peak-initial)/a+flat/peak+peak/b
 }
 function travel(from,to,cruise,first){
  const info=flight();
  if(!from||!cruise)return null;
  const d=range(to,from);
  if(!on('useForces')||!info)return d/cruise;
  let dir=diff(to,from),initial=0,delay=0;
  if(first&&norm(vector(from))>.05){
   const v=vector(from);
   if(dot(unit(v),unit(dir))>.999&&stop&&stop.distance<=d)initial=norm(v);
   else if(stop){dir=diff(to,stop.to);delay=stop.seconds}
   else return null
  }
  const t=leg(norm(dir),cruise,acceleration(info,dir),acceleration(info,dir,true),initial);
  return t==null?null:t+delay
 }
 function advance(route){
  const b=route[0],limit=num('arrivalRadius');
  if(!player||!connected||!b||!on('autoLeg')||!$('#arrivalRadius').checkValidity()||!(limit>0)){previous=null;return false}
  let arrived=range(b,player)<=limit;
  if(previous?.b===b&&data.time>previous.time){
   const r=diff(player,b),dr=sub(r,previous.r),dt=(data.time-previous.time)/1000;
   const t=Math.max(0,Math.min(1,-dot(previous.r,dr)/(dot(dr,dr)||1)));
   if(dt<=5&&norm(dr)<=dt*(norm(vector(player))+100)+10&&norm(previous.r.map((x,i)=>x+dr[i]*t))<=limit)arrived=true
  }
  previous={b,r:diff(player,b),time:data.time};
  if(!arrived)return false;
  previous=null;route.shift();toast(loc('Этап пройден · ')+b.name);return true
 }
 function impact(r,v,radius){
  const a=dot(v,v),b=dot(r,v),c=dot(r,r)-radius*radius;
  if(c<=0||a<.01||b>=0)return null;
  const disc=b*b-a*c;
  return disc>=0?c/(-b+Math.sqrt(disc)):null
 }
 function score(r){return r?Math.round(2*r.guns+4*r.operational+4*r.loaded+Math.min(20,r.range/500)):null}
 function tactical(){
  const now=Date.now(),alarm=new Set(),danger=num('dangerTime'),enemy=num('threatKm')*1000;
  risks=[];seen=[];ships=bodies.filter(b=>isGrid(b)&&!b.echo);
  const live=new Set();
  for(const b of ships){
   if(b.relation!=='hostile'){
    contacts.delete(session+'/'+b.id);continue
   }
   const key=session+'/'+b.id;
   live.add(key);
   if(b.blocks<=5)contacts.delete(key);
   else if(connected&&data.gameMs==null)contacts.set(key,{key,...point(pos(b)),name:b.name,blocks:b.blocks,time:now});
   if(enemy>0&&player&&dist(b)<=enemy)seen.push(b)
  }
  for(const [k,b] of contacts)if(now-b.time>3600000)contacts.delete(k);
  while(contacts.size>500)contacts.delete(contacts.keys().next().value);
  lost=data.gameMs!=null?bodies.filter(b=>b.echo).sort((a,b)=>a.echo.ageMs-b.echo.ageMs):[...contacts.values()].filter(b=>!live.has(b.key)).sort((a,b)=>b.time-a.time);
  if(player&&connected&&on('collisionOn')&&danger>0&&danger<=600){
   const hull=b=>canInspect(b)&&b.radar?.hull||(b.size?Math.hypot(b.size.x,b.size.y,b.size.z)/2:b.radius||1);
   const v=vector(player),size=hull(player);
   for(const b of bodies){
    if(b===player||b.lastSeen||(!isGrid(b)&&b.kind!=='asteroid'))continue;
    const t=impact(diff(b,player),sub(vector(b),v),size+hull(b));
    if(t!=null&&t<=danger)risks.push({b,t,q:point(pos(player).map((x,i)=>x+v[i]*t))})
   }
   risks.sort((a,b)=>a.t-b.t)
  }
  seen.sort(nearestFirst);
  let message='';
  for(const b of seen){const key='h'+b.id;alarm.add(key);if(!message&&!alarms.has(key))message=loc('Враждебный контакт · ')+b.name+' · '+lengthText(dist(b))}
  for(const risk of risks)alarm.add('r'+risk.b.id);
  if(risks.length&&!alarms.has('r'+risks[0].b.id))message=loc('Риск столкновения · ')+risks[0].b.name+' · '+fmt(risks[0].t)+loc(' с');
  if(message&&connected&&!demo)toast(message);
  alarms=alarm;
  const badge=$('#dangerBadge');badge.hidden=!alarm.size;
  badge.textContent=risks.length?loc('Столкновение? ')+fmt(risks[0].t)+loc(' с'):loc('Враги · ')+seen.length
 }
 function compare(){
  const radar=id=>ships.find(b=>b.id===+value(id)&&canInspect(b))?.radar;
  const a=radar('leftGrid'),b=radar('rightGrid');
  const area=$('#versus');area.replaceChildren();
  for(const [key,read] of [[loc('Готовность, баллы'),score],[loc('Орудия'),r=>r.guns],[loc('В работе'),r=>r.operational],[loc('Заряжены'),r=>r.loaded],
   [loc('Дальность'),r=>r.range?lengthText(r.range):'—'],[loc('Детектор'),r=>r.detector?lengthText(r.detector):'—']])
   area.append(el('span',key),el('b',a?read(a):'—'),el('b',b?read(b):'—'));
  if(a?.partial||b?.partial)area.append(note(loc('Данные неполные')))
 }
 function showThreats(){
  const options=ships.filter(canInspect).sort(nearestFirst);
  for(const id of ['leftGrid','rightGrid']){
   const s=$('#'+id),old=s.value;
   if(document.activeElement===s&&[...s.options].every(o=>options.some(b=>b.id===+o.value)))continue;
   s.replaceChildren(...options.map(b=>new Option(name(b),b.id)));
   const fallback=id==='leftGrid'?(player?.piloted&&canInspect(player)?player:options[0]):(options.find(b=>b.relation==='hostile')||options[1]);
   s.value=options.some(b=>String(b.id)===old)?old:String(fallback?.id||'')
  }
  compare();
  const list=$('#threats');list.replaceChildren();
  for(const {b,t} of risks.slice(0,4))list.append(ctl(loc('Риск · ')+b.name+' · '+fmt(t)+loc(' с'),()=>select(b,true)));
  for(const b of seen.slice(0,4))list.append(ctl(loc('Враг · ')+b.name+' · '+lengthText(dist(b)),()=>select(b,true)));
  if(!list.children.length)list.append(note(loc('Активных предупреждений нет')));
  $('#lostContacts').replaceChildren(...lost.slice(0,20).map(b=>ctl(b.name+' · '+fmt((b.echo?.ageMs??(Date.now()-b.time))/60000)+loc(' мин назад'),()=>{
   center=pos(b);follow=0;if(b.echo)select(b);draw()
  })));
  if(!lost.length)$('#lostContacts').append(note(loc('Нет потерянных целей')))
 }
 function update(route){
  if(world!==profileKey(data)||session!==data.sessionKey)reset();
  network();
  // The mode can change between two simulation snapshots.
  if(revision!==data.mode?.revision){
   revision=data.mode?.revision;
   if(data.time===tick){tactical();stop=player?brake(flight(),vector(player),player):null}
  }
  if(data.time!==tick){
   tick=data.time;explored();tactical();guardTick();
   stop=player?brake(flight(),vector(player),player):null;
   if(Date.now()-lastWrite>15000)save();
   return advance(route)
  }
  return false
 }
 function refresh(tab){
  if(tab==='mines')pickOres();
  if(tab==='tactical')showThreats();
  if(tab==='route'){
   const info=flight();
   const systems=canInspect(player)?(data.detail?.id===player.id?data.detail?.systems:null)??data.fleet?.[player.id]:null;
   const reason=systems?.physical?.anchored?loc('Корабль связан со станцией. '):loc('Нет полных данных тяги. ');
   const desc=info&&on('useForces')?loc('Тяга по текущим осям · ')+fmt(info.mass,0)+loc(' кг. Остановка в каждой точке, без внешних сил.'):
    (on('useForces')?reason:'')+loc('Оценка по плановой скорости.');
   $('#flightNote').textContent=desc+(stop?loc(' Торможение · ')+lengthText(stop.distance)+loc(' за ')+fmt(stop.seconds)+loc(' с.'):'')
  }
 }
 function card(box,b){
  if(b.members)return;
  if(b.contact){
   const labels=b.contact.sources.map(k=>k==='personal'?loc('Личный обзор'):k==='detector'?loc('Детектор руды'):stations.get(k)?.name||loc('Радар'));
   box.append(el('div',loc('Обнаружение · ')+new Date(b.contact.time).toLocaleTimeString(languages.culture),'section'));
   for(const label of labels)box.append(note(label));
  }
  const loss=depletion(b);
  if(loss!==null)box.append(note(loc('Выработка с первого замера · ≈ ')+fmt(loss)+' %'+(depleted(b)?loc(' · Истощён'):'')));
  if(!b.stale&&!b.ore?.missingMaterials&&b.ore?.originalOres&&Number.isFinite(b.ore.volume)){
   const empty=b.ore.originalOres.filter(m=>{
    const v=b.ore.materials?.find(row=>row.name===m.name)?.value??0;
    return m.value>0&&v*b.ore.volume<=m.value
   });
   if(empty.length)box.append(note(loc('Вероятно истощены · ')+empty.map(m=>m.name).join(', ')))
  }
  if(b.gravity)box.append(note(loc('Гравитация · ')+lengthText(b.gravity)+loc(' от центра')));
  if(canInspect(b)&&b.radar){
   const r=b.radar;
   box.append(note(loc('Боевая готовность · ')+score(r)+loc(' балл.  /  ')+r.loaded+loc(' из ')+r.guns+loc(' заряжено')+
    (r.range?loc(' · дальность ')+lengthText(r.range):'')+(r.detector?loc(' · детектор ')+lengthText(r.detector):'')+(r.partial?loc(' · неполные данные'):'')))
  }
 }
 function paint(){
  c.save();c.font='12px "Segoe UI"';c.textAlign='center';c.lineWidth=1.5;
  function ring(b,r,color,fill=null,label=''){
   const p=project(pos(b));if(!p||!(r>0))return;
   const size=Math.max(2,p.k*r);
   if(size>1e6||p.x+size<0||p.y+size<0||p.x-size>width||p.y-size>height)return;
   circle(p.x,p.y,size,fill,color);
   if(label&&size>14){c.fillStyle=color;c.fillText(label,p.x,p.y-size-5)}
  }
  overlays(ring);
  if(on('ewOn'))for(const b of ships)if(b.relation==='own'&&b.exposure>0){
   c.setLineDash([6,4]);ring(b,b.signalRadius,'#d9a6ff',null,loc('Излучение'));c.setLineDash([]);
   ring(b,b.exposure,'#ff887d','#ff887d0c',loc('Захват'))
  }
  if(on('networkOn')&&connected){
   const observer=data.bodies.find(b=>b.kind==='player')||player;
   if(observer)ring(observer,1000,'#72dfce','#72dfce15',loc('Личный обзор'));
   for(const {a,radius} of stations.values()){
    if(!a.ready||a.uplink===false||!pos(a).every(Number.isFinite))continue;
    const color='#54e49c';
    ring(a,radius,color,color+'17',(a.settings.mode==='active'?loc('Акт. '):loc('Пасс. '))+a.settings.km+loc(' км'));
    const p=project(pos(a));if(p)circle(p.x,p.y,18,null,color)
   }
  }
  if(on('coverage')){
   const used=new Set();
   for(const b of [...known.values(),...sampled]){
    const p=project(pos(b));if(!p)continue;
    const key=Math.floor(p.x/9)+'/'+Math.floor(p.y/9);
    if(used.has(key))continue;
    used.add(key);ring(b,b.radius||1,'#5dcdcd65','#57dbc31e')
   }
  }
  if(on('gravityOn'))for(const b of bodies)if(b.gravity)ring(b,b.gravity,'#bc97fa','#805ec117',b.name+loc(' · гравитация'));
  for(const b of ships){
   const r=b.radar;if(!r||!canInspect(b)||!inRange(b))continue;
   if(on('weaponsOn')&&r.range)ring(b,r.range,b.relation==='hostile'?'#ff7869':'#ffce74',null,lengthText(r.range));
   if(on('radarOn')){
    c.setLineDash([5,4]);
    for(const a of b.detectors||[])ring(a,a.range,a.working&&a.connected?'#58ddd8':'#938c90',null,lengthText(a.range));
    if(!b.detectors&&r.detector)ring(b,r.detector,'#58ddd8',null,lengthText(r.detector));
    c.setLineDash([])
   }
  }
  if(data.gameMs==null&&on('contactsOn'))for(const b of lost){
   if(b.echo)continue;
   const p=project(pos(b));if(!p)continue;
   c.strokeStyle=c.fillStyle='#f28d85';c.setLineDash([3,3]);circle(p.x,p.y,9,null,c.strokeStyle);c.setLineDash([]);
   c.fillText('⌚ '+b.name,p.x,p.y-13)
  }
  function line(b,col,text){
   const p=project(pos(player)),q=project(pos(b));if(!p||!q)return;
   c.setLineDash([6,4]);path([[p.x,p.y],[q.x,q.y]],col);c.setLineDash([]);circle(q.x,q.y,6,'#0b1423',col);
   c.fillStyle=col;c.fillText(text,q.x,q.y+20)
  }
  if(player&&stop&&on('brakeOn'))line(stop.to,'#90f5d2',loc('Стоп · ')+lengthText(stop.distance));
  if(player&&on('collisionOn'))for(const e of risks.slice(0,3))line(e.q,'#ff8979',loc('Риск · ')+fmt(e.t)+loc(' с'));
  c.restore()
 }
 function init(){
  configure();
  $('#findVein').onclick=()=>search(false);$('#planMine').onclick=()=>search(true);
  for(const id of ['minVolume','maxDepth'])$('#'+id).oninput=()=>{look++;$('#mineList').replaceChildren()};
  for(const id of [...cfg,'dangerTime','threatKm'])$('#'+id).onchange=()=>{
   if(!$('#'+id).checkValidity()){$('#'+id).value=$('#'+id).defaultValue}
   network();tactical();save();if(id==='contactsOn')filter();else expedition.refresh()
  };
  $('#leftGrid').onchange=$('#rightGrid').onchange=compare;
  $('#dangerBadge').onclick=()=>expedition.tactical();
  window.addEventListener('pagehide',save)
 }
 return {init,paint,card,update,refresh,travel,depleted,depletion,prospects,optimal,leg,impact,brake,acceleration,advance,movingEcho,zones:()=>guards}
})();
