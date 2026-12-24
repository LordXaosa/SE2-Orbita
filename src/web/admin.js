'use strict';
const gridActions=(()=>{
 const dialog=document.querySelector('#admin'),panel=dialog.querySelector('#adminPanel'),
  result=dialog.querySelector('#adminResult'),applyButton=dialog.querySelector('#adminApply'),
  reload=dialog.querySelector('#adminReload');
 let active;
 const allowed=()=>!demo&&connected&&data.mode?.admin&&data.mode.allowed&&data.sessionKey&&data.worldKey;
 const valid=a=>a&&a===active&&dialog.open&&allowed()&&a.context.revision===data.mode.revision&&
  a.context.worldKey===data.worldKey&&a.context.sessionKey===data.sessionKey&&
  current()?.id===a.context.id&&bodies.some(b=>b.id===a.context.id&&isGrid(b));
 const titles={stop:loc('Остановка'),owner:loc('Владелец'),cargo:loc('Контейнеры')};
 function card(box,b){
  if(!allowed()||b.members)return;
  const row=el('div',null,'adminButtons');
  for(const action of Object.keys(titles)){
   if(action==='stop'&&b.kind==='building')continue;
   const btn=el('button',titles[action]);btn.dataset.action=action;
   btn.onclick=()=>{
    if(!allowed()||current()?.id!==b.id)return;
    const context={action,id:b.id,revision:data.mode.revision,sessionKey:data.sessionKey,worldKey:data.worldKey};
    $('#adminTitle').textContent=titles[action];
    const name=b.name+' · #'+b.id+(player?' · '+lengthText(dist(b)):'');
    $('#adminTarget').textContent=name;
    dialog.showModal();load({context,name})
   };
   row.append(btn)
  }
  box.append(el('div',loc('Администратор'),'section'),row)
 }
 function update(){
  if(dialog.open&&!valid(active))dialog.close();
  if(!allowed())document.querySelector('#details .adminButtons')?.remove()
 }
 function message(text,error=false){result.textContent=text;result.classList.toggle('error',error)}
 function field(name,input){
  const label=el('label',name);label.append(input);panel.append(label);return input
 }
 const note=text=>panel.append(el('div',text,'note'));
 function selectField(name,id){
  const s=field(name,el('select'));s.id=id;return s
 }
 function stop(p){
  note(loc('Сброс скорости и вращения всей связки. Тяга и автопилот продолжат работать.'));
  for(const m of p.members){
   const line=el('div',null,'line');line.append(el('span',m.name),el('b',fmt(m.speed,2)+loc(' м/с · ')+fmt(m.spin,2)+loc(' рад/с')));panel.append(line)
  }
  applyButton.textContent=loc('Остановить');
  return ()=>({params:{},question:loc('Остановить всю связку из ')+p.members.length+loc(' конструкций?\n')+p.members.map(x=>x.name).join(', ')})
 }
 function owner(p){
  note(loc('Текущие владельцы конструкции и её блоков'));
  for(const row of p.current)panel.append(el('div',row.name+' × '+row.count,'line'));
  const target=selectField(loc('Новый владелец'),'adminOwner');
  target.add(new Option(loc('Выберите получателя'),''));
  for(const [key,name] of Object.entries(p.options))target.add(new Option(name,key));
  note(loc('Пристыкованные корабли сохранят своих владельцев. При передаче NPC можно потерять доступ к кораблю.'));
  applyButton.textContent=loc('Передать');
  return ()=>{
   if(!target.value)throw Error(loc('Выберите нового владельца.'));
   return {params:{owner:target.value},question:loc('Передать конструкцию и её блоки владельцу «')+p.options[target.value]+'»?'}
  }
 }
 function cargo(p){
  const box=selectField(loc('Инвентарь блока'),'adminBox'),mass=el('div',null,'note');
  for(const c of p.containers)box.add(new Option(c.name,String(c.index)));
  panel.append(mass);
  const search=field(loc('Поиск по каталогу'),el('input'));search.type='search';search.placeholder=loc('Название предмета');
  const item=selectField(loc('Предмет · в наличии'),'adminItem'),amount=field(loc('Итоговое количество'),el('input'));
  amount.id='adminAmount';amount.type='number';amount.min='0';amount.max='1000000000';amount.required=true;
  const hint=el('div',null,'note');panel.append(hint);
  note(loc('Ноль удаляет весь запас выбранного предмета. Уникальные и служебные предметы защищены. При добавлении действуют фильтры SE2.'));
  let c,d;
  function change(){
   d=p.items.find(x=>x.id===item.value);
   amount.disabled=!d;amount.step=d?.divisible?'0.000001':'1';
   amount.value=d?String(c.amounts[d.id]??0):'';
   hint.textContent=d?loc('Сейчас ')+amount.value+' · '+(d.divisible?loc('до 6 знаков после запятой'):loc('целые единицы')):loc('Нет подходящих предметов.')
  }
  function list(){
   c=p.containers[box.selectedIndex];
   mass.textContent=fmt(c.current,2)+' / '+fmt(c.max,2)+loc(' кг');
   if(c.protected.length)mass.append(el('div',loc('Только чтение · ')+c.protected.map(id=>c.names[id]+' × '+c.amounts[id]).join(', ')));
   item.replaceChildren();
   const q=search.value.trim().toLowerCase();
   const options=p.items.filter(x=>!c.protected.includes(x.id)&&x.name.toLowerCase().includes(q));
   options.sort((a,b)=>Number(!!c.amounts[b.id])-Number(!!c.amounts[a.id]));
   for(const x of options)item.add(new Option(x.name+' · '+(c.amounts[x.id]??0),x.id));
   change()
  }
  item.onchange=change;box.onchange=list;search.oninput=list;list();
  applyButton.textContent=loc('Изменить');
  return ()=>{
   if(!d||!amount.checkValidity())throw Error(loc('Проверьте предмет и количество.'));
   const before=c.amounts[d.id]??0,after=amount.valueAsNumber;
   if(before===after)throw Error(loc('Количество не изменилось.'));
   return {params:{container:c.index,item:d.id,amount:after},
    question:(after?loc('Изменить количество?'):loc('Удалить весь запас этого предмета?'))+'\n'+c.name+'\n'+d.name+' · '+before+' → '+after}
  }
 }
 async function request(a,params){
  const response=await fetch('/api/admin',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({...a.context,...params})});
  if(!response.ok)throw Error(loc('Команда недоступна. Проверьте режим и обновите данные.'));
  const reply=await response.json();
  if(!reply.ok)throw Error(languages.message(reply.message));
  return reply
 }
 async function load({context,name}){
  const a=active={context,name};
  panel.replaceChildren();message(loc('Запрос данных у игры…'));
  applyButton.disabled=reload.disabled=true;applyButton.textContent=loc('Применить');
  try{
   const reply=await request(a,{});
   if(!valid(a))return;
   a.prepare=({stop,owner,cargo})[context.action](reply.panel);
   a.ticket=reply.ticket;message(loc('Подтверждение доступно в течение минуты.'));applyButton.disabled=false
  }catch(e){if(valid(a))message(languages.message(e.message),true)}
  finally{if(valid(a))reload.disabled=false}
 }
 applyButton.onclick=async()=>{
  const a=active;
  if(!valid(a)||!a.ticket)return;
  let change;
  try{change=a.prepare()}catch(e){message(languages.message(e.message),true);return}
  if(!confirm(a.name+'\n'+change.question)||!valid(a))return;
  reload.disabled=applyButton.disabled=true;message(loc('Ожидание результата…'));
  for(const input of panel.querySelectorAll('input,select'))input.disabled=true;
  try{
   const reply=await request(a,{...change.params,confirm:true,ticket:a.ticket});
   if(valid(a)){panel.replaceChildren();message(languages.message(reply.message))}
   pollSoon()
  }catch(e){if(valid(a))message(e instanceof TypeError?loc('Связь потеряна. Проверьте результат перед повтором.'):languages.message(e.message),true)}
  finally{if(valid(a)){a.ticket=null;reload.disabled=false}}
 };
 reload.onclick=()=>load(active);
 dialog.querySelector('.close').onclick=()=>dialog.close();
 return {card,update}
})();
