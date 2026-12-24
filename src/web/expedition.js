'use strict';
// Local, read-only navigation. All distances are computed before projection.
const expedition=(()=>{
 const magnitude=v=>Math.hypot(...v), delta=(a,b)=>sub(pos(b),pos(a)), distance=(a,b)=>magnitude(delta(a,b));
 const advance=(b,v,seconds)=>pos(b).map((x,i)=>x+v[i]*seconds);
 const clock=seconds=>{
  if(!Number.isFinite(seconds)||seconds<0)return '—';
  let n=Math.ceil(seconds);
  return (n>=3600?Math.floor(n/3600)+loc(' ч '):'')+(n>=60?Math.floor(n/60)%60+loc(' мин '):'')+n%60+loc(' с')
 };
 const button=(title,label,fn)=>{
  const b=el('button',label);b.title=title;b.setAttribute('aria-label',title);b.onclick=fn;return b
 };
 const set=(id,text)=>{const node=$('#'+id);if(node.textContent!==text)node.textContent=text};
 const maxPoints=64;
 let world,session,tab='heat',capture=false,filtered=[],route=[],measure=[],targetMap=new Map();
 const open=()=>!$('#tools').hidden;
 const list=()=>tab==='route'?route:measure;
 const speed=()=>$('#cruise').checkValidity()&&$('#cruise').valueAsNumber>0?$('#cruise').valueAsNumber:null;
 const active=b=>b&&isGrid(b)&&!b.echo&&!b.members;
 const selectedShip=()=>{const b=current();return active(b)&&b!==player?b:null};
 const localKey=()=>world&&!demo?'orbita.route.1.'+world:null;
 const coords=b=>({x:b.x,y:b.y,z:b.z,name:b.name});
 let lastSave=0;
 function save(){
  if(!localKey())return;
  lastSave=data.time;
  try{localStorage.setItem(localKey(),JSON.stringify({speed:speed(),points:route.map(p=>({...coords(p),moving:p.moving,track:p.track}))}))}
  catch{toast(loc('Не удалось сохранить маршрут в браузере'))}
 }
 function restore(){
  route=[];$('#cruise').value='100';
  if(!localKey())return;
  try{
   const saved=JSON.parse(localStorage.getItem(localKey()));
   if(!saved||!Array.isArray(saved.points))return;
   if(saved.speed>=.1&&saved.speed<=100000)$('#cruise').value=saved.speed;
   route=saved.points.slice(0,maxPoints).filter(p=>p&&typeof p.name==='string'&&pos(p).every(Number.isFinite))
    .map(p=>({...coords(p),moving:!!p.moving,track:p.track}))
  }catch{toast(loc('Не удалось загрузить маршрут'))}
 }
 function worldUpdate(){
  if(world!==profileKey(data)||session!==data.sessionKey){
   if(route.some(p=>p.id))save();
   world=profileKey(data);session=data.sessionKey;lastSave=0;
   deposits=[];targetMap.clear();mineralNames='';
   for(const id of ['legs','tracks','prospects'])$('#'+id).replaceChildren();
   tracks.clear();measure=[];stop();restore();
   $('#mineral').value='';$('#heatOn').checked=false
  }
  const previous=targetMap;
  targetMap=new Map();
  for(const b of bodies)if(active(b))targetMap.set(b.id,b);
  let persist=false;
  for(const p of route){
   const b=p.track?bodies.find(b=>active(b)&&b.track===p.track):targetMap.get(p.id);
   if(b&&b.id!==p.id)p.id=b.id;
   if(b){
    if(distance(p,b)>1&&data.time-lastSave>=15000)persist=true;
    Object.assign(p,coords(b))
   }else if(previous.has(p.id))persist=true
  }
  if(persist)save();
  sample();
  if(frontier.update(route))save()
 }
 function append(b,tool,show=true){
  if(!b||!pos(b).every(Number.isFinite))return;
  const arr=tool==='route'?route:measure;
  if(arr.length>=maxPoints){toast(loc('Не больше ')+maxPoints+loc(' точек'));return}
  const p=coords(b);
  if(tool==='route'&&active(b)&&b!==player){p.id=b.id;p.track=b.track;p.moving=true}
  if(arr.length&&distance(arr.at(-1),p)<.001){toast(loc('Точка уже добавлена'));return}
  arr.push(p);
  if(tool==='route')save();
  if(show)showTab(tool);else refresh();
  if(capture&&width<850)toast(loc('Точка ')+arr.length+' · '+p.name)
 }
 function stop(){
  capture=false;canvas.classList.remove('marking');$('#stopCapture').hidden=true;
  $('#capture').classList.remove('on');set('capture',loc('Выбирать на карте'));$('#snap').hidden=true
 }
 function fold(){stop();$('#tools').hidden=true;panel(true)}
 function showTab(next){
  if(next!==tab)stop();
  tab=next;
  if(width<850&&!$('#info').hidden)panel(true);
  $('#tools').hidden=false;
  for(const b of document.querySelectorAll('#toolTabs button')){
   const on=tab===b.dataset.tool;b.classList.toggle('on',on);$('#'+b.dataset.tool).hidden=!on
  }
  $('#points').hidden=!['route','measure'].includes(tab);
  $('#tools').scrollTop=0;desk.active(next);sample();refresh()
 }
 function click(x,y,b){
  if(!capture)return false;
  if(b?.items){openCluster(b);return true}
  if(!b){
   const [a,d,h]=center.map((n,i)=>n+((x-ox)*basis[0][i]+(oy-y)*basis[1][i])/scale);
   b={name:loc('Точка ')+(list().length+1),x:a,y:d,z:h}
  }
  append(b,tab,false);return true
 }
 function routeChanged(){
  if(tab==='route')save();
  sample();refresh()
 }
 function frame(){
  const items=list().slice();
  if(tab==='route'&&player)items.unshift(player);
  geology=0;showInfo();fit(items.map(p=>({...coords(p),radius:0})),5)
 }
 function reorder(){
  if(!player)return;
  const pool=route.slice();let from=player;
  route=[];
  while(pool.length){
   pool.sort((a,b)=>distance(from,a)-distance(from,b));
   from=pool.shift();route.push(from)
  }
  routeChanged()
 }
 function waypoint(title,note,fn){
  const row=el('div',null,'waypoint'),go=button(loc('Показать ')+title,title,fn);
  go.append(el('small',note));row.append(go);return row
 }
 function displayPoints(){
  const plan=tab==='route',items=list(),rows=[];
  let last=plan?player:null,sum=0,seconds=0;
  for(const [i,p] of items.entries()){
   const d=last?distance(last,p):0;
   sum+=d;
   const time=plan?frontier.travel(last,p,speed(),i===0):null;
   seconds+=time??Infinity;
   const state=p.moving?(targetMap.has(p.id)?loc(' · слежение'):loc(' · последняя позиция')):'';
   const row=waypoint((i+1)+'. '+p.name,(last?lengthText(d):loc('Старт'))+(plan&&last&&speed()?' · '+clock(time??Infinity):'')+state,()=>{
    geology=0;showInfo();follow=0;center=pos(p);draw()
   });
   row.firstChild.title=pos(p).map((x,j)=>'XYZ'[j]+' '+fmt(x,1)).join(' · ')+loc(' м');
   if(plan){
    const up=button(loc('Перенести выше'),'↑',()=>{[items[i],items[i-1]]=[items[i-1],p];routeChanged()});
    up.disabled=!i;row.append(up)
   }
   row.append(button(loc('Удалить точку'),'×',()=>{items.splice(i,1);routeChanged()}));rows.push(row);
   last=p
  }
  $('#legs').replaceChildren(...rows);
  for(const id of ['frame','erase','undoPoint','advance'])$('#'+id).disabled=!items.length;
  $('#nearest').disabled=items.length<2||!player;
  $('#fromMe').disabled=!player;
  if(plan){
   const arrival=Number.isFinite(seconds)&&seconds<1e9?new Date(Date.now()+seconds*1000).toLocaleString(languages.culture,{day:'numeric',month:'short',hour:'2-digit',minute:'2-digit',second:'2-digit'}):'—';
   set('plan',!items.length?loc('Добавьте цель на карте или из карточки'):!player?loc('Нет позиции игрока'):!speed()?loc('Укажите скорость от 0,1 до 100 000 м/с'):
    loc('Путь · ')+lengthText(sum)+'  /  '+items.length+loc(' эт.\nВ пути · ')+clock(seconds)+loc('\nETA по плану · ')+arrival);
   set('pursuit',items.length&&player?forecast(items[0]):'')
  }else{
   const diff=items.length>1?delta(items[0],items.at(-1)):null;
   set('reading',diff?loc('По участкам · ')+lengthText(sum)+loc('\nНапрямую · ')+lengthText(magnitude(diff))+'\n'+diff.map((v,i)=>'Δ'+'XYZ'[i]+' '+fmt(v)).join('  ')+loc(' м'):loc('Выберите две или больше точек'))
  }
 }

 // Only retain sampled objects of interest. A discontinuity starts a new segment.
 const tracks=new Map(),me='me';
 function subjects(){
  const subjects=new Map();
  if(player)subjects.set(me,player);
  const chosen=selectedShip(),first=targetMap.get(route[0]?.id);
  for(const b of [chosen,first])if(b&&b!==player)subjects.set(b.id,b);
  return subjects
 }
 function sample(){
  const now=data.time,live=subjects();
  for(const key of tracks.keys())if(!live.has(key))tracks.delete(key);
  if(!connected||!now||demo)return;
  for(const [key,b] of live){
   let points=tracks.get(key)||[],prev=points.at(-1);
   if(prev?.time===now)continue;
   if(prev&&now<prev.time){points=[];prev=null}
   const dt=prev?(now-prev.time)/1000:0;
   const d=prev?magnitude(sub(pos(b),prev.xyz)):0;
   const limit=Number.isFinite(b.speed)?Math.max(300,3*Math.max(prev?.speed||0,b.speed)):2500;
   const gap=!prev||prev.id!==b.id||dt>8||d>limit*dt+20;
   points.push({id:b.id,time:now,xyz:pos(b),gap,speed:b.speed});
   while(points.length>900||now-points[0].time>600000)points.shift();
   tracks.set(key,points)
  }
 }
 function velocity(key){
  const points=tracks.get(key),last=points?.at(-1);
  if(!connected||!last||last.time!==data.time||Date.now()-last.time>7000)return null;
  const body=key===me?player:targetMap.get(key);
  if(body?.velocity&&pos(body.velocity).every(Number.isFinite))return pos(body.velocity);
  if(last.gap)return null;
  let i=points.length-1;
  while(i>0&&!points[i].gap&&last.time-points[i].time<1600)i--;
  const dt=(last.time-points[i].time)/1000;
  if(dt<.15)return null;
  if(last.speed!=null&&last.speed<.05)return [0,0,0];
  return sub(last.xyz,points[i].xyz).map(x=>x/dt)
 }
 // |r + vt| = cruise * t. Only positive roots are reachable.
 function intercept(r,v,cruise){
  const a=dot(v,v)-cruise**2,b=2*dot(r,v),d=dot(r,r);
  if(!d)return 0;
  if(Math.abs(a)<1e-9)return b<0?-d/b:Infinity;
  const disc=b*b-4*a*d;
  if(disc<0)return Infinity;
  const q=-.5*(b+(b<0?-1:1)*Math.sqrt(disc));
  return Math.min(Infinity,...[q/a,d/q].filter(t=>t>0))
 }
 function forecast(p){
  const r=delta(player,p),d=magnitude(r);
  if(d<1)return loc('Первая точка достигнута');
  const v=velocity(me),target=p.moving?velocity(p.id):[0,0,0];
  if(!target)return loc('Нет скорости цели · план по последней позиции');
  const lines=[];
  if(v){
   const relative=sub(v,target),rate=dot(relative,r)/d;
   if(magnitude(v)>.05)lines.push(loc('Ваша скорость · ')+fmt(magnitude(v))+loc(' м/с'));
   const t=dot(relative,r)/dot(relative,relative);
   if(rate>.05){
    const miss=magnitude(r.map((x,i)=>x-relative[i]*t));
    lines.push(loc('Сближение · ')+fmt(rate)+loc(' м/с'));
    lines.push(miss<=1?loc('ETA по курсу · ')+clock(t):loc('Ближайший подход через ')+clock(t)+loc(' · промах ')+lengthText(miss))
   }else lines.push(rate<-.05?loc('Удаляемся от цели'):loc('Нет сближения'))
  }else lines.push(demo?loc('Демо · позиции неподвижны'):connected?loc('Ожидание замера движения'):loc('Нет свежих данных'));
  if(p.moving&&speed()){
   const t=intercept(r,target,speed());
   lines.push(Number.isFinite(t)?loc('Перехват с поворотом к цели · ')+clock(t):loc('На плановой скорости перехват невозможен'))
  }
  return lines.join('\n')
 }
 function trail(key){
  const cutoff=data.time-Number(value('minutes'))*60000;
  return (tracks.get(key)||[]).filter(p=>p.time>=cutoff)
 }
 const trackColor=key=>key===me?'#67efdf':'#cf9bff';
 function displayTracks(){
  const nodes=[];
  for(const [key,b] of subjects()){
   const points=trail(key),v=velocity(key);
   let total=0;
   for(let i=1;i<points.length;i++)if(!points[i].gap)total+=magnitude(sub(points[i].xyz,points[i-1].xyz));
   const node=el('div',(key===me?loc('Вы'):b.name)+' · '+(v?fmt(magnitude(v))+loc(' м/с'):loc('нет замера'))+
    loc('\nПуть · ')+lengthText(total)+(v?loc('\nПо курсу · ')+lengthText(magnitude(v)*Number(value('horizon'))):''),'trailStat');
   node.style.borderColor=trackColor(key);nodes.push(node)
  }
  $('#tracks').replaceChildren(...nodes)
 }

 // Score each filtered asteroid once, independent of both grouping layers.
 let deposits=[],mineralNames='',reference=1;
 function survey(){
  const names=new Set(),menu=$('#mineral');
  for(const b of bodies)if(b.kind==='asteroid')for(const name of discoveries(b)||[])names.add(name);
  const sorted=[...names].sort(),signature=JSON.stringify(sorted);
  if(signature!==mineralNames){
   mineralNames=signature;
   const prev=menu.value;
   menu.replaceChildren(new Option(loc('Все руды'),''),...sorted.map(name=>new Option(name,name)));
   if(names.has(prev))menu.value=prev
  }
  const ore=menu.value,volume=value('metric')==='volume';
  deposits=[];let total=0,unknown=0;
  for(const b of filtered){
   if(b.kind!=='asteroid'||b.stale)continue;
   const detected=discoveries(b);
   if(!detected?.length||(ore&&!detected.includes(ore)))continue;
   let weight=1;
   if(volume){
    const v=mapOre(b)?.volume,rows=materials(b);
    const fraction=ore?rows?.find(m=>m.name===ore)?.value/100:1;
    if(!rows?.length||!Number.isFinite(v)||!Number.isFinite(fraction)){unknown++;continue}
    weight=v*fraction;
    if(weight<=0)continue
   }
   deposits.push({b,weight});total+=weight
  }
  // Set the colour scale from the filtered survey, never the camera.
  // A distant super-rich asteroid must not extinguish every local signal.
  const weights=deposits.map(d=>d.weight).sort((a,b)=>a-b);
  reference=weights[Math.floor((weights.length-1)/2)]||1;
  if(tab!=='heat'||!open())return;
  const amount=n=>n>0&&n<.01?loc('< 0,01 м³'):'≈ '+fmt(n,2)+loc(' м³');
  set('totals',loc('Астероидов · ')+deposits.length+(volume?loc('\nОбъём · ')+amount(total)+(unknown?loc('\nСигналы без оценки · ')+unknown:''):''));
  const rich=volume&&value('ranking')==='rich';
  $('#ranking').hidden=!volume;
  const top=deposits.slice().sort((a,b)=>(rich?b.weight-a.weight:0)||nearestFirst(a.b,b.b)).slice(0,12);
  const rows=top.map(({b,weight})=>{
   const row=waypoint(b.name,(volume?amount(weight)+' · ':'')+lengthText(dist(b))+(b.lastSeen?loc(' · архив'):''),()=>{
    if(width<850)fold();select(b,true);near(b)
   });
   row.append(button(loc('Добавить в маршрут'),'+',()=>append(b,'route')));return row
  });
  $('#prospects').replaceChildren(...rows)
 }
 // Fixed-radius kernel in screen space. Merge points in the same bin before spreading them.
 const heatCanvas=document.createElement('canvas'),heatCtx=heatCanvas.getContext('2d');
 const ramp=[[25,96,191],[23,204,207],[255,222,97],[255,95,50]];
 const kernel=[];
 for(let y=-9;y<=9;y++)for(let x=-9;x<=9;x++){
  const r=x*x+y*y;
  if(r<81)kernel.push([x,y,(1-r/81)**3])
 }
 function heatmap(){
  if($('#heatOn').checked&&deposits.length)densityMap(deposits,reference)
 }
 function densityMap(sources,typical=1){
  const step=8,w=Math.ceil(width/step),h=Math.ceil(height/step),bins=new Map();
  for(const {b,weight} of sources){
   const p=project(pos(b));if(!p)continue;
   const x=Math.floor(p.x/step),y=Math.floor(p.y/step);
   if(x< -9||y< -9||x>=w+9||y>=h+9)continue;
   const key=(y+9)*(w+18)+x+9;
   bins.set(key,(bins.get(key)||0)+weight)
  }
  if(!bins.size)return;
  const density=new Float64Array(w*h),coverage=new Float32Array(w*h);
  for(const [key,weight] of bins){
   const x=key%(w+18)-9,y=Math.floor(key/(w+18))-9;
   for(const [dx,dy,k] of kernel){
    const u=x+dx,v=y+dy;
    if(u<0||v<0||u>=w||v>=h)continue;
    const i=u+v*w;
    density[i]+=weight*k;
    coverage[i]=Math.max(coverage[i],k)
   }
  }
  if(heatCanvas.width!==w||heatCanvas.height!==h){heatCanvas.width=w;heatCanvas.height=h}
  const img=heatCtx.createImageData(w,h);
  for(let i=0;i<density.length;i++)if(density[i]){
   // One typical find is cyan. At ten times its weight the colour
   // saturates. Opacity follows proximity, even for a tiny measured vein.
   const f=Math.min(3,Math.log10(1+10*density[i]/typical)*1.5),j=Math.min(2,Math.floor(f));
   for(let k=0;k<3;k++)img.data[i*4+k]=ramp[j][k]+(ramp[j+1][k]-ramp[j][k])*(f-j);
   img.data[i*4+3]=(150+15*f)*Math.sqrt(coverage[i])
  }
  heatCtx.putImageData(img,0,0);c.drawImage(heatCanvas,0,0,w*step,h*step)
 }
 function segment(a,b,color,dash=[]){
  if(!a||!b)return;
  c.setLineDash(dash);path([[a.x,a.y],[b.x,b.y]],color);c.setLineDash([])
 }
 function paths(){
  c.save();c.lineWidth=2;c.font='600 12px "Segoe UI"';c.textAlign='center';c.textBaseline='middle';
  for(const key of tracks.keys()){
   const color=trackColor(key);
   if($('#trailOn').checked){
    let last;
    for(const p of trail(key)){
     const q=project(p.xyz);
     if(!p.gap)segment(last,q,color+'af');
     last=q
    }
   }
   if($('#predictOn').checked){
    const v=velocity(key),b=key===me?player:targetMap.get(key);
    if(!b||!v||magnitude(v)<.05)continue;
    const end=project(advance(b,v,Number(value('horizon'))));
    segment(project(pos(b)),end,color,[5,5]);
    if(end)circle(end.x,end.y,5,'#081420',color)
   }
  }
  const first=route[0];
  if($('#predictOn').checked&&player&&first?.moving&&speed()){
   const v=velocity(first.id);
   if(v){
    const t=intercept(delta(player,first),v,speed());
    if(t>0&&t<=Number(value('horizon'))&&magnitude(v)>.05){
     const q=project(advance(first,v,t));
     if(q){
      segment(project(pos(player)),q,'#ffe195',[2,5]);
      circle(q.x,q.y,6,'#16202c','#ffe195');c.fillStyle='#ffe195';
      c.fillText(loc('Перехват · ')+clock(t),q.x,q.y-15)
     }
    }
   }
  }
  for(const points of [route,measure]){
   const planned=points===route,color=planned?'#85c9ff':'#ffda76';
   let prev=planned&&player?project(pos(player)):null;
   for(const p of points){
    const q=project(pos(p));
    segment(prev,q,color,planned?[10,4]:[]);prev=q
   }
  }
  c.restore()
 }
 function pins(){
  c.save();c.font='bold 12px "Segoe UI"';c.textAlign='center';c.textBaseline='middle';c.lineWidth=1.5;
  for(const points of [route,measure]){
   const planned=points===route,color=planned?'#85c9ff':'#ffda76';
   for(const [i,p] of points.entries()){
    const q=project(pos(p));if(!q)continue;
    const x=q.x-15,y=q.y+(planned?-17:17);
    segment(q,{x,y},color);circle(x,y,10,'#091526',color);c.fillStyle=color;c.fillText(i+1,x,y)
   }
  }
  c.restore()
 }
 function refresh(){
  if($('#heatOn').checked||(open()&&tab==='heat'))survey();
  if(open()){
   frontier.refresh(tab);
   if(tab==='track')displayTracks();
   if(tab==='route'||tab==='measure')displayPoints()
  }
  draw()
 }
 function update(found){
  filtered=found;worldUpdate();refresh()
 }
 function init(){
  $('#toolsMini').onclick=()=>showTab(tab);
  $('#toCatalog').onclick=()=>desk.go('objects');
  $('#foldTools').onclick=()=>desk.go('off');
  $('#toolTabs').onclick=e=>{if(e.target.dataset.tool)showTab(e.target.dataset.tool)};
  $('#addRoute').onclick=()=>append(current(),'route');
  $('#addMeasure').onclick=()=>append(current(),'measure');
  $('#fromMe').onclick=()=>append(player,'measure');
  $('#capture').onclick=()=>{
   if(capture){stop();return}
   capture=true;canvas.classList.add('marking');$('#capture').classList.add('on');set('capture',loc('Готово'));
   $('#snap').hidden=false;$('#stopCapture').hidden=false;
   if(width<850){$('#tools').hidden=true;panel(true)}
  };
  $('#stopCapture').onclick=()=>{stop();showTab(tab)};
  $('#frame').onclick=frame;
  $('#nearest').onclick=reorder;
  $('#advance').onclick=()=>{route.shift();routeChanged()};
  $('#undoPoint').onclick=()=>{list().pop();routeChanged()};
  $('#erase').onclick=()=>{list().length=0;routeChanged()};
  $('#clearTracks').onclick=()=>{tracks.clear();sample();refresh()};
  $('#cruise').oninput=refresh;$('#cruise').onchange=save;
  for(const id of ['mineral','metric','heatOn','ranking','trailOn','predictOn','minutes','horizon'])$('#'+id).onchange=refresh;
  window.addEventListener('pagehide',()=>{if(route.some(p=>p.id))save()})
 }
 function mining(points){
  if(route.length&&!confirm(loc('Заменить текущий маршрут точками добычи?')))return;
  route=points;showTab('route');routeChanged();frame()
 }
 return {init,update,click,heatmap,densityMap,paths,pins,stop,fold,open,showTab,refresh,append,mining,tactical:()=>showTab('tactical'),capturing:()=>capture}
})();
