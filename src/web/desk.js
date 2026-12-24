'use strict';
const desk=(()=>{
 const read=(key,fallback)=>{try{return JSON.parse(localStorage.getItem(key))??fallback}catch{return fallback}};
 const write=(key,obj)=>{try{localStorage.setItem(key,JSON.stringify(obj))}catch{toast(loc('Не удалось сохранить настройки'))}};
 const prefs=read('orbita.panels',{}),bar=document.querySelector('#workbar'),pane=document.querySelector('#deskPane'),menu=document.querySelector('#mapMenu');
 const ids={objects:'deskObjects',stars:'deskStars',settings:'deskSettings',heat:'openTools',mines:'openTools',route:'deskRoute',track:'deskRoute',measure:'deskRoute',tactical:'deskRadar'};
 let profile,stars=[],view='',session,ready=false,lastBodies,lastStars;
 function save(){if(!demo)write('orbita.panels',prefs)}
 function active(next,persist=true){
  view=next;
  if(next!=='stars'){lastBodies=lastStars=null;$('#favoriteRows').replaceChildren()}
  if(!['stars','settings'].includes(next))pane.hidden=true;
  for(const b of bar.querySelectorAll('button'))b.classList.toggle('active',b.id===ids[next]);
  if(ready&&persist&&profile&&prefs.remember!==false&&next!=='settings'&&prefs.view!==next){
   prefs.view=next;save()
  }
 }
 function go(next,persist=true){
  if(!Object.hasOwn(ids,next)&&next!=='off')return;
  if(next==='objects'||next==='off'){
   expedition.fold();panel(next==='off')
  }else if(next==='stars'||next==='settings'){
   expedition.fold();
   if(width<850)select(null);
   pane.hidden=false;
   $('#deskTitle').textContent=next==='stars'?loc('Избранное'):loc('Настройки');
   $('#favoriteRows').hidden=next!=='stars';$('#deskOptions').hidden=next!=='settings';
   if(next==='stars')list();
   pane.scrollTop=0
  }else expedition.showTab(next);
  active(next,persist);draw()
 }
 function stable(b){
  if(!b||b.members||b.items||b.kind==='player')return null;
  if(b.kind==='asteroid'||b.kind==='planet')return b.kind+':'+pos(b).map(x=>Math.round(10*x)).join(',');
  return b.track||b.key||null
 }
 function toggle(b){
  const id=stable(b);if(!id||!profile)return;
  if(stars.some(s=>s.id===id))stars=stars.filter(s=>s.id!==id);
  else stars=[...stars,{id,name:b.name,kind:b.kind}];
  write(profile,stars);sync()
 }
 function list(){
  if(lastBodies===bodies&&lastStars===stars)return;
  lastBodies=bodies;lastStars=stars;
  const box=$('#favoriteRows'),byKey=new Map();
  if(stars.length)for(const b of bodies){const key=stable(b);if(key)byKey.set(key,byKey.has(key)?null:b)}
  const rows=stars.map(s=>{
   const b=byKey.get(s.id),row=el('div',null,'favoriteRow'),link=el('button'),del=el('button','×');
   const name=el('span',b?.name||s.name);
   name.lang='';name.append(el('small',!b?loc('Нет контакта'):!inRange(b)?loc('За пределами прорисовки'):(b.echo?loc('Последний контакт · '):'')+(player?lengthText(dist(b)):'')));
   link.append(icon(s.kind,b?.relation,b),name);link.disabled=!b||!inRange(b);
   link.onclick=()=>{
    if(!matches(b)||b.echo&&!$('#contactsOn').checked){$('#reset').click();if(b.echo)$('#contactsOn').checked=true}
    $('#query').value='';select(b,true);near(b)
   };
   del.title=loc('Убрать из избранного');del.onclick=()=>{stars=stars.filter(x=>x.id!==s.id);write(profile,stars);sync()};
   row.append(link,del);return row
  });
  box.replaceChildren(...rows);
  if(!rows.length)box.append(el('p',loc('Выберите объект и нажмите звезду в карточке или клавишу B.'),'note'))
 }
 function sync(){
  const b=current(),key=stable(b),star=$('#favorite'),isStar=key&&stars.some(s=>s.id===key);
  star.hidden=!key||!profile;star.textContent=isStar?'★':'☆';star.setAttribute('aria-pressed',String(!!isStar));
  star.title=isStar?loc('Убрать из избранного'):loc('Добавить в избранное');
  if(!pane.hidden&&view==='stars')list()
 }
 function profileChanged(){
  const next=profileKey(data);
  if(session!==data.sessionKey||profile!==(next?'orbita.stars.'+next:null)){
   session=data.sessionKey;profile=next?'orbita.stars.'+next:null;
   menu.hidden=true;menu.replaceChildren();lastBodies=lastStars=null;
   const saved=profile?read(profile,[]):[];
   stars=Array.isArray(saved)?saved.filter(s=>s&&typeof s.id==='string'&&Object.hasOwn(labels,s.kind)):[];
  }
 }
 function update(){
  if(!ready&&bodies.length){
   const saved=prefs.remember!==false&&prefs.view;
   if((saved&&Object.hasOwn(ids,saved))||saved==='off')go(saved,false);
   else active($('#catalog').hidden?'off':'objects',false);
   if(prefs.filters)$('#tune').click();
   ready=true
  }
  if(!pane.hidden&&width<850&&current())active('off',false);
  sync()
 }
 function context(e){
  e.preventDefault();menu.hidden=true;
  if(rightDrag||drag?.moved>=4||expedition.capturing())return;
  const [x,y]=pixel(e),target=geology?null:pick(x,y),id=target?.id;
  const get=()=>target?.items?target:(id<0?visible:bodies).find(b=>b.id===id);
  menu.replaceChildren();
  function action(title,fn){
   const item=el('button',title);item.setAttribute('role','menuitem');
   item.onclick=()=>{menu.hidden=true;const b=get();if(!target||b)fn(b)};menu.append(item)
  }
  if(target){
   menu.append(el('strong',caption(target,true)));
   if(!target.items)action(loc('Открыть карточку'),b=>select(b));
   action(loc('Приблизить'),b=>{select(b);if(!b.items)near(b)});
   if(stable(target)&&profile)action(stars.some(s=>s.id===stable(target))?loc('Убрать из избранного'):loc('Добавить в избранное'),toggle);
   if(!target.items){
    action(loc('В маршрут'),b=>expedition.append(b,'route'));
    action(loc('На линейку'),b=>expedition.append(b,'measure'));
    if(target.gps&&!target.members&&connected&&!demo)action(loc('Копировать GPS'),b=>gpsAction(b,'copy'))
   }
  }else{
   action(loc('К игроку'),()=>$('#home').click());action(loc('Показать все объекты'),()=>$('#all').click());
   action(loc('Избранное'),()=>go('stars'));action(loc('Настройки'),()=>go('settings'))
  }
  menu.hidden=false;menu.style.left=Math.max(4,Math.min(x,width-menu.offsetWidth-6))+'px';
  menu.style.top=Math.max(4,Math.min(y,height-menu.offsetHeight-6))+'px';
  menu.querySelector('button')?.focus({preventScroll:true})
 }
 function init(){
  for(const b of bar.querySelectorAll('button'))b.setAttribute('aria-label',b.title);
  for(const next of ['objects','stars','settings','heat','route','tactical'])$('#'+ids[next]).onclick=()=>go(view===next&&!['objects','heat'].includes(next)?'off':next);
  $('#deskClose').onclick=()=>go('objects');
  $('#favorite').onclick=()=>toggle(current());
  $('#panelWidth').value=['slim','wide'].includes(prefs.width)?prefs.width:'normal';
  document.body.dataset.panels=$('#panelWidth').value;
  $('#panelWidth').onchange=e=>{document.body.dataset.panels=prefs.width=e.target.value;save();draw()};
  $('#rememberDesk').checked=prefs.remember!==false;
  $('#rememberDesk').onchange=e=>{prefs.remember=e.target.checked;if(!prefs.remember){delete prefs.view;delete prefs.filters}save()};
  $('#showHint').checked=prefs.hint!==false;$('#hint').hidden=prefs.hint===false;
  $('#showHint').onchange=e=>{prefs.hint=e.target.checked;$('#hint').hidden=!prefs.hint;save()};
  $('#tune').addEventListener('click',()=>{if(ready&&prefs.remember!==false){prefs.filters=!$('#settings').hidden;save()}});
  const shortcuts=[['1',loc('Объекты')],['2',loc('Избранное')],['3',loc('Разведка')],['4',loc('Навигация')],['5',loc('Тактика')],['J',loc('Журнал разведки')],['L',loc('Флот')],['K',loc('Склад и логистика')],['B',loc('Избранное')],['/',loc('Поиск')],['F',loc('Показать все объекты')],['Space',loc('К игроку')],[',',loc('Настройки')]];
  for(const [key,title] of shortcuts){const r=el('div',null,'line');r.append(el('span',title),el('kbd',key));$('#shortcutRows').append(r)}
  canvas.oncontextmenu=context;
  document.addEventListener('pointerdown',e=>{if(!menu.contains(e.target))menu.hidden=true},true);
  window.addEventListener('resize',()=>menu.hidden=true);
  canvas.addEventListener('wheel',()=>menu.hidden=true,{passive:true});
  window.addEventListener('keydown',e=>{
   if(!menu.hidden){
    if(e.key==='Escape'){menu.hidden=true;e.stopImmediatePropagation();return}
    if(['ArrowUp','ArrowDown'].includes(e.key)){
     const buttons=[...menu.querySelectorAll('button')];buttons[(buttons.indexOf(document.activeElement)+(e.key==='ArrowDown'?1:-1)+buttons.length)%buttons.length].focus();
     e.preventDefault();return
    }
   }
   if(e.repeat||e.ctrlKey||e.altKey||e.metaKey||e.isComposing||e.target.closest('input:not([type=checkbox]),textarea,select,dialog,[contenteditable]')||document.querySelector('dialog[open]'))return;
   const key={Digit1:'objects',Digit2:'stars',Digit3:'heat',Digit4:'route',Digit5:'tactical',Comma:'settings'}[e.code];
   const button={KeyJ:'openLog',KeyL:'openFleet',KeyK:'openEconomy'}[e.code];
   if(key)go(key);
   else if(button&&!$('#'+button).hidden)$('#'+button).click();
   else if(e.code==='KeyB')toggle(current());
   else if(e.code==='Slash'){go('objects');$('#query').focus();$('#query').select()}
   else if(e.key==='Escape'&&!pane.hidden){go('objects');e.stopImmediatePropagation()}
   else return;
   e.preventDefault()
  },true)
 }
 return {init,profileChanged,update,sync,active,go,pane}
})();
