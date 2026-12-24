'use strict';
const aerial=(()=>{
 const get=id=>document.getElementById('aerial'+id);
 const dialog=get(''),picker=get('Block'),radius=get('Km'),broadcast=get('Broadcast'),apply=get('Apply'),result=get('Result');
 const modes=get('Mode');
 const labels={radio:loc('Только антенна'),jam:loc('РЭБ'),passive:loc('Пассивный радар'),active:loc('Активный радар')};
 const antennaName=a=>(/^\{Loc:Antenna\}\s*\{BLOCK_SIZE:[^}]+\}$/.test(a.name)?loc('Антенна'):a.name)+' · '+a.cell;
 let session,id,device,mode,revision,saving=false;
 const editable=()=>connected&&adminActive()&&revision===data.mode.revision&&!demo;
 function allowed(b){return !demo&&data.mode?.allowed&&b?.relation==='own'&&b.antennas?.length}
 function card(box,b){
  if(!allowed(b))return;
  const btn=el('button',loc('Антенны и радар · ')+b.antennas.length);btn.id='aerialLaunch';
  btn.disabled=!connected;btn.onclick=()=>{
   session=data.sessionKey;id=b.id;device=null;revision=undefined;result.textContent='';
   dialog.showModal();update()
  };
  box.append(btn)
 }
 function settings(){return {mode,km:mode==='radio'?0:+radius.value,quiet:!broadcast.checked}}
 function cost(max,mode,km){
  if(mode==='radio')return 0;
  const [low,high]=(mode==='jam'?{10:[15,335],25:[60,2040],50:[150,6850]}:mode==='active'?{10:[10,235],25:[40,1450],50:[100,4850]}:{10:[2,50],25:[10,300],50:[20,1000]})[max];
  return low+Math.round((high-low)*((km-1)/(max-1))**2)
 }
 const power=n=>n==null?'—':fmt(n,2)+loc(' кВт');
 function preview(){
  if(!device)return;
  const edit=editable();
  get('Controls').hidden=!edit;
  picker.disabled=saving;
  for(const control of [radius,broadcast,modes,get('Reset')])control.disabled=saving||!edit;
  if(!edit){apply.disabled=true;return}
  const s=settings(),v=device.settings;
  modes.value=mode;
  get('Range').hidden=mode==='radio';get('Radius').textContent=s.km+loc(' км');get('Max').textContent=device.maxKm+loc(' км');
  get('Hint').textContent={radio:loc('Обычная связь без дополнительной нагрузки.'),passive:loc('Экономичный обзор. Крупные объекты видны дальше мелких.'),active:loc('Полная дальность для малых целей.'),jam:loc('Мощность РЭБ · ')+Math.round(100*s.km/device.maxKm)+loc(' %. Снижает заметность носителя в модели «Орбиты». Источник помех излучает.')}[mode];
  const other=bodies.find(b=>b.id===id)?.antennas?.some(a=>a.key!==device.key&&a.ready&&a.broadcastMeters>0);
  get('Warning').textContent=!s.quiet?'':[
   loc('Радиус вещания станет нулевым, метка HUD скроется.'),
   mode==='active'?loc('Активный поиск останется включён.'):mode==='jam'?loc('РЭБ продолжит излучать помехи.'):'',
   other?loc('Другие антенны корабля продолжают вещание.'):''
  ].filter(Boolean).join(' ');
  const plus=cost(device.maxKm,mode,s.km);
  get('Estimate').replaceChildren(el('span',loc('После применения')),el('b',power(device.baseKw+plus)+(plus?'  (+'+fmt(plus,0)+')':'')));
  apply.disabled=!connected||saving||s.mode===v.mode&&s.km===v.km&&s.quiet===v.quiet&&!device.error;
 }
 function choose(a){
  device=a;mode=a.settings.mode;broadcast.checked=!a.settings.quiet;
  radius.max=a.maxKm;radius.value=a.settings.km||Math.min(a.maxKm,5);
  result.textContent='';picker.value=a.key
 }
 function update(){
  if(!dialog.open)return;
  const b=bodies.find(b=>b.id===id);
  if(!connected||session!==data.sessionKey||!allowed(b)){dialog.close();return}
  const list=b.antennas;
  get('Ship').textContent=b.name+' · №'+b.id;
  if(picker.length!==list.length||list.some((a,i)=>picker.options[i]?.value!==a.key||picker.options[i].text!==antennaName(a)))
   picker.replaceChildren(...list.map(a=>new Option(antennaName(a),a.key)));
  const a=list.find(x=>x.key===device?.key)||list.find(x=>x.cell===device?.cell)||list[0];
  if(revision!==data.mode.revision||device?.key!==a.key||!adminActive())choose(a);else device=a;
  revision=data.mode.revision;
  picker.value=a.key;
  const panel=get('Read');panel.replaceChildren();
  function line(k,v){const row=el('div',null,'line');row.append(el('span',k),el('b',v));panel.append(row)}
  line(labels[a.settings.mode]+(a.settings.km?' · '+a.settings.km+loc(' км'):''),languages.message(a.status));
  line(loc('Запрошено / получено'),power(a.requestedKw)+' / '+power(a.flowKw));
  line(loc('Радиус вещания'),a.broadcastMeters?lengthText(a.broadcastMeters):loc('Отключено'));
  if(languages.message(a.error))panel.append(el('p',languages.message(a.error),'note'));
  if(a.uplink!=null)line(loc('Сеть карты'),a.uplink?loc('Есть связь'):loc('Автономно'));
  if(a.settings.mode==='jam'&&a.ready)line(loc('Излучение'),loc('Помехи')+(a.broadcastMeters?loc(' и вещание'):''));
  else if(a.emitting!=null)line(loc('Излучение'),!a.emitting?loc('Нет'):a.settings.mode==='active'?
   (a.broadcastMeters>0?loc('Радар и вещание'):loc('Активный радар')):loc('Вещание'));
  if(a.ready&&['active','passive'].includes(a.settings.mode)){
   if(a.sweep)line(loc('Целей в зоне обзора · ')+a.sweep.total,new Date(a.sweep.time).toLocaleTimeString(languages.culture));
   else line(loc('Локальный обзор'),loc('Ожидание'));
   panel.append(el('div',loc('Учитываются загруженные астероиды и чужие конструкции.'),'note'))
  }
  preview()
 }
 picker.onchange=()=>{const b=bodies.find(b=>b.id===id);choose(b.antennas.find(a=>a.key===picker.value));update()};
 modes.onchange=()=>{mode=modes.value;preview()};
 radius.oninput=broadcast.onchange=preview;
 get('Reset').onclick=()=>{mode='radio';broadcast.checked=true;preview()};
 dialog.querySelector('.close').onclick=()=>dialog.close();
 apply.onclick=async()=>{
  if(!device||saving||apply.disabled||!dialog.open||!editable())return;
  const request={sessionKey:session,id,key:device.key,revision,settings:settings()};
  const current=()=>dialog.open&&session===request.sessionKey&&revision===request.revision&&device?.key===request.key&&editable();
  saving=true;result.textContent=loc('Применение…');preview();
  try{
   const response=await fetch('/api/antenna',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(request),signal:AbortSignal.timeout(6000)});
   if(!response.ok)throw Error(loc('Антенна или мир изменились. Обновите данные.'));
   const reply=await response.json();
   if(!reply.ok)throw Error(languages.message(reply.message));
   if(current()){result.textContent=loc('Настройки приняты.');device={...device,settings:request.settings}}
   pollSoon()
  }catch(e){if(current())result.textContent=languages.message(e.message)}
  finally{saving=false;if(dialog.open)preview()}
 };
 return {card,update,cost}
})();
