'use strict';
// The server sends a compact survey only when the player opens this panel.
// Cell adjacency is computed in the asteroid's own coordinate system.
const veins=(()=>{
 let key='',version='',opened=false,pending=null,grid=null,groups=[],anchor='',entry=null,focus=null,failed=false;
 let layer=false,slice=-1,missing=[],page=0,expiry=0;
 const posKey=p=>[p.i,p.j,p.k].join(',');
 const dist2=(a,b)=>(a.x-b.x)**2+(a.y-b.y)**2+(a.z-b.z)**2;
 const volume=n=>n==null?'—':'≈ '+fmt(n,2)+loc(' м³');
 const btn=(text,fn,cl)=>{const b=el('button',text,cl);b.onclick=fn;return b};
 const note=t=>el('div',t,'note');
 const refresh=()=>{showInfo();draw()};
 function reset(){
  pending?.abort();pending=grid=entry=focus=null;groups=[];opened=layer=failed=false;
  key=version=anchor='';slice=-1;missing=[];page=expiry=0
 }
 function partition(cells,field=true){
  const pool=new Map(),result=[];
  for(const p of cells){
   if(!pool.has(p.name))pool.set(p.name,[]);
   pool.get(p.name).push(p)
  }
  for(const [name,list] of pool){
   const todo=new Set(list),by=new Map();
   if(field)for(const p of list)by.set(posKey(p),p);
   for(const first of list){
    if(!todo.delete(first))continue;
    const parts=[first];
    for(let h=0;h<parts.length;h++){
     const p=parts[h];
     if(field){
      for(const [i,j,k] of [[1,0,0],[-1,0,0],[0,1,0],[0,-1,0],[0,0,1],[0,0,-1]]){
       const q=by.get([p.i+i,p.j+j,p.k+k].join(','));
       if(q&&todo.delete(q))parts.push(q)
      }
     }else{
      // Admin detector sites are world bounds, at most 512 per query.
      for(const q of todo){
       const gaps=['x','y','z'].map(a=>Math.abs(p[a]-q[a])-(p['d'+a]+q['d'+a])/2);
       if(gaps.every(g=>g<=.001)&&gaps.filter(g=>g>=-.001).length<=1){parts.push(q);todo.delete(q)}
      }
     }
    }
    let initial=0,left=0,dirty=false;
    const deltas=new Map();
    for(const p of parts){
     initial+=p.initial;left+=p.left;dirty||=!!p.dirty;
     for(const d of p.history||[])deltas.set(d.time,(deltas.get(d.time)||0)+d.delta)
    }
    if(parts.some(p=>!Number.isFinite(p.left)))left=null;
    const history=[...deltas].sort((a,b)=>b[0]-a[0]).filter(d=>Math.abs(d[1])>.000001);
    const loss=initial>0&&left!=null?Math.max(0,Math.min(100,(1-left/initial)*100)):null;
    result.push({name,parts,initial,left,history,loss,dirty})
   }
  }
  return result.sort((a,b)=>(b.left||0)-(a.left||0)||b.initial-a.initial)
 }
 function fromSites(b,sites){
  const totals=new Map(),weights=new Map();
  for(const m of b.ore?.materials||[])totals.set(m.name,b.ore.volume*m.value/100);
  const weight=s=>Math.max(.001,s.dx*s.dy*s.dz);
  for(const s of sites)weights.set(s.name,(weights.get(s.name)||0)+weight(s));
  return partition(sites.map(s=>({...s,initial:0,left:s.volume??(totals.has(s.name)?totals.get(s.name)*weight(s)/weights.get(s.name):null)})),false)
 }
 function choose(b,g,surface){
  if(!g||g.dirty||b.stale||g.left===0||g.left==null&&grid)return null;
  const candidates=g.parts.filter(p=>!grid||p.left>0);
  let best=Infinity,target,point,index;
  // Prefer a short bore to a substantial part of this deposit. This
  // compares measured surfaces only, including possible interior caves.
  const peak=Math.max(1,...candidates.map(p=>p.left||0));
  for(const p of candidates){
   const penalty=1+.3*(1-(p.left||0)/peak);
   if(!surface?.length){
    const score=(p.depth>0?p.depth:Math.max(1,b.radius-Math.sqrt(dist2(b,p))))*penalty;
    if(score<best){best=score;target=p;point=p}
   }else for(let i=0;i<surface.length;i++){
    const s=surface[i],d=dist2(s,p);
    const score=d*penalty;
    if(score<best){best=score;point=s;index=i;target=p}
   }
  }
  return point?{point,index,target}:null
 }
 function gaps(model,level){
  if(!model?.frame||!model.covered)return [];
  const f=model.frame,mask=atob(model.covered),list=[];
  const step=level<0?Math.max(1,Math.ceil(Math.max(f.nx,f.ny,f.nz)/6)):1;
  const used=new Set();
  for(let k=0;k<f.nz;k++){
   if(level>=0&&level!==k)continue;
   for(let j=0;j<f.ny;j++)for(let i=0;i<f.nx;i++){
    const n=i+f.nx*(j+f.ny*k);
    if(mask.charCodeAt(n>>3)&(1<<(n&7)))continue;
    const bucket=Math.floor(i/step)+64*(Math.floor(j/step)+64*Math.floor(k/step));
    if(used.has(bucket))continue;
    used.add(bucket);
    const at=a=>f.origin[a]+i*f.u[a]+j*f.v[a]+k*f.w[a];
    list.push([at('x'),at('y'),at('z')])
   }
  }
  return list
 }
 function load(b,d){
  const id=[b.id,data.sessionKey,data.mode.revision,d.gridVersion].join('&');
  if(id===version||pending||failed||Date.now()<expiry)return;
  const req=pending=new AbortController();
  fetch('/api/geology?'+id,{signal:req.signal,cache:'no-store'}).then(async r=>{
   if(!r.ok)throw Error(String(r.status));
   const model=await r.json();
   if(pending!==req)return;
   grid=model;version=id;groups=partition(grid.cells);focus=entry=null;
   missing=layer?gaps(grid,slice):[]
  }).catch(e=>{
   if(pending!==req)return;
   if(e.message==='409')expiry=Date.now()+500;else failed=true
  }).finally(()=>{if(pending===req){pending=null;refresh()}})
 }
 function openMap(b){geology=b.id;pickedSite=siteFilter='';fit([b],10);refresh()}
 function card(box,b,d){
  const next=[data.sessionKey,data.worldKey,data.mode?.revision,b?.id].join('/');
  if(key!==next){reset();key=next}
  if(!d||b?.kind!=='asteroid'||!d.gridVersion&&!d.sites?.length){focus=entry=null;missing=[];return}
  const wrap=el('div',null,'veins');
  const heading=btn(loc('Месторождения')+(opened?'  ▴':'  ▾'),()=>{
   opened=!opened;
   if(!opened){layer=false;focus=entry=null;anchor='';if(geology===b.id)geology=0}
   refresh()
  },'veinsOpen');
  heading.setAttribute('aria-expanded',String(opened));wrap.append(heading);box.append(wrap);
  if(!opened)return;
  if(d.gridVersion){
   load(b,d);
   if(version!==[b.id,data.sessionKey,data.mode.revision,d.gridVersion].join('&')){
    focus=entry=null;missing=[];
    if(failed)wrap.append(btn(loc('Повторить'),()=>{failed=false;refresh()}));
    else wrap.append(note(loc('Загрузка…')));
    return
   }
  }else{
   grid=null;groups=fromSites(b,d.sites);
   wrap.append(note(loc('Оценка по габаритам. История доступна для замеров детектором.')))
  }
  if(grid?.frame&&b.explored<100){
   const toggle=btn(loc('Неисследованные области'),()=>{
    layer=!layer||geology!==b.id;missing=layer?gaps(grid,slice):[];
    if(layer)openMap(b);else refresh()
   },'unknownLayer');
   toggle.setAttribute('aria-pressed',String(layer&&geology===b.id));
   wrap.append(toggle);
   if(layer){
    const nav=el('div',null,'line');
    const move=n=>{slice=n;missing=gaps(grid,n);if(geology!==b.id)openMap(b);else refresh()};
    const prev=btn('−',()=>move(slice-1)),next=btn('+',()=>move(slice+1));
    prev.disabled=slice<0;next.disabled=slice>=grid.frame.nz-1;
    nav.append(prev,btn(slice<0?loc('Обзор'):loc('Слой')+' '+(slice+1)+' / '+grid.frame.nz,()=>move(-1)),next);
    wrap.append(nav,note(loc('Фиолетовые точки — нет замера. В обзоре показана часть точек. Порода не подтверждена.')))
   }
  }else{layer=false;missing=[]}
  const shown=groups.filter(g=>!grid||visibleAmount(g.left??g.initial)||g.initial>hideOreBelow);
  if(!shown.length){wrap.append(note(loc('Нет видимых месторождений')));focus=entry=null;return}
  const index=shown.findIndex(g=>g.parts.some(p=>siteKey(p)===anchor));
  const active=shown[index];
  if(focus!==active){
   focus=active;entry=choose(b,focus,grid?.surface)
  }
  if(!active||b.stale)entry=null;
  else if(!entry&&!active.dirty&&active.left!==0)entry=choose(b,active,grid?.surface);
  const pageSize=6;
  page=Math.min(page,Math.floor((shown.length-1)/pageSize));
  if(shown.length>pageSize){
   const prev=btn('←',()=>{page--;refresh()}),next=btn('→',()=>{page++;refresh()});
   prev.disabled=!page;next.disabled=(page+1)*pageSize>=shown.length;
   const nav=el('div',null,'line');nav.append(prev,el('span',(page+1)+' / '+Math.ceil(shown.length/pageSize)),next);wrap.append(nav)
  }
  for(const g of shown.slice(page*pageSize,page*pageSize+pageSize)){
   const row=btn('',()=>{
    anchor=g===active&&geology===b.id?'':siteKey(g.parts[0]);openMap(b);
    if(anchor)$('#details .veinDetails')?.scrollIntoView({block:'nearest'})
   },'vein');
   row.setAttribute('aria-pressed',String(g===active));
   const title=el('strong',g.name+' · '+loc('Ячеек')+' '+g.parts.length);
   title.style.color=siteTint(g.name);
   row.append(title,el('span',volume(g.left)));
   if(g.loss!=null&&!g.dirty){
    const meter=el('i');meter.style.setProperty('--left',(100-g.loss)+'%');row.append(meter)
   }
   wrap.append(row)
  }
  if(!active)return;
  const panel=el('div',null,'veinDetails');
  wrap.append(panel);
  panel.append(el('strong',active.name+' · '+loc('Ячеек')+' '+active.parts.length));
  const line=(title,value)=>{const r=el('div',null,'line');r.append(el('span',title),el('b',value));panel.append(r)};
  if(grid)line(loc('Исходный объём'),volume(active.initial));
  line(loc('Осталось'),volume(active.left));
  if(active.loss!=null&&!active.dirty)line(loc('Выработка'),'≈ '+fmt(active.loss,1)+' %');
  if(grid){
   panel.append(note(loc('Изменения по замерам, м³')));
   for(const [time,delta] of active.history.slice(0,8))
    line(new Date(time).toLocaleString(languages.culture,{day:'2-digit',month:'2-digit',hour:'2-digit',minute:'2-digit'}),(delta>0?'+':'')+fmt(delta,2));
   if(!active.history.length)panel.append(note(loc('Нет записанных изменений')))
  }
  if(!entry)return;
  const {point,index:at,target}=entry;
  const title=at!=null?loc('Начало бурения'):loc('Цель в руде · поверхность неизвестна');
  const dest={...point,name:title+' · '+b.name+' · '+active.name};
  panel.append(btn(title,()=>openMap(b),'drillPoint'),el('div',pos(point).map(Math.round).join(' · '),'drillCoords'));
  if(at!=null)panel.append(note(loc('До центра ячейки')+' ≈ '+lengthText(Math.sqrt(dist2(target,point)))+'. '+loc('Возможна внутренняя полость.')));
  panel.append(btn(loc('+ В маршрут'),()=>expedition.append(dest,'route')));
  const gps=at!=null?'surface/'+d.gridVersion+'/'+at:d.sites?.find(s=>siteKey(s)===siteKey(point))?.gps;
  if(gps&&canAddGps(b)){
   const mark=btn(loc('+ Добавить маркер в игру'),()=>gpsAction(b,'add',{gps}),'drillGps');
   mark.disabled=!connected||!!gpsPending||!!awaitingGps;
   panel.append(mark)
  }
 }
 function paint(){
  if(!opened)return;
  c.save();
  if(layer){
   c.fillStyle='#c792ffab';
   for(const v of missing){const p=project(v);if(p)c.fillRect(p.x-2,p.y-2,4,4)}
  }
  if(focus){
   c.fillStyle=siteTint(focus.name);
   for(const q of focus.parts){
    const p=project(pos(q));if(!p)continue;
    if(q.left===0||q.dirty){c.strokeStyle=q.dirty?'#ff8062':'#8192aa';c.strokeRect(p.x-3,p.y-3,6,6)}
    else c.fillRect(p.x-3,p.y-3,6,6)
   }
  }
  if(entry){
   const p=project(pos(entry.point)),q=project(pos(entry.target));
   if(p&&q){
    c.lineWidth=2;c.strokeStyle='#6affd3';c.beginPath();c.moveTo(p.x,p.y);c.lineTo(q.x,q.y);c.stroke();
    circle(p.x,p.y,10,'#09232b','#6affd3');
    c.beginPath();c.moveTo(p.x-5,p.y);c.lineTo(p.x+5,p.y);c.moveTo(p.x,p.y-5);c.lineTo(p.x,p.y+5);c.stroke()
   }
  }
  c.restore()
 }
 return {card,reset,paint,partition,choose,gaps,visible:()=>opened&&!!(focus||layer)}
})();
