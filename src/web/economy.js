'use strict';
const economy=(()=>{
 const get=id=>document.getElementById(id), box=get('economy'),body=get('ecoBody'),status=get('ecoStatus'),
  find=get('ecoFind'),ship=get('ecoShip'),tabs=get('ecoTabs'),filter=get('ecoFilter');
 let stock,session,tab='stock',itemId='',generation=0,view=0,interval,busy=false,notice='',plans,bill,selectedPlan='',copies=1,loadError='';
 let after=0,gridById=new Map();
 const quantity=n=>fmt(n,6);
 const canMove=()=>!demo&&connected&&data.mode?.allowed&&data.mode.admin&&data.worldKey&&data.sessionKey===session;
 function button(label,click,cl){
  const b=el('button',label,cl);b.onclick=click;return b
 }
 function note(text,cl='ecoNote'){body.append(el('div',text,cl))}
 function row(...values){
  const tr=el('tr');
  for(const v of values){const td=el('td');td.append(v);tr.append(td)}
  return tr
 }
 function table(...headers){
  const t=el('table'),head=t.createTHead().insertRow();
  for(const title of headers)head.append(el('th',title));
  const wrap=el('div',null,'ecoScroll');wrap.append(t);body.append(wrap);return t.createTBody()
 }
 function shipName(s){
  const b=gridById.get(s.grid);
  return s.ship+' · #'+s.grid+(player&&b?' · '+lengthText(dist(b)):'')
 }
 function location(s){
  const link=button(shipName(s),()=>{
   const b=bodies.find(b=>b.id===s.grid);
   if(!b)return;
   box.close();select(b,true)
  },'ecoLink');
  const line=el('div');line.append(link,el('small',s.name));return line
 }
 function match(...words){
  const q=find.value.trim().toLocaleLowerCase('ru');
  return !q||words.some(w=>w.toLocaleLowerCase('ru').includes(q))
 }
 function stores(){return stock.stores.filter(s=>!ship.value||s.grid===Number(ship.value))}
 function totals(list,search=false){
  const map=new Map();
  for(const s of list)for(const l of s.cargo){
   const d=l.item;
   if(search&&!match(d.name,d.type,d.id,s.ship,s.name))continue;
   if(!map.has(d.id))map.set(d.id,{item:d,amount:0,bins:new Set()});
   const v=map.get(d.id);v.amount+=l.amount;v.bins.add(s.key)
  }
  return map
 }
 function locate(d){
  return button(d.name,()=>{itemId=d.id;find.value='';show('bins')},'ecoLink')
 }
 function warehouse(){
  const list=stores(),all=[...totals(list,true).values()].sort((a,b)=>a.item.name.localeCompare(b.item.name,'ru'));
  if(!all.length){note(loc('По этому запросу предметов нет. Пустые инвентари видны в разделе «Контейнеры».'));return}
  const mass=all.reduce((n,g)=>n+g.item.mass*g.amount,0);
  note(loc('Наименований · ')+all.length+loc('     /     Масса · ')+fmt(mass,2)+loc(' кг     /     Нажмите на предмет, чтобы найти его.'));
  const t=table(loc('Предмет'),loc('Количество'),loc('Масса, кг'),loc('Мест'));
  for(const g of all)t.append(row(locate(g.item),quantity(g.amount),fmt(g.amount*g.item.mass,2),String(g.bins.size)))
 }
 function bins(){
  if(itemId)body.append(button(loc('Показать все предметы'),()=>{itemId='';render()}));
  const admin=canMove();
  note(admin?loc('Выберите стопку для переноса. Количество проверяется в игре.'):loc('Нажмите название конструкции, чтобы перейти к ней. Перенос доступен в админском режиме.'));
  const t=table(loc('Конструкция и инвентарь'),loc('Предмет'),loc('Количество'),...(admin?[loc('Действие')]:[]));
  for(const s of stores()){
   if(!itemId&&!s.cargo.length&&match(s.name,s.ship))t.append(row(location(s),loc('Пусто'),'—',...(admin?['']:[])));
   for(const l of s.cargo){
    if(itemId&&l.item.id!==itemId||!match(s.name,s.ship,l.item.name,l.item.type,l.item.id))continue;
    const action=button(loc('Перенести'),()=>transfer(s,l),'ecoMove');
    action.disabled=stock.stores.length<2;
    t.append(row(location(s),l.item.name,quantity(l.amount),...(admin?[action]:[])))
   }
  }
  if(!t.rows.length)note(loc('Контейнеров с таким содержимым нет.'))
 }
 function flows(){
  note(loc('Наблюдение за последние 60 минут · ')+fmt(stock.observedMs/60000,1)+loc(' мин. По всем своим конструкциям.'));
  note(loc('Прирост руды даёт оценку добычи. Расход и поступления считаются по изменениям запасов. Обмен снаружи тоже учитывается, одновременные изменения могут компенсироваться.'));
  const rows=stock.flows.filter(f=>match(f.item.name,f.item.type)).sort((a,b)=>b.received-a.received);
  if(!rows.length){note(loc('За время наблюдения изменений не зафиксировано.'));return}
  const t=table(loc('Ресурс'),loc('Приход'),loc('Расход'),loc('Баланс'));
  for(const f of rows){
   const net=f.received-f.spent;
   const name=el('div',f.item.name);
   if(f.item.type==='Ore')name.append(el('small',loc('Руда · оценка добычи')));
   t.append(row(name,quantity(f.received),quantity(f.spent),el('span',(net>0?'+':'')+quantity(net),net<0?'ecoWarn':'ecoGood')))
  }
 }
 async function request(path,payload){
  const r=await fetch('/api/'+path,payload?{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(payload)}:{});
  if(!r.ok)throw Error(r.status===403?loc('Изменился режим или сеанс игры.'):loc('Не удалось получить данные SE2.'));
  const v=await r.json();
  if(v?.error||v?.ok===false)throw Error(v.error||languages.message(v.message));
  return v
 }
 function transfer(s,l){
  if(!canMove())return;
  const serial=++view;
  tab='move';filter.hidden=true;tabs.hidden=true;
  const revision=data.mode.revision;
  const valid=()=>box.open&&serial===view&&canMove()&&revision===data.mode.revision;
  const back=button(loc('‹ Контейнеры'),()=>show('bins'));
  body.replaceChildren(back);
  note(l.item.name+loc(' · доступно ')+quantity(l.amount),'ecoHeading');
  note(loc('Откуда · ')+shipName(s)+' · '+s.name);
  const dest=el('select');dest.id='ecoDest';dest.setAttribute('aria-label',loc('Куда перенести'));
  const amount=el('input');amount.type='number';amount.id='ecoAmount';amount.min=amount.step=l.item.divisible?'0.000001':'1';
  amount.value=amount.max=String(l.amount);amount.setAttribute('aria-label',loc('Количество'));
  for(const other of stock.stores)if(other.key!==s.key){
   const space=other.max>0?loc(' · свободно ')+fmt(other.max-other.current,2)+loc(' кг'):'';
   dest.add(new Option(shipName(other)+' · '+other.name+space,other.key))
  }
  note(loc('Куда'));body.append(dest);note(loc('Количество'));body.append(amount);
  const msg=el('div',null,'ecoNote'),go=button(loc('Проверить перенос'),submit,'primary');
  go.id='ecoSubmit';body.append(msg,go);
  let pending;
  function reset(){pending=null;go.textContent=loc('Проверить перенос');msg.textContent=''}
  amount.oninput=dest.onchange=reset;
  async function submit(){
   if(!valid())return;
   const target=stock.stores.find(t=>t.key===dest.value);
   if(!target||!amount.value||!amount.reportValidity())return;
   const draft={action:'transfer',id:s.grid,toId:target.grid,from:s.key,to:target.key,item:l.item.id,stack:l.stack,
    amount:amount.valueAsNumber,available:l.amount,revision,sessionKey:session,worldKey:data.worldKey};
   const confirm=!!pending;
   if(confirm&&JSON.stringify(draft)!==JSON.stringify(pending.draft)){reset();return}
   go.disabled=dest.disabled=amount.disabled=back.disabled=true;
   msg.textContent=confirm?loc('Перенос…'):loc('Проверка…');
   try{
    const response=await request('admin',confirm?{...draft,ticket:pending.ticket,confirm:true}:draft);
    if(!valid())return;
    if(confirm){
     after=response.completedAt||stock.time;notice=languages.message(response.message);stock=null;
     status.textContent=notice+loc(' · обновляю остатки…');show('bins');refresh(generation);return
    }
    pending={ticket:response.ticket,draft};
    const p=response.panel;
    msg.textContent=p.name+' · '+quantity(p.amount)+' → '+shipName(target)+' · '+p.to+
     loc('. В источнике останется ')+quantity(p.before-p.amount)+loc(', в получателе станет ')+quantity(p.target+p.amount)+'.';
    go.textContent=loc('Подтвердить перенос')
   }catch(e){if(valid()){reset();msg.textContent=languages.message(e.message)+(confirm?loc(' Проверьте оба остатка перед повтором.'):'')}}
   finally{go.disabled=dest.disabled=amount.disabled=back.disabled=false}
  }
 }
 function build(){
  const bar=el('div',null,'ecoBar');
  const file=el('select');file.id='ecoPlan';file.setAttribute('aria-label',loc('Локальный чертёж'));
  file.add(new Option(loc('Выберите чертёж F10'),''));
  for(const p of plans||[])file.add(new Option(p.name+' · '+fmt(p.count,0),p.key));
  file.value=selectedPlan;
  file.onchange=()=>{selectedPlan=file.value;bill=null;loadError='';render();if(selectedPlan)calc(++view)};
  const count=el('input');count.type='number';count.value=copies;count.min='1';count.max='999';count.id='ecoCopies';
  count.setAttribute('aria-label',loc('Число копий'));
  count.oninput=()=>{if(count.checkValidity()&&count.value){copies=count.valueAsNumber;requirements()}};
  count.onblur=()=>count.value=copies;
  bar.append(file,el('span','×'),count,button(loc('Обновить'),()=>{plans=bill=null;show('build')}));
  body.append(bar);
  requirements()
 }
 function requirements(){
  while(body.children.length>1)body.lastChild.remove();
  if(loadError){note(loadError,'ecoWarn');return}
  if(!plans){note(loc('Читаю список чертежей…'));return}
  if(!plans.length){note(loc('В локальной библиотеке F10 нет чертежей.'));return}
  if(!selectedPlan){note(loc('Расчёт для полной постройки по локальным чертежам SE2. Запасы учитываются со всего склада.'));return}
  if(!bill){note(loc('Сверяю блоки с рецептами текущего мира…'));return}
  if(bill.unknown)note(loc('Неполный расчёт · без рецепта ')+fmt(bill.unknown*copies,0)+loc(' бл.'),'ecoWarn');
  const stockpile=totals(stock.stores);
  const rows=bill.items.map(r=>{
   const have=stockpile.get(r.item.id)?.amount||0,need=Math.round(r.amount*copies*1e6)/1e6;
   return {item:r.item,have,need,missing:Math.max(0,Math.round((need-have)*1e6)/1e6)}
  }).sort((a,b)=>b.missing-a.missing);
  const missing=rows.filter(r=>r.missing>0).length;
  note(loc('Блоков · ')+fmt(bill.blocks*copies,0)+loc('   /   Дефицит · ')+missing+loc(' из ')+rows.length+loc(' позиций'));
  const t=table(loc('Компонент'),loc('Нужно'),loc('В запасе'),loc('Не хватает'));
  for(const r of rows)t.append(row(r.have?locate(r.item):r.item.name,quantity(r.need),quantity(r.have),
   el('span',quantity(r.missing),r.missing?'ecoWarn':'ecoGood')));
  note(loc('Полная стоимость блоков без загруженных предметов и топлива. Учитываются и компоненты внутри производственных блоков.'))
 }
 async function list(serial){
  try{
   const result=await request('blueprints');
   if(serial!==view)return;
   plans=result;
   if(!plans.some(p=>p.key===selectedPlan))selectedPlan='';
   render();if(selectedPlan)calc(serial)
  }catch(e){if(serial===view){loadError=languages.message(e.message);render()}}
 }
 async function calc(serial){
  try{
   for(let i=0;i<45&&serial===view;i++){
    const result=await request('blueprint?key='+selectedPlan+(i?'':'&reload=1'));
    if(serial!==view)return;
    if(result.bill){bill=result.bill;render();return}
    await new Promise(done=>setTimeout(done,400))
   }
   throw Error(loc('Расчёт занимает больше времени. Обновите список, когда игра продолжится.'))
  }catch(e){if(serial===view){loadError=languages.message(e.message);render()}}
 }
 function render(){
  if(tab==='move')return;
  const top=body.scrollTop;
  body.replaceChildren();
  filter.hidden=tab==='build';ship.hidden=tab==='flow';
  if(!stock){note(loc('Ожидаю первую сводку складов…'));return}
  if(tab==='build')build();
  else if(tab==='stock')warehouse();
  else if(tab==='bins')bins();
  else flows();
  body.scrollTop=top
 }
 function show(next){
  view++;tab=next;tabs.hidden=false;loadError='';
  for(const b of tabs.children)b.classList.toggle('on',b.dataset.page===tab);
  if(next==='build'){ship.value='';find.value='';if(!plans)list(view);else if(selectedPlan&&!bill)calc(view)}
  find.placeholder=next==='flow'?loc('Поиск ресурса'):loc('Предмет, контейнер или корабль');
  render();body.scrollTop=0
 }
 async function refresh(g){
  if(busy||tab==='move'||!box.open||g!==generation)return;
  busy=true;
  try{
   const s=await request('economy');
   if(!box.open||g!==generation||tab==='move')return;
   if(!s||s.sessionKey!==session){status.textContent=loc('Собираю данные текущего мира…');return}
   if(s.time<=after)return;
   after=0;
   status.textContent=(notice?notice+' · ':'')+loc('Конструкций ')+s.ships+loc(' · инвентарей ')+s.stores.length+' · '+
    new Date(s.time).toLocaleTimeString(languages.culture)+(s.pending?loc(' · проверяется ')+s.pending:'')+(s.skipped?loc(' · пропущено ')+s.skipped:'');
   if(stock?.time===s.time)return;
   stock=s;notice='';gridById=new Map(bodies.filter(isGrid).map(b=>[b.id,b]));
   const old=ship.value;
   ship.replaceChildren(new Option(loc('Весь флот'),''));
   for(const v of new Map(s.stores.map(t=>[t.grid,t])).values())ship.add(new Option(shipName(v),v.grid));
   ship.value=old;if(ship.selectedIndex<0)ship.selectedIndex=0;
   if(tab==='build'&&get('ecoPlan'))requirements();else render()
  }catch(e){if(g===generation)status.textContent=languages.message(e.message)}
  finally{busy=false}
 }
 let revision;
 function update(){
  get('openEconomy').hidden=!!demo;
  if(!box.open)return;
  if(!connected||session!==data.sessionKey){box.close();return}
  if(revision!==data.mode?.revision){revision=data.mode?.revision;show(tab==='move'?'bins':tab)}
 }
 get('openEconomy').onclick=()=>{
  if(!connected||!data.sessionKey){toast(loc('Ожидаю подключения к миру'));return}
  session=data.sessionKey;revision=data.mode?.revision;stock=plans=bill=null;selectedPlan=itemId=notice=find.value='';copies=1;after=0;
  ship.replaceChildren();box.showModal();status.textContent=loc('Обновление…');show('stock');
  const g=++generation;refresh(g);interval=setInterval(()=>refresh(g),2200)
 };
 box.querySelector('.close').onclick=()=>box.close();
 box.onclose=()=>{generation++;view++;clearInterval(interval);stock=plans=bill=null;gridById.clear();body.replaceChildren()};
 for(const b of tabs.children)b.onclick=()=>{itemId='';show(b.dataset.page)};
 find.oninput=()=>{itemId='';render()};ship.onchange=render;
 return {update}
})();
