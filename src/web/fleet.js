'use strict';
const fleet=(()=>{
 const metrics={
  energy:[loc('Заряд'),'%',25,10],hydrogen:[loc('Водород'),'%',20,8],ice:[loc('Лёд'),loc('кг'),0,0],
  free:[loc('Свободно'),'%',10,3],ammo:[loc('Боеприпасы в запасе'),loc('шт.'),0,0],
  minutes:[loc('Автономность'),loc('мин'),15,5]
 };
 const defaults=()=>({pilot:true,events:true,sound:false,notify:false,enemy:0,
  levels:Object.fromEntries(Object.entries(metrics).map(([k,a])=>[k,a.slice(2)]))});
 let config=defaults(),world,session,tab='ships',logs=[],unread=0,dialog,form,audio;
 const watched=new Map(),tracks=new Map(),enemies=new Set();
 let custom=[],editing=null;
 const states=new Map();
 const ruleKey=b=>b.track||session+'/'+b.id;
 const eligible=b=>isGrid(b)&&b.relation==='own'&&!b.echo&&canInspect(b);
 function withinLimit(target,exclude=null){
  const used=new Set(custom.filter(r=>r!==exclude&&r.on&&r.when!=='enemy').map(r=>r.target));
  for(const id of watched.keys()){
   const b=bodies.find(o=>o.id===id);used.add(b?ruleKey(b):session+'/'+id)
  }
  used.add(target);
  if(used.size<=8)return true;
  toast(loc('Можно выбрать до восьми конструкций'));return false
 }
 function extraIds(ids){
  const wanted=new Set(custom.filter(r=>r.on&&r.when!=='enemy').map(r=>r.target));
  if(wanted.size)for(const b of bodies)if(ids.size<9&&eligible(b)&&wanted.has(ruleKey(b)))ids.add(b.id)
 }
 const percent=r=>r?.capacity>0?Math.max(0,Math.min(100,r.value/r.capacity*100)):null;
 function number(v,u='',d=1){
  if(!Number.isFinite(v))return '—';
  if(u==='%'){
   if(v>99.9&&v<100)return '>99,9 %';
   if(v>0&&v<.1)return '<0,1 %';
   return fmt(v,1)+' %'
  }
  return fmt(v,d)+(u?' '+u:'')
 }
 const age=t=>demo?0:Math.max(0,Math.round((Date.now()-t)/1000));
 const fresh=s=>s&&!s.partial&&age(s.time)<=25;
 const kg=v=>v>=10000?number(v/1000,loc('т'),2):number(v,loc('кг'));
 const duration=v=>!Number.isFinite(v)?'—':v<1?loc('< 1 мин'):v<60?number(v,loc('мин'),0):number(v/60,loc('ч'),1);
 function watchedIds(){
  const ids=new Set(watched.keys());
  if(config.pilot&&player?.piloted&&canInspect(player))ids.add(player.id);
  return ids
 }
 function query(){
  const targets=watchedIds();
  if(player?.piloted&&($('#useForces').checked||$('#brakeOn').checked))targets.add(player.id);
  extraIds(targets);
  const ids=[...targets].filter(id=>bodies.some(b=>b.id===id&&canInspect(b)));
  return ids.length?'&watch='+ids.join(','):''
 }
 function persist(){
  if(!world||demo)return;
  try{
   localStorage.setItem('orbita.alerts.'+world,JSON.stringify({config,logs,custom}));
   sessionStorage.setItem('orbita.fleet.'+world,JSON.stringify({session,ships:[...watched]}))
  }catch{toast(loc('Не удалось записать настройки флота'))}
 }
 function reset(next){
  custom=[];states.clear();editing=null;$('#customAlerts').reset();
  dialog.close();tracks.clear();watched.clear();enemies.clear();unread=0;logs=[];config=defaults();
  world=profileKey(next);session=next.sessionKey;
  if(!world||demo)return;
  try{
   const saved=JSON.parse(localStorage.getItem('orbita.alerts.'+world));
   if(Array.isArray(saved?.custom))custom=saved.custom.filter(r=>r&&typeof r.text==='string'&&typeof r.target==='string'&&
    ['enemy','energy','ice','dock'].includes(r.when)&&typeof r.id==='string').slice(0,32);
   if(!saved){
    const old=JSON.parse(localStorage.getItem('orbita.alerts.'+next.worldKey));
    if(old?.config)config={...config,...old.config,levels:{...config.levels,...old.config.levels}}
   }
   if(saved?.config){
    config={...config,...saved.config,levels:{...config.levels,...saved.config.levels}};
    logs=(saved.logs||[]).slice(0,100)
   }
   const pins=JSON.parse(sessionStorage.getItem('orbita.fleet.'+world));
   if(session&&pins?.session===session)for(const [id,name] of pins.ships.slice(0,8))watched.set(id,name)
  }catch{config=defaults();logs=[];watched.clear()}
 }
 function unlockSound(){
  if(!config.sound||demo)return;
  try{audio??=new AudioContext();if(audio.state==='suspended')audio.resume().catch(()=>{})}catch{}
 }
 function ring(){
  if(!config.sound||!audio)return;
  try{
   const o=audio.createOscillator(),g=audio.createGain(),t=audio.currentTime;
   o.frequency.value=660;g.gain.setValueAtTime(.035,t);g.gain.exponentialRampToValueAtTime(.0001,t+.24);
   o.connect(g).connect(audio.destination);o.start(t);o.stop(t+.25)
  }catch{}
 }
 function emit(b,text,level=1,customAlert=false){
  const msg=caption(b)+' · '+text;
  const restricted=b.relation!=='own'&&text!==loc('Враждебный контакт');
  logs.unshift({time:Date.now(),msg,level,restricted});if(logs.length>100)logs.pop();
  if(!dialog.open||tab!=='log')unread++;
  toast(msg);persist();if(!customAlert)ring();
  if(!demo&&config.notify&&window.Notification?.permission==='granted'){
   try{new Notification(level===2?loc('Орбита · критично'):loc('Орбита · флот'),{body:msg,silent:true})}catch{}
  }
 }
 // One state per ship and metric. Hysteresis applies to recovery, never to escalation.
 function threshold(t,b,k,value){
  if(!Number.isFinite(value))return;
  const [warn,critical]=config.levels[k],last=t.levels[k]||0;
  const low=n=>n>0&&value<=n,hold=n=>n>0&&value<n+Math.max(1,n*.1);
  const level=low(critical)||last===2&&hold(critical)?2:low(warn)||last>=1&&hold(warn)?1:0;
  if(level>last)emit(b,metrics[k][0]+' · '+number(value,metrics[k][1]),level);
  t.levels[k]=level
 }
 function estimate(samples,key){
  const end=samples.at(-1);
  if(!end?.[key])return null;
  let start=samples.length-1;
  while(start>0&&samples[start-1][key]?.capacity===end[key].capacity)start--;
  const first=samples[start];
  if(samples.length-start<3||end.time-first.time<12000)return null;
  const drop=first[key].value-end[key].value;
  return drop>0?end[key].value*(end.time-first.time)/60000/drop:null
 }
 function flight(s){
  if(!s?.thrust||!(s.mass>0)||s.linked!==1||s.partial)return null;
  if('physical' in s&&(s.physical?.count!==1||s.physical.anchored))return null;
  const up=s.thrust[4]/s.mass;
  return {up,spare:s.thrust[4]/9.80665-s.mass}
 }
 function measure(b,s,monitor){
  let t=tracks.get(b.id);
  if(!fresh(s)){
   if(t){t.gap=true;t.history=[];t.battery=t.fuel=t.oxygen=null}
   return
  }
  if(!t||s.time-t.last.time>25000||t.gap){
   t={levels:t?.levels||{},history:[]};tracks.set(b.id,t)
  }
  if(t.last&&s.time<=t.last.time&&(!monitor||t.monitor))return;
  const prev=t.monitor&&monitor?t.last:null;
  if(s.time!==t.last?.time){
   if(t.last&&(s.energy?.capacity!==t.last.energy?.capacity||s.hydrogen?.capacity!==t.last.hydrogen?.capacity||
    s.linked!==t.last.linked||s.physical?.count!==t.last.physical?.count||s.physical?.anchored!==t.last.physical?.anchored))t.history=[];
   t.history.push({time:s.time,energy:s.energy,hydrogen:s.hydrogen,oxygen:s.oxygen});
   t.history=t.history.filter(p=>s.time-p.time<=120000).slice(-24)
  }
  t.last=s;t.monitor=monitor;
  t.battery=estimate(t.history,'energy');t.fuel=estimate(t.history,'hydrogen');
  t.oxygen=estimate(t.history,'oxygen');
  if(!monitor)return;
  const reserve=s.reachable&&!s.unlimited?s.reachable.reduce((n,r)=>n+r.value,0):null;
  const values={energy:percent(s.energy),hydrogen:percent(s.hydrogen),ice:s.capacity>0?s.ice:null,
   free:s.capacity>0?Math.max(0,100-100*s.cargo/s.capacity):null,ammo:reserve,
   minutes:Math.min(t.battery??Infinity,t.fuel??Infinity)};
  for(const [k,v] of Object.entries(values))threshold(t,b,k,v);
  if(!config.events||!prev)return;
  if(s.damaged>prev.damaged)emit(b,loc('Повреждено блоков · ')+s.damaged);
  if(s.blocks<prev.blocks)emit(b,loc('Потеря блоков · ')+(prev.blocks-s.blocks));
  if(s.physical&&prev.physical&&s.physical.count<prev.physical.count)
   emit(b,loc('Конструкций в физической связке стало меньше · ')+s.physical.count);
  else if(s.linked!=null&&prev.linked!=null&&s.linked<prev.linked)
   emit(b,loc('Конструкций в сети терминала стало меньше · ')+s.linked);
  if(b.kind==='ship'&&flight(prev)?.spare>=0&&flight(s)?.spare<0)emit(b,loc('Тяги вверх недостаточно для 1 g'),2)
 }
 function update(next,stale){
  if(profileKey(next)!==world||next.sessionKey!==session)reset(next);
  const grids=new Map(bodies.filter(isGrid).map(b=>[b.id,b]));
  if(!adminActive()){
   for(const id of tracks.keys())if(!canInspect(grids.get(id)))tracks.delete(id);
   for(const id of watched.keys())if(grids.has(id)&&!canInspect(grids.get(id)))watched.delete(id)
  }
  if(stale){for(const t of tracks.values())t.gap=true;badge();if(dialog.open&&tab!=='rules'&&tab!=='custom')render();return}
  const active=watchedIds();
  const samples=new Map();
  for(const d of [next.detail,...(next.members||[])])if(d?.systems)samples.set(d.id,d.systems);
  for(const [id,s] of Object.entries(next.fleet||{}))samples.set(+id,s);
  if(!demo&&world&&custom.length)checkRules(grids,samples);
  for(const [id,t] of tracks){
   if(!active.has(id)&&!samples.has(id)){tracks.delete(id);continue}
   if(!grids.has(id)||age(t.last.time)>25)t.gap=true
  }
  for(const [id,s] of samples){
   const b=grids.get(id);
   if(canInspect(b)&&(active.has(id)||next.detail?.id===id))measure(b,s,active.has(id))
  }
  if(config.enemy>0&&player){
   for(const b of grids.values()){
    if(b.echo||b.relation!=='hostile')continue;
    if(dist(b)>config.enemy*1100)enemies.delete(b.id);
    if(dist(b)<=config.enemy*1000&&!enemies.has(b.id)){enemies.add(b.id);emit(b,loc('Враждебный контакт'),2)}
   }
  }
  badge();if(dialog.open&&tab!=='rules'&&tab!=='custom')render()
 }
 function badge(){
  $('#openFleet span').textContent=unread?'+'+unread:watchedIds().size||'';
  $('#openFleet').classList.toggle('alarm',unread>0)
 }
 function toggle(id,name){
  if(watched.has(id))watched.delete(id);
  else if(watched.size>=8){toast(loc('Можно выбрать до восьми конструкций'));return}
  else{
   const b=bodies.find(o=>o.id===id);
   if(!b||!withinLimit(ruleKey(b)))return;
   watched.set(id,name)
  }
  tracks.delete(id);persist();badge();showInfo();pollSoon();
  if(demo)update({...data,fleet:Object.fromEntries([...watched.keys()].map(id=>[id,demo.details[id]?.systems]))},false);
  if(dialog.open)render()
 }
 function button(text,fn,cls=''){
  const btn=el('button',text,cls);btn.type='button';btn.onclick=fn;return btn
 }
 function section(box,title,id,opened=false){
  const details=el('details'),key='fleet/'+id+'/'+title;
  details.open=openSections.get(key)??opened;
  details.ontoggle=()=>{if(details.isConnected)openSections.set(key,details.open)};
  details.append(el('summary',title));box.append(details);return details
 }
 function line(box,name,value){
  const r=el('div',null,'line');r.append(el('span',name),el('b',value));box.append(r)
 }
 function bar(box,name,value,limit,unit){
  const ratio=percent({value,capacity:limit});
  const row=el('div',null,'reading');
  line(row,name,number(ratio,'%'));
  const meter=el('progress');meter.max=100;meter.value=ratio;meter.className=ratio<=10?'bad':ratio<=25?'warn':'';
  row.append(meter,el('div',number(value,'',2)+' / '+number(limit,unit,2),'note'));box.append(row)
 }
 function ammunition(arm,s){
  line(arm,loc('Заряжено всего'),s.unlimited?'∞':number(s.loaded,loc('ед.'),0));
  if(!s.ammo?.length){
   if(s.reachable?.length)for(const r of s.reachable)line(arm,r.name,number(r.value,loc('шт.')));
   else line(arm,loc('Доступный запас'),s.reachable?'0':'—');
   return
  }
  for(const a of s.ammo){
   const box=el('div',null,'ammoType');
   const title=el('strong',a.name);
   title.title=a.item;box.append(title);
   line(box,loc('Заряжено'),a.unlimited?'∞':number(a.loaded,loc('ед.'),0));
   line(box,loc('В запасе на борту'),number(a.onBoard,loc('шт.')));
   line(box,loc('Доступно орудиям'),number(a.available,loc('шт.')));
   if(a.external>0){
    line(box,loc('С этого корабля'),number(a.local,loc('шт.')));
    line(box,loc('Из других конструкций'),number(a.external,loc('шт.')))
   }
   line(box,a.paths?.length?loc('Вне автоподачи'):loc('Недоступно на борту'),number(a.unreachable,loc('шт.')));
   if(a.unreachable>0)box.lastChild.classList.add('blockedAmmo');
   if(a.paths?.length){
    const routed=a.paths.reduce((sum,p)=>sum+(p.connected===true?p.amount:0),0);
    if(routed>0)line(box,loc('Из них с путём до орудий'),number(routed,loc('шт.')));
    for(const path of a.paths){
     const row=el('div',null,'note');
     row.append(el('div',path.container),el('div',number(path.amount,loc('шт.'))+' · '+path.reason));
     box.append(row)
    }
    if(a.paths.reduce((sum,p)=>sum+p.amount,0)<a.unreachable)box.append(el('div',loc('Показана часть маршрутов.'),'note'))
   }
   arm.append(box)
  }
  if(s.untypedLoaded>0)line(arm,loc('Заряжено без типа'),number(s.untypedLoaded,loc('ед.'),0));
  arm.append(el('div',loc('Заряд указан в единицах оружия. Запас — отдельные предметы. Достаточно доступа хотя бы одного совместимого орудия. Прочерк означает, что данных нет.'),'note'))
 }
 function card(box,b,s){
  const pin=watched.has(b.id);
  box.append(button(pin?loc('Убрать из наблюдения'):loc('Наблюдать за объектом'),()=>toggle(b.id,b.name),'watchBtn'));
  if(b.piloted&&config.pilot)box.append(el('div',loc('Наблюдение включено на время пилотирования'),'note'));
  if(!s){box.append(el('div',loc('Ожидание свежего замера'),'note'));return}
  const t=tracks.get(b.id);
  const res=section(box,loc('Ресурсы и состояние'),b.id,true);
  if(s.partial||age(s.time)>25)res.append(el('div',s.partial?loc('Неполный замер'):loc('Устаревший замер'),'caution'));
  const sign=n=>n>0?'+':'';
  if(s.energy){
   bar(res,loc('Накопители × ')+s.energy.count,s.energy.value,s.energy.capacity,loc('кВт·ч'));
   if(s.energySources?.length){
    const sources=section(res,loc('Состав накопителей'),b.id);
    for(const item of s.energySources)line(sources,item.name,'× '+item.value);
    sources.append(el('div',loc('Включены все электрические накопители, в том числе модовые. Часть энергии может быть зарезервирована самим блоком.'),'note'))
   }
   line(res,loc('Поток энергии'),sign(s.energy.flow)+number(s.energy.flow,loc('кВт'),2));
   line(res,loc('До разряда'),duration(t?.battery))
  }else line(res,loc('Накопители'),'—');
  line(res,loc('Выработка на борту'),number(s.generatedKw,loc('кВт')));
  line(res,loc('Доступно в сети'),number(s.availableKw,loc('кВт')));
  line(res,loc('Потребление сети'),number(s.consumedKw,loc('кВт')));
  function gas(name,symbol,tanks,minutes,production){
   if(tanks){
    bar(res,name+' × '+tanks.count,tanks.value,tanks.capacity,loc('л'));
    line(res,loc('Поток ')+symbol,sign(tanks.flow)+number(tanks.flow,loc('л/с'),2));
    line(res,loc('До опустошения'),duration(minutes))
   }else line(res,name,'—');
   if(production!=null)line(res,loc('Выработка ')+symbol,number(production,loc('л/с'),2))
  }
  gas(loc('Водород'),'H₂',s.hydrogen,t?.fuel,s.producedH2);
  gas(loc('Кислород'),'O₂',s.oxygen,t?.oxygen,s.producedO2);
  if(s.capacity>0)bar(res,loc('Инвентари'),s.cargo,s.capacity,loc('кг'));
  else line(res,loc('В инвентарях'),kg(s.cargo));
  line(res,loc('Лёд'),kg(s.ice));line(res,loc('Повреждено'),s.damaged);line(res,loc('Недостроено'),s.unfinished);
  res.append(el('div',loc('Прогноз по убыли за последние 2 мин. Нужны минимум три замера.'),'note'));
  const mass=section(box,loc('Масса и движение'),b.id);
  line(mass,loc('Габариты, м'),s.size.map(n=>fmt(n,2)).join(' × '));
  line(mass,loc('С грузом'),kg(s.mass));line(mass,loc('Сухая масса блоков'),kg(s.emptyMass));
  line(mass,loc('В сети терминала'),s.linked??'—');
  if(s.linked>1)line(mass,loc('Масса сети терминала'),kg(s.linkedMass));
  const group=s.physical;
  if(group){
   line(mass,loc('В физической связке'),group.count);
   if(group.count>1)line(mass,loc('Масса связки'),kg(group.mass));
   if(group.anchored)mass.append(el('div',loc('Есть статическое крепление'),'caution'));
   if(group.outsideTerminal?.length){
    const extra=section(mass,loc('Вне сети терминала · ')+group.outsideTerminal.length,b.id,true);
    for(const name of group.outsideTerminal)extra.append(el('div',name,'note'))
   }
   if(group.terminalOnly>0)line(mass,loc('Только в сети терминала'),group.terminalOnly)
  }else if('physical' in s)line(mass,loc('Физическая связка'),loc('Нет данных'));
  if(b.kind==='ship'){
   const f=flight(s);
   if(s.thrust){
    const table=el('div',null,'forces');
    const add=(...cells)=>cells.forEach(v=>table.append(el('span',v)));
    add(loc('Ось'),loc('кН'),loc('м/с²'),loc('Стоп, м'));
    [loc('Вперёд'),loc('Назад'),loc('Влево'),loc('Вправо'),loc('Вверх'),loc('Вниз')].forEach((key,i)=>{
     const a=f?s.thrust[i]/s.mass:null,braking=f&&s.brake?.[i^1]/s.mass;
     const stop=braking>0&&Number.isFinite(b.speed)?b.speed*b.speed/(2*braking):null;
     add(key,number(s.thrust[i]/1000,'',2),number(a,'',2),number(stop,'',1))
    });
    mass.append(table);
    if(f){
     line(mass,loc('Предел вверх'),number(f.up/9.80665,'g',2));
     line(mass,f.spare>=0?loc('Запас при 1 g'):loc('Перегруз при 1 g'),kg(Math.abs(f.spare)))
    }
    mass.append(el('div',f?loc('Оси сетки. Тормозной путь для текущей скорости вдоль оси в вакууме без гравитации.'):loc('Ускорение и тормозной путь доступны для свободного одиночного корабля с полными данными.'),'note'))
   }else line(mass,loc('Тяга'),'—')
  }
  if(s.weapons||b.armed){
   const arm=section(box,loc('Вооружение'),b.id);
   line(arm,loc('Работает орудий'),s.weapons?s.working+' / '+s.weapons:'—');
   ammunition(arm,s)
  }
 }
 function render(){
  const list=$('#fleetList'),rules=tab==='rules';
  for(const btn of $('#fleetTabs').children)btn.classList.toggle('on',btn.dataset.tab===tab);
  list.hidden=rules||tab==='custom';form.hidden=!rules;$('#customAlerts').hidden=tab!=='custom';
  if(tab==='custom'){ruleForm();return}
  if(rules)return;
  const fragment=document.createDocumentFragment();
  if(tab==='log'){
   unread=0;badge();
   const events=adminActive()?logs:logs.filter(event=>event.restricted===false);
   if(!events.length)fragment.append(el('p',loc('Событий пока нет.'),'note'));
   for(const event of events){
    const row=el('div',null,'alertRow');
    row.append(el('time',new Date(event.time).toLocaleString(languages.culture)),el('span',event.msg,event.level===2?'critical':'caution'));
    fragment.append(row)
   }
  }else{
   const ids=watchedIds();
   fragment.append(el('p',loc('До 8 объектов на время сессии. Добавляйте их из карточек на карте.')+(config.pilot?loc(' Управляемый корабль подключается автоматически.'):''),'note'));
   for(const id of ids){
    const b=bodies.find(v=>v.id===id),t=tracks.get(id),s=t?.last;
    const row=el('div',null,'fleetShip'),head=el('div',null,'title');
    const link=button(b?caption(b):watched.get(id),()=>{
     dialog.close();$('#reset').click();select(b,true)
    });
    link.disabled=!b;head.append(link);
    if(watched.has(id))head.append(button(loc('Убрать'),()=>toggle(id),'unwatch'));
    row.append(head);
    if(!b||!fresh(s)||t.gap)row.append(el('div',b?loc('Ожидание полного замера'):loc('Вне наблюдения'),'note'));
    else{
     const tags=el('div',null,'readings');
     const tile=(key,title,value)=>{
      const tag=el('div',null,t.levels[key]===2?'critical':t.levels[key]?'caution':'');
      tag.append(el('small',title),el('b',value));tags.append(tag)
     };
     tile('energy',loc('Заряд'),number(percent(s.energy),'%'));
     tile('hydrogen','H₂',number(percent(s.hydrogen),'%'));
     tile('ice',loc('Лёд'),kg(s.ice));
     tile('free',loc('Свободно'),s.capacity>0?kg(s.capacity-s.cargo):'—');
     row.append(tags,el('div',loc('Повреждено ')+s.damaged+loc(' · Недостроено ')+s.unfinished+' · '+age(s.time)+loc(' с назад'),'note'))
    }
    fragment.append(row)
   }
   if(!ids.size)fragment.append(el('p',loc('Нет объектов под наблюдением.'),'note'))
  }
  const scroll=list.scrollTop;list.replaceChildren(fragment);list.scrollTop=scroll
 }
 // Rules only consume snapshots and publish text through the notification log.
 // Never dispatch an operation or submit an equipment form from a rule.
 function checkRules(grids,samples){
  const byKey=new Map();
  for(const b of grids.values())if(eligible(b))byKey.set(ruleKey(b),b);
  for(const r of custom){
   if(!r.on||r.when==='enemy')continue;
   const b=byKey.get(r.target),s=b&&samples.get(b.id),prev=states.get(r.id);
   if(!b||!fresh(s)){
    if(r.when==='dock'&&(!b||prev&&Date.now()-prev.time>25000))states.delete(r.id);
    continue
   }
   if(prev&&s.time<=prev.time)continue;
   if(r.when==='dock'){
    const count=s.physical?.count;
    if(!(count>0)){states.delete(r.id);continue}
    if(prev&&s.time-prev.time<=25000&&count>prev.count)emit(b,r.text+' · '+prev.count+' → '+count,1,true);
    states.set(r.id,{count,time:s.time});continue
   }
   const charge=r.when==='energy';
   const current=charge&&Number.isFinite(s.energy?.value)?percent(s.energy):!charge&&s.capacity>0?s.ice:null;
   if(!Number.isFinite(current))continue;
   const low=current<=r.limit;
   if(low&&!prev?.low)emit(b,r.text+' · '+number(current,charge?'%':loc('кг')),1,true);
   states.set(r.id,{low:low||!!prev?.low&&current<r.limit+Math.max(.01,r.limit*.05),time:s.time})
  }
 }
 function guard(zones,targets){
  for(const r of custom){
   if(!r.on||r.when!=='enemy')continue;
   const z=zones.find(v=>v.id===r.target);
   if(!z){states.delete(r.id);continue}
   const now=new Set(),prior=states.get(r.id);
   for(const [id,b] of targets){
    if(b.echo||b.relation!=='hostile'||Math.hypot(b.x-z.x,b.y-z.y,b.z-z.z)>z.radius)continue;
    now.add(id);
    if(!prior?.has(id))emit({name:z.name,relation:'own'},r.text+' · '+b.name,2,true)
   }
   states.set(r.id,now)
  }
  if(dialog.open&&tab==='log'&&custom.length)render()
 }
 function ruleTargets(when){
  if(when==='enemy')return frontier.zones().map((g,i)=>[g.id,g.name+' · '+lengthText(g.radius)+' · #'+(i+1)]);
  return bodies.filter(eligible).sort(nearestFirst).map(b=>[ruleKey(b),caption(b)+' · #'+b.id])
 }
 function ruleForm(){
  const kind=$('#whenAlert'),where=$('#whereAlert'),limit=$('#limitAlert'),when=kind.value;
  const chosen=editing?.when===when?editing.target:where.value;
  const options=ruleTargets(when);
  where.replaceChildren(...options.map(([id,label])=>new Option(label,id)));
  if(editing?.when===when&&!options.some(([id])=>id===chosen)){
   where.prepend(new Option(loc('Нет контакта'),''));where.value=''
  }
  if(options.some(([id])=>id===chosen))where.value=chosen;
  const threshold=when==='energy'||when==='ice';
  $('#limitLabel').hidden=limit.disabled=!threshold;
  limit.max=when==='energy'?100:1e9;
  const submit=$('#customAlerts .primary');
  submit.disabled=!options.length||!world||!!demo;
  submit.textContent=editing?loc('Сохранить изменения'):loc('Добавить правило');
  $('#customHint').textContent=!options.length?(when==='enemy'?loc('Создайте зону охраны в разделе «Тактика».'):loc('Нет доступных объектов')):
    when==='dock'?loc('Срабатывает при увеличении числа физически связанных конструкций.'):loc('Только уведомление');
  const conditions=new Map([...kind.options].map(o=>[o.value,o.textContent]));
  const labels=new Map([...ruleTargets('enemy'),...ruleTargets('energy')]);
  const rows=custom.map(r=>{
   const row=el('div'),value=el('span',r.text);
   const label=labels.get(r.target)||r.label+' · '+loc('Нет контакта');
   const desc=r.limit!=null?conditions.get(r.when).replace('≤','≤ '+fmt(r.limit,2)):conditions.get(r.when);
   value.append(el('small',label+' · '+desc));
   const power=button(r.on?loc('Вкл.'):loc('Выкл.'),()=>{
    if(!r.on&&r.when!=='enemy'&&!withinLimit(r.target,r))return;
    r.on=!r.on;states.delete(r.id);persist();ruleForm()
   });
   power.setAttribute('aria-pressed',String(r.on));
   const edit=button('✎',()=>{
    editing=r;kind.value=r.when;$('#sayAlert').value=r.text;limit.value=r.limit??15;ruleForm();$('#sayAlert').focus()
   });
   edit.title=loc('Изменить');
   const remove=button('×',()=>{
    custom=custom.filter(x=>x!==r);states.delete(r.id);
    if(editing===r){editing=null;$('#customAlerts').reset()}
    persist();ruleForm()
   });
   remove.title=loc('Удалить');
   row.append(value,power,edit,remove);return row
  });
  $('#savedAlerts').replaceChildren(...rows)
 }
 function initRules(){
  const editor=$('#customAlerts'),text=$('#sayAlert');
  $('#whenAlert').onchange=()=>{if($('#whenAlert').value==='energy'&&$('#limitAlert').valueAsNumber>100)$('#limitAlert').value=15;ruleForm()};
  text.oninput=()=>text.setCustomValidity('');
  editor.onsubmit=e=>{
   e.preventDefault();
   if(!world||demo)return;
   const when=$('#whenAlert').value,target=$('#whereAlert').value;
   const pair=ruleTargets(when).find(([id])=>id===target);
   if(!pair){ruleForm();return}
   if(!text.value.trim()){text.setCustomValidity(loc('Текст уведомления'));text.reportValidity();return}
   if(!editing&&custom.length>=32){toast(loc('Лимит правил')+' · 32');return}
   if(when!=='enemy'&&editing?.on!==false&&!withinLimit(target,editing))return;
   const r={id:editing?.id||crypto.randomUUID(),when,target,label:pair[1],text:text.value.trim(),on:editing?.on??true,
    limit:$('#limitAlert').disabled?null:$('#limitAlert').valueAsNumber};
   if(editing)custom[custom.indexOf(editing)]=r;else custom.push(r);
   states.delete(r.id);editing=null;persist();text.value='';ruleForm()
  }
 }
 function init(){
  dialog=$('#fleet');form=$('#fleetRules');
  initRules();
  document.addEventListener('pointerdown',unlockSound);
  const thresholds=$('#thresholds');
  for(const name of [loc('Показатель'),loc('Внимание'),loc('Критично')])thresholds.append(el('span',name));
  for(const [key,[name,unit]] of Object.entries(metrics)){
   thresholds.append(el('span',name+', '+unit));
   for(const i of [0,1]){
    const input=el('input');input.type='number';input.min=0;input.step='any';input.required=true;
    input.max=unit==='%'?100:1e9;input.name=key+i;
    input.setAttribute('aria-label',name+' · '+(i?loc('критично'):loc('внимание')));thresholds.append(input)
   }
  }
  const field=k=>form.elements.namedItem(k),flags=['pilot','events','notify','sound'];
  $('#openFleet').onclick=()=>{
   for(const [k,pair] of Object.entries(config.levels))pair.forEach((v,i)=>field(k+i).value=v);
   field('enemy').value=config.enemy;
   for(const key of flags)field(key).checked=config[key];
   $('#ruleError').textContent='';tab=unread?'log':'ships';render();dialog.showModal()
  };
  $('#fleet .close').onclick=()=>dialog.close();
  $('#fleetTabs').onclick=e=>{if(e.target.dataset.tab){tab=e.target.dataset.tab;render()}};
  form.onsubmit=async e=>{
   e.preventDefault();
   const draft=defaults(),error=$('#ruleError'),origin=session;
   for(const key of Object.keys(metrics)){
    const a=field(key+0).valueAsNumber,b=field(key+1).valueAsNumber;
    if(a>0&&b>a){error.textContent=metrics[key][0]+loc(' · критический порог выше предупредительного');return}
    draft.levels[key]=[a,b]
   }
   draft.enemy=field('enemy').valueAsNumber;
   for(const key of flags)draft[key]=field(key).checked;
   if(draft.sound&&!demo)try{audio??=new AudioContext();await audio.resume()}catch{draft.sound=false}
   if(draft.notify&&!demo)try{draft.notify=!!window.Notification&&await Notification.requestPermission()==='granted'}catch{draft.notify=false}
   if(origin!==session)return;
   if(draft.notify!==field('notify').checked||draft.sound!==field('sound').checked)toast(loc('Часть оповещений недоступна в браузере'));
   config=draft;tracks.clear();enemies.clear();persist();badge();tab='ships';render();showInfo();pollSoon()
  }
 }
 return {init,query,update,card,guard}
})();
