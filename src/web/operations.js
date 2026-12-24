'use strict';
const operations=(()=>{
 const get=id=>document.getElementById(id);
 const modal=get('operations'),kind=get('opKind'),check=get('opCheck'),confirmButton=get('opConfirm'),
  result=get('opResult'),pick=get('opPick'),list=get('opList'),source=get('opPoint'),search=get('opFind');
 const allowed=()=>connected&&!demo&&data.mode?.admin&&data.mode.allowed&&data.worldKey&&data.sessionKey;
 const jump=()=>kind.value==='jump',person=()=>kind.value==='pilot',trash=()=>kind.value==='cleanup';
 const remove=()=>kind.value==='removeShip',single=()=>jump()||remove(),destructive=()=>trash()||remove();
 const removable=b=>b.kind==='ship'&&!b.piloted&&!b.echo&&b.lastSeen==null&&b.blocks>0;
 const describe=b=>b.name+' · #'+b.id+' · '+b.blocks+loc(' бл. · ')+lengthText(dist(b));
 const number=id=>get(id).valueAsNumber;
 let saved,rows=[],checked=new Set(),pending,serial=0,busy=false,submitted,previousKind;
 function clear(){
  pending=null;submitted=null;confirmButton.hidden=true;result.textContent='';check.hidden=false;serial++
 }
 function update(){
  get('manageGrids').hidden=!allowed();
  if(!modal.open)return;
  if(!allowed()||data.sessionKey!==saved.sessionKey||data.worldKey!==saved.worldKey||data.mode.revision!==saved.revision){modal.close();return}
  if(submitted){
   const left=submitted.filter(id=>bodies.some(b=>b.id===id));
   if(!left.length){
    result.textContent=loc('Больше нет на карте · ')+submitted.map(id=>'#'+id).join(', ');
    submitted=null;render()
   }
  }else if(!busy&&destructive()&&checked.size){
   const current=new Map(bodies.filter(b=>checked.has(b.id)).map(b=>[b.id,b]));
   if(rows.some(row=>{
    const b=current.get(row.id);
    return checked.has(row.id)&&(!b||b.blocks!==row.blocks||!removable(b)||trash()&&!b.debris)
   })){
    clear();checked.clear();render();result.textContent=loc('Изменился режим или состав объектов.')
   }
  }
 }
 function card(box,b){
  if(!allowed()||b.members||(!isGrid(b)&&b.kind!=='player'))return;
  const btn=el('button',b.kind==='player'?loc('Телепортация игрока'):loc('Обслуживание и перемещение'),'opButton');
  btn.onclick=()=>open(b);box.append(btn);
  if(removable(b)){
   const del=el('button',loc('Удалить корабль'),'opButton removeShip');
   del.onclick=()=>open(b,true);box.append(del)
  }
 }
 function count(){get('opCount').textContent=loc('Выбрано · ')+checked.size+(single()?' / 1':' / 32')}
 function render(){
  const filter=search.value.trim().toLowerCase(),num=/^[#№]?\s*(\d+)$/.exec(filter);
  rows=bodies.filter(b=>isGrid(b)&&(!single()||b.kind==='ship')&&
   (!remove()||removable(b))&&
   (!trash()||removable(b)&&b.debris===true&&
    b.blocks<=number('opBlocks')&&dist(b)<=number('opKm')*1000)&&
   (num?b.id===Number(num[1]):!filter||(b.name+' #'+b.id).toLowerCase().includes(filter)))
   .sort(remove()?(a,b)=>a.blocks-b.blocks||nearestFirst(a,b):nearestFirst);
  list.replaceChildren(...rows.map(b=>{
   const line=el('label'),input=el('input');input.type='checkbox';input.checked=checked.has(b.id);
   input.onchange=()=>{
    clear();
    if(input.checked){
     if(single())checked.clear();
     if(checked.size>=32){input.checked=false;result.textContent=loc('Максимум 32 объекта за один раз.');return}
     checked.add(b.id)
    }else checked.delete(b.id);
    if(single())render();else count()
   };
   const extra=b.piloted?loc(' · Вы'):'';
   line.append(input,el('span',describe(b)+extra));return line
  }));
  if(!rows.length)list.append(el('div',loc('Нет подходящих объектов'),'note'));
  count()
 }
 function change(preserve=false){
  clear();
  if(!preserve&&(destructive()||person()||['cleanup','removeShip'].includes(previousKind)))checked.clear();
  previousKind=kind.value;
  if(single())checked=new Set([...checked].filter(id=>bodies.some(b=>b.id===id&&b.kind==='ship')).slice(0,1));
  pick.hidden=person();get('opMove').hidden=!jump()&&!person();get('opTrash').hidden=!trash();get('opRemove').hidden=!remove();
  get('opAll').hidden=single();confirmButton.classList.toggle('danger',destructive());
  if(jump()||person()){
   for(const axis of 'XYZ')get('op'+axis).value='';
   source.replaceChildren(new Option(loc('Ввести координаты или выбрать GPS'),''));
   for(const b of bodies)if(b.kind==='gps')source.add(new Option(b.name+' · '+lengthText(dist(b)),b.id))
  }
  render()
 }
 function open(b,deleting=false){
  if(!allowed())return;
  saved={sessionKey:data.sessionKey,worldKey:data.worldKey,revision:data.mode.revision};
  search.value=deleting?'#'+b.id:'';kind.value=deleting?'removeShip':b?.kind==='player'?'pilot':'restore';
  checked=new Set(b&&isGrid(b)?[b.id]:[]);
  modal.showModal();change(true)
 }
 function draft(){
  const ids=[...checked];
  if(!person()&&!ids.length)throw Error(loc('Выберите конструкцию.'));
  const r={...saved,id:person()?1:ids[0],action:kind.value};
  if(remove()){
   const b=bodies.find(b=>b.id===r.id);
   if(ids.length!==1||!b||!removable(b)||!rows.some(row=>row.id===r.id))throw Error(loc('Обновите предпросмотр.'));
   r.expectedBlocks=b.blocks
  }else if(person()||jump()){
   for(const axis of 'XYZ'){
    const v=number('op'+axis);
    if(!Number.isFinite(v)||Math.abs(v)>1e10)throw Error(loc('Укажите координаты X, Y, Z.'));
    r[axis.toLowerCase()]=v
   }
   if(person()&&player?.piloted)throw Error(loc('Выйдите из кресла для отдельного перемещения.'));
  }else r.ids=ids.join(',');
  if(trash()){
   if(!get('opBlocks').checkValidity()||!get('opKm').checkValidity()||!number('opBlocks')||!number('opKm'))throw Error(loc('Проверьте критерии очистки.'));
   r.maxBlocks=number('opBlocks');r.distance=number('opKm')*1000
  }
  return r
 }
 async function send(commit){
  if(!allowed()||busy)return;
  const id=serial;
  let req;
  try{
   req=draft();
   if(commit){
    if(!pending||pending.json!==JSON.stringify(req))throw Error(loc('Обновите предпросмотр.'));
    if(destructive()&&!confirm(loc('Безвозвратно удалить выбранные конструкции (')+checked.size+')?'+(remove()?'\n'+pending.target:'')))return;
    if(!allowed()||id!==serial||saved.revision!==data.mode.revision)return;
    req.ticket=pending.ticket;req.confirm=true
   }
   busy=true;
   for(const node of modal.querySelectorAll('input,select,button:not(.close)'))node.disabled=true;
   result.textContent=commit?loc('Выполнение…'):loc('Проверка в игре…');
   const res=await fetch('/api/admin',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(req)});
   if(!res.ok)throw Error(loc('Изменился режим или состав объектов.'));
   const response=await res.json();
   if(!modal.open||id!==serial)return;
   if(!response.ok)throw Error(languages.message(response.message));
   if(commit){
    const targets=[...checked];
    clear();checked.clear();render();result.textContent=languages.message(response.message);
    if(destructive()){submitted=targets;update()}
    pollSoon();return
   }
   pending={json:JSON.stringify(req),ticket:response.ticket};
   const p=response.panel;
   const summary=p.members.map(m=>m.name+(m.id?' · #'+m.id:'')+' · '+m.count+loc(' бл.'));
   if(p.limited)summary.unshift(loc('Показана первая партия до 1 000 блоков. Для остальных повторите команду.'));
   if(remove()){
    if(p.total!==1||p.members.length!==1||p.members[0].id!==req.id||p.members[0].count!==req.expectedBlocks)throw Error(loc('Обновите предпросмотр.'));
    pending.target=summary[0]+' · '+lengthText(dist(rows.find(b=>b.id===req.id)));
    summary[0]=pending.target
   }
   if(jump()||person())summary.push(loc('Назначение · ')+[req.x,req.y,req.z].join(' / ')+loc(' м'));
   result.textContent=kind.selectedOptions[0].text+' · '+p.total+'\n'+summary.join('\n');
   confirmButton.textContent=remove()?loc('Удалить корабль')+' #'+req.id:trash()?loc('Удалить выбранные'):loc('Подтвердить');confirmButton.hidden=false;check.hidden=true
  }catch(e){if(id===serial){clear();result.textContent=languages.message(e.message)+(commit?loc(' Перед повтором проверьте объекты.'):'')}}
  finally{busy=false;for(const node of modal.querySelectorAll('input,select,button'))node.disabled=false}
 }
 function init(){
  get('manageGrids').onclick=()=>open();kind.onchange=()=>change();
  get('opOwned').onclick=()=>{kind.value='removeShip';change()};
  modal.querySelector('.close').onclick=()=>modal.close();
  modal.onclose=clear;
  source.onchange=()=>{
   clear();const b=bodies.find(b=>b.id===Number(source.value)&&b.kind==='gps');
   for(const axis of 'XYZ')get('op'+axis).value=b?b[axis.toLowerCase()]:''
  };
  for(const axis of 'XYZ')get('op'+axis).oninput=()=>{source.value='';clear()};
  for(const id of ['opBlocks','opKm'])get(id).oninput=()=>{clear();checked.clear();render()};
  search.oninput=()=>{clear();if(destructive())checked.clear();render()};
  get('opAll').onclick=()=>{if(single())return;clear();checked=new Set(rows.slice(0,32).map(b=>b.id));render()};
  get('opNone').onclick=()=>{clear();checked.clear();render()};
  check.onclick=()=>send(false);confirmButton.onclick=()=>send(true)
 }
 return {init,update,card}
})();
