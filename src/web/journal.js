'use strict';
// Manual entries have their own save file. Automatic events come from the
// current snapshot and history so an assay never writes over a user's notes.
const journal=(()=>{
 const stages={partial:loc('Частично исследован'),new:loc('Обнаружен'),scan:loc('Идёт анализ'),signal:loc('Есть сигналы'),done:loc('Разведан'),depleted:loc('Истощён'),dirty:loc('Порода изменена'),past:loc('В архиве')};
 let book=null,tags=new Map(),cache=new Map(),groups=new WeakMap(),saving=false,dialog,content,error;
 let refreshView=null;
 function refreshRanges(){if(dialog.open)refreshView?.()}
 const key=b=>b.kind==='asteroid'||b.kind==='planet'?b.kind+':'+[b.x,b.y,b.z].map(v=>Math.round(v*10)).join(','):b.key;
 function info(b){
  if(!book||!cache.size||b.items)return;
  if(!b.members)return cache.get(key(b));
  if(!groups.has(b)){
   const all=new Set();
   for(const member of b.members)for(const t of info(member)?.labels||[])all.add(t);
   groups.set(b,{labels:[...all]})
  }
  return groups.get(b)
 }
 function stage(b){
  if(b.kind!=='asteroid')return '';
  if(b.id===data.scan?.id&&!b.lastSeen)return 'scan';
  if(b.stale)return 'dirty';
  if(frontier.depleted(b))return 'depleted';
  if(b.explored>0&&b.explored<100)return 'partial';
  if(Array.isArray(b.ore?.materials))return 'done';
  return b.preview?.length?'signal':'new'
 }
 function button(text,action,cls=''){
  const b=el('button',text,cls);b.type='button';b.onclick=action;return b
 }
 const date=t=>new Date(t).toLocaleString(languages.culture,{dateStyle:'short',timeStyle:'short'});
 function tagChip(t){
  const chip=el('span',t.name,'chip');chip.style.color=t.color;return chip
 }
 function matches(b,status=value('stageFilter'),tag=value('tagFilter')){
  if(status!=='all'&&(status==='past'?!b.lastSeen:stage(b)!==status))return false;
  if(tag==='all')return true;
  const memo=info(b);
  return tag==='none'?!memo?.tags.length:tag==='notes'?!!memo?.note:!!memo?.tags.includes(tag.slice(2))
 }
 function setOptions(){
  const filter=$('#tagFilter'),before=filter.value;
  filter.replaceChildren(new Option(loc('Все теги'),'all'),new Option(loc('Без тегов'),'none'),new Option(loc('С заметкой'),'notes'),
   ...[...tags.values()].map(t=>new Option(t.name,'t-'+t.id)));
  filter.value=[...filter.options].some(o=>o.value===before)?before:'all'
 }
 function update(next){
  if(next&&book&&next.world===book.world&&next.version<=book.version)return;
  if(!next&&!book)return;
  if(next?.world!==book?.world){
   if(dialog.open)dialog.close();
   $('#tagFilter').value=$('#stageFilter').value='all'
  }
  book=next||null;tags=new Map((book?.tags||[]).map(t=>[t.id,t]));cache=new Map();groups=new WeakMap();
  for(const [id,entry] of Object.entries(book?.entries||{})){
   const labels=entry.tags.map(k=>tags.get(k)).filter(Boolean);
   cache.set(id,{...entry,labels,search:[entry.note,...labels.map(t=>t.name)].join(' ').toLowerCase()})
  }
  setOptions();
  $('#openLog').hidden=!book;
  $('#openLog span').textContent=cache.size||''
 }
 function init(){
  dialog=$('#book');content=$('#bookBody');error=$('#bookError');
  dialog.onclose=()=>{if(!dialog.open)refreshView=null};
  $('#book .close').onclick=()=>dialog.close();
  $('#openLog').onclick=()=>log();
  for(const [id,title] of Object.entries(stages))$('#stageFilter').add(new Option(title,id))
 }
 function show(title){
  refreshView=null;
  $('#bookTitle').textContent=title;content.replaceChildren();error.textContent='';
  if(!dialog.open)dialog.showModal();
  dialog.scrollTop=0
 }
 async function store(draft){
  if(saving)return false;
  if(!book||draft.world!==book.world||draft.version!==book.version){
   error.textContent=loc('Записи изменены в другой вкладке. Откройте редактор заново.');return false
  }
  saving=true;error.textContent='';
  try{
   if(!demo){
    const r=await fetch('/api/journal',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(draft)});
    if(!r.ok)throw Error(r.status===409?loc('Мир или журнал изменился. Откройте редактор заново.'):loc('Не удалось сохранить запись. Проверьте длину текста и подключение.'))
   }
   if(book?.world!==draft.world)return false;
   draft.version++;
   if(demo)demo.journal=draft;
   if(book.version<=draft.version)update(draft);
   filter();return true
  }catch(e){error.textContent=languages.message(e.message);return false}
  finally{saving=false}
 }
 function tagForm(area,draft,changed,manageTags=false){
  const list=el('div',null,'tagList'),bar=el('div',null,'tagForm');
  const name=el('input'),color=el('input'),add=button(loc('Создать'),saveTag,'primary');
  name.placeholder=loc('Новый тег');name.maxLength=60;color.type='color';color.value='#59ddc5';color.title=loc('Цвет тега');
  name.onkeydown=e=>{if(e.key==='Enter'){e.preventDefault();saveTag()}};
  let editing=null;
  function saveTag(){
   const label=name.value.trim();error.textContent='';
   if(!label||draft.tags.some(t=>t!==editing&&t.name.toLowerCase()===label.toLowerCase())){
    error.textContent=loc('Укажите неповторяющееся название тега.');name.focus();return
   }
   const tag=editing||{id:crypto.randomUUID()};
   tag.name=label;tag.color=color.value;
   if(!editing)draft.tags.push(tag);
   const created=!editing;reset();changed(tag,created);render()
  }
  function reset(){editing=null;name.value='';add.textContent=loc('Создать');color.value='#59ddc5'}
  function render(){
   list.replaceChildren();
   if(manageTags)for(const t of draft.tags){
    const row=el('div',null,'tagEdit');
    row.append(tagChip(t),button(loc('Изменить'),()=>{editing=t;name.value=t.name;color.value=t.color;name.focus();add.textContent=loc('Изменить')}),
      button(loc('Удалить'),()=>{
       if(!confirm(loc('Убрать тег «')+t.name+loc('» со всех объектов этого мира?')))return;
       for(const [k,m] of Object.entries(draft.entries)){
        m.tags=m.tags.filter(id=>id!==t.id);
        if(!m.note&&!m.tags.length)delete draft.entries[k]
       }
       draft.tags=draft.tags.filter(a=>a!==t);reset();render()
      }));
    list.append(row)
   }
  }
  bar.append(color,name,add);area.append(bar,list);render();
  return ()=>{if(name.value.trim())saveTag();return !name.value.trim()}
 }
 function manage(){
  show(loc('Управление тегами'));
  const draft=structuredClone(book);
  const commit=tagForm(content,draft,()=>{},true);
  content.append(button(loc('Сохранить изменения'),async()=>{if(commit()&&await store(draft))log()},'primary full'))
 }
 function edit(objects,unlinked){
  const draft=structuredClone(book);
  const targets=unlinked?[unlinked]:objects.filter(b=>key(b)).map(b=>({id:key(b),name:b.name}));
  if(!targets.length)return;
  const many=objects.length>1;
  show(many?loc('Теги группы · ')+targets.length:targets[0].name);
  if(!many&&!unlinked&&isGrid(objects[0])){
   refreshView=()=>{
    const live=bodies.find(b=>b.id===objects[0].id&&key(b)===targets[0].id);
    $('#bookTitle').textContent=live?caption(live):targets[0].name+loc(' · нет на карте')
   };
   refreshView()
  }
  if(objects.length>targets.length)content.append(el('p',loc('Пропущено объектов без однозначного ключа · ')+(objects.length-targets.length),'note'));
  const options=el('div',null,'assignTags'),changes=new Map();
  function render(tag,created){
   if(created)changes.set(tag.id,true);
   options.replaceChildren();
   for(const t of draft.tags){
    const n=targets.filter(a=>draft.entries[a.id]?.tags.includes(t.id)).length;
    const field=el('label'),box=el('input');box.type='checkbox';box.value=t.id;
    box.checked=changes.get(t.id)??n===targets.length;
    box.indeterminate=!changes.has(t.id)&&n>0&&n<targets.length;
    box.onchange=()=>changes.set(t.id,box.checked);
    field.append(box,tagChip(t));options.append(field)
   }
  }
  render();content.append(options);
  const commit=tagForm(content,draft,render);
  const text=el('textarea');text.placeholder=loc('Заметка об объекте');text.maxLength=4000;text.rows=5;
  text.value=draft.entries[targets[0].id]?.note||'';
  if(!many)content.append(text);
  else content.append(el('p',loc('Изменятся только отмеченные теги. Заметки и остальные теги каждого объекта сохранятся.'),'note'));
  content.append(button(loc('Сохранить'),async()=>{
   if(!commit())return;
   for(const a of targets){
    const prev=draft.entries[a.id],ids=new Set(prev?.tags||[]);
    for(const [id,yes] of changes)yes?ids.add(id):ids.delete(id);
    const note=many?prev?.note||'':text.value.trim();
    if(!note&&!ids.size)delete draft.entries[a.id];
    else draft.entries[a.id]={name:a.name.slice(0,256),note,tags:[...ids],updated:Date.now()}
   }
   if(await store(draft)){dialog.close();toast(demo?loc('Пометки сохранены до перезагрузки демо'):loc('Журнал обновлён'))}
  },'primary full'))
 }

 function events(b){
  const out=[];
  if(b.discovered)out.push([b.discovered,loc('Обнаружен')]);
  if(b.edited)out.push([b.edited,loc('Изменение породы')]);
  if(b.located)out.push([b.located,loc('Координаты залежей')]);
  function measured(sample){
   const vol=Number.isFinite(sample.volume)?' · ≈ '+fmt(sample.volume,2)+loc(' м³'):'';
   out.push([sample.time,loc('Замер состава')+vol])
  }
  if(b.ore?.time)measured(b.ore);
  for(const prev of b.previous||[])measured(prev);
  if(b.lastSeen)out.push([b.lastSeen,loc('Последнее наблюдение')]);
  if(b.id===data.scan?.id)out.push([data.time,languages.message(data.scan.phase)||loc('Анализ')]);
  return out.sort((a,b)=>b[0]-a[0])
 }
 function card(box,b){
  if(b.kind==='player')return;
  const members=b.members||[b],mod=el('div',null,'record');
  if(!b.members&&b.kind==='asteroid'){
   const status=el('div',stages[stage(b)]+(b.lastSeen?loc(' · архив'):''),'stage');
   const times=events(b);
   if(times.length){
    const more=el('details'),summary=el('summary',status.textContent);
    more.open=openSections.get('history/'+b.id)||false;
    more.ontoggle=()=>{if(more.isConnected)openSections.set('history/'+b.id,more.open)};
    more.append(summary);
    for(const [time,title] of times)more.append(el('div',date(time)+' · '+title,'note'));
    mod.append(more)
   }else mod.append(status)
  }
  if(book){
   const memo=info(b);
   if(memo){
    if(memo.labels.length){
     const chips=el('div',null,'chips');for(const t of memo.labels)chips.append(tagChip(t));mod.append(chips)
    }
    if(memo.note)mod.append(el('div',memo.note,'memo'))
   }
   if(members.some(m=>key(m)))mod.append(button(b.members?loc('Теги группы'):loc('Теги и заметка'),()=>edit(members),'recordAction'));
   else mod.append(el('div',loc('Для пометок нужно уникальное имя конструкции или отдельная GPS-точка.'),'note'))
  }else if(!demo)mod.append(el('div',loc('Журнал этого мира пока недоступен.'),'note'));
  if(mod.childElementCount)box.append(mod)
 }
 function openObject(b){
  const target=bodies.find(v=>v.id===b.id&&key(v)===key(b));
  if(!target){error.textContent=loc('Объект сейчас недоступен.');return}
  dialog.close();$('#reset').click();select(target,true)
 }
 function log(){
  show(loc('Журнал разведки'));
  const toolbar=el('div',null,'logTools'),search=el('input'),mode=el('select'),list=el('div',null,'events');
  search.placeholder=loc('Имя, заметка, тег или событие');search.type='search';
  mode.append(new Option(loc('События'),'events'),new Option(loc('Мои пометки'),'notes'),new Option(loc('Корабли'),'ships'));
  toolbar.append(mode,button(loc('Управление тегами'),manage));content.append(toolbar,search,list);
  const rows=[],seen=new Set();
  for(const b of bodies){
   const id=key(b);if(id)seen.add(id);
   if(b.kind==='asteroid')for(const [time,title] of events(b))rows.push({b,time,title});
   const memo=info(b);if(memo)rows.push({b,time:memo.updated,memo})
  }
  for(const [id,memo] of cache)if(!seen.has(id))rows.push({unlinked:id,time:memo.updated,memo});
  rows.sort((a,b)=>b.time-a.time);
  let count=70;
  const liveNames=new Map();
  refreshView=()=>{
   if(mode.value==='ships'){render();return}
   if(!liveNames.size)return;
   const grids=new Map(bodies.filter(isGrid).map(b=>[b.id,b]));
   for(const [node,b] of liveNames){
    const live=grids.get(b.id);
    node.textContent=live&&key(live)===key(b)?caption(live):b.name+loc(' · нет на карте')
   }
  };
  function render(){
   const scroll=list.scrollTop,frag=document.createDocumentFragment(),ships=mode.value==='ships';
   liveNames.clear();
   const query=search.value.toLowerCase().trim();
   let shown=0;
   const source=ships?bodies.filter(b=>b.kind==='ship'||b.piloted).sort(nearestFirst).map(b=>({b,memo:info(b)})):rows;
   for(const row of source){
    const {b,time,memo,title,unlinked}=row;
    if(mode.value==='notes'&&!memo)continue;
    const name=b?.name||memo.name;
    if(query&&!(name+' '+(title||'')+' '+(memo?.search||info(b)?.search||'')).toLowerCase().includes(query))continue;
    if(++shown>count){frag.append(button(loc('Ещё записи'),()=>{count+=70;render()},'full'));break}
    const item=button('',()=>b?openObject(b):edit([],{id:unlinked,name}),'event');
    const head=el('div',null,'line'),label=el('b',b?caption(b):name);
    if(!ships&&b&&isGrid(b))liveNames.set(label,b);
    head.append(label,el('small',ships?'№'+b.id:date(time)));
    item.append(head);
    if(!ships)item.append(el('span',title||(unlinked?loc('Нет на карте · изменить запись'):loc('Пометка'))));
    if(memo){
     for(const tag of memo.labels)item.append(tagChip(tag));
     if(memo.note)item.append(el('div',memo.note,'memo'))
    }
    frag.append(item)
   }
   if(!shown)frag.append(el('p',ships?loc('Кораблей не найдено.'):loc('Записей пока нет. Добавьте тег или заметку в карточке объекта.'),'note'));
   list.replaceChildren(frag);list.scrollTop=scroll
  }
  search.oninput=mode.onchange=()=>{count=70;list.scrollTop=0;render()};render()
 }
 return {init,update,matches,info,card,refreshRanges}
})();
