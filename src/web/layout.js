'use strict';
// All coordinates are grid cells. WebGL draws only on demand and reuses the
// same vertex buffer while orbiting. A separate ID pass handles picking.
const shipLayout=(()=>{
 const get=id=>document.getElementById(id);
 const sub=(a,b)=>a.map((x,i)=>x-b[i]),dot=(a,b)=>a[0]*b[0]+a[1]*b[1]+a[2]*b[2];
 const cross=(a,b)=>[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]];
 const unit=v=>v.map(x=>x/(Math.hypot(...v)||1));
 const rgb=hex=>[1,3,5].map(i=>parseInt(hex.slice(i,i+2),16)/255);
 const average=(a,b)=>a.map((x,i)=>(x+b[i])/2);
 const hullColor='#9bb6ce',dim='#32485e',red='#ff626e',amber='#ffc461',teal='#4ddfcd',blue='#6db4ff';
 const palette=[teal,blue,'#c397ff','#e9cd62','#e891ca','#8cd899'];
 const corners=(lo,hi)=>Array.from({length:8},(_,i)=>lo.map((x,j)=>i&(1<<j)?hi[j]:x));
 // One convex hull per physical part. Cell occupancy is the fallback.
 function hull(points){
  if(points.length<4)return [];
  const p=points[0],q=points[1];
  const r=points.find(v=>Math.hypot(...cross(sub(q,p),sub(v,p)))>0);
  if(!r)return [];
  const n=cross(sub(q,p),sub(r,p)),s=points.find(v=>dot(n,sub(v,p))!==0);
  if(!s)return [];
  const middle=average(average(p,q),average(r,s));
  function face(a,b,c){
   let normal=cross(sub(b,a),sub(c,a));
   if(dot(normal,sub(middle,a))>0){[b,c]=[c,b];normal=normal.map(x=>-x)}
   return {v:[a,b,c],normal}
  }
  let triangles=[face(p,q,r),face(p,q,s),face(p,r,s),face(q,r,s)];
  for(const x of points){
   const boundary=new Map();
   triangles=triangles.filter(t=>{
    if(dot(t.normal,sub(x,t.v[0]))<=0)return true;
    for(let j=0;j<3;j++){
     const a=t.v[j],b=t.v[(j+1)%3];
     if(!boundary.delete(b+'|'+a))boundary.set(a+'|'+b,[a,b])
    }
    return false
   });
   for(const [a,b] of boundary.values())triangles.push(face(a,b,x));
  }
  return triangles
 }
 function geometry(shape){
  const box=corners([0,0,0],shape.size);
  let faces=[];
  if(shape.solids?.length){
   for(const part of shape.solids){
    const unique=new Map();
    for(let i=0;i<part.length;i+=3){
     const p=part.slice(i,i+3);unique.set(p.join(','),p)
    }
    const triangles=hull([...unique.values()]);
    if(!triangles.length){faces=[];break}
    faces.push(...triangles)
   }
  }
  if(!faces.length&&shape.parts?.length){
   const pts=[],v=shape.parts;
   for(let i=0;i<v.length;i+=6)pts.push(...corners(v.slice(i,i+3),v.slice(i+3,i+6)));
   // Extreme points first. Reduces both hull work and internal coplanar edges.
   const tips=new Set();
   const scaled=pts.map(p=>p.map((x,i)=>x/shape.size[i]));
   for(let x=-1;x<=1;x++)for(let y=-1;y<=1;y++)for(let z=-1;z<=1;z++){
    if(!(x||y||z))continue;
    const dir=[x,y,z];let best=-Infinity,at=0;
    for(let i=0;i<pts.length;i++){
     const d=dot(scaled[i],dir);
     if(d>best){best=d;at=i}
    }
    tips.add(pts[at].join(','))
   }
   faces=hull([...tips].map(k=>k.split(',').map(Number)));
  }
  if(!faces?.length)faces=hull(box);
  const mesh=[];
  for(const t of faces){
   const n=unit(t.normal),light=.74+.19*n[1]+.12*n[2]-.09*n[0];
   for(const p of t.v)mesh.push(...p.map((x,i)=>x+(shape.size[i]/2-x)*.018),light)
  }
  return mesh
 }
 function network(nodes){
  const byId=new Map(nodes.map(n=>[n.id,n])),adj=new Map(),links=new Map(),off=new Set(),joined=new Set();
  for(const n of nodes){
   adj.set(n.id,[]);
   if(!n.enabled)off.add(n.block)
  }
  let unknown=0;
  for(const n of nodes)for(let j=0;j<n.edges.length;j+=2){
   const to=byId.get(n.edges[j]);if(!to){unknown++;continue}
   const key=Math.min(n.id,to.id)+':'+Math.max(n.id,to.id);
   const enabled=!!(n.enabled&&to.enabled&&n.edges[j+1]);
   if(enabled){adj.get(n.id).push(to.id);adj.get(to.id).push(n.id)}
   if(!links.get(key)?.enabled)links.set(key,{a:n.block,b:to.block,enabled})
  }
  const bad=new Set(off),groups=[],seen=new Set(),part=new Map();
  for(const l of links.values())if(!l.enabled){bad.add(l.a);bad.add(l.b)}else{joined.add(l.a);joined.add(l.b)}
  for(const n of nodes){
   if(seen.has(n.id)||!n.enabled)continue;
   const blocks=new Set(),todo=[n.id];seen.add(n.id);
   while(todo.length){
    const id=todo.pop();blocks.add(byId.get(id).block);
    for(const next of adj.get(id))if(!seen.has(next)){todo.push(next);seen.add(next)}
   }
   groups.push(blocks)
  }
  groups.sort((a,b)=>b.size-a.size);
  groups.forEach((group,i)=>group.forEach(block=>{if(!part.has(block))part.set(block,i)}));
  const isolated=new Set([...part.keys()].filter(b=>!joined.has(b)));
  return {part,groups,bad,isolated,unknown,links:[...links.values()]}
 }
 function renderer(canvas){
  const gl=canvas.getContext('webgl',{antialias:true,alpha:true,preserveDrawingBuffer:false});
  if(!gl)return software(canvas);
  function shader(type,src){
   const s=gl.createShader(type);gl.shaderSource(s,src);gl.compileShader(s);
   if(!gl.getShaderParameter(s,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(s));
   return s
  }
  const program=gl.createProgram();
  gl.attachShader(program,shader(gl.VERTEX_SHADER,`
   attribute vec3 xyz,color;
   attribute float id;
   uniform vec3 origin,right,up,eye;
   uniform vec2 scale,pan;
   uniform float pick,focus;
   varying vec3 shade;
   void main(){
    vec3 v=xyz-origin;
    gl_Position=vec4(vec2(dot(v,right),dot(v,up))*scale+pan,-dot(v,eye),1.);
    vec3 code=vec3(mod(id,256.),mod(floor(id/256.),256.),floor(id/65536.))/255.;
    shade=pick>0.?code:(id==focus?vec3(1.,.95,.43):color);
   }`));
  gl.attachShader(program,shader(gl.FRAGMENT_SHADER,`
   precision mediump float;
   varying vec3 shade;
   void main(){gl_FragColor=vec4(shade,1.);}`));
  gl.linkProgram(program);
  if(!gl.getProgramParameter(program,gl.LINK_STATUS))throw Error('WebGL');
  gl.useProgram(program);gl.disable(gl.DITHER);
  const buffer=gl.createBuffer();gl.bindBuffer(gl.ARRAY_BUFFER,buffer);
  for(const [key,n,start] of [['xyz',3,0],['color',3,12],['id',1,24]]){
   const a=gl.getAttribLocation(program,key);gl.enableVertexAttribArray(a);gl.vertexAttribPointer(a,n,gl.FLOAT,false,28,start)
  }
  const u=key=>gl.getUniformLocation(program,key);
  let tris=0,lines=0;
  function upload(vertices,count){
   gl.bufferData(gl.ARRAY_BUFFER,vertices,gl.STATIC_DRAW);
   tris=count;lines=vertices.length/7-count
  }
  function draw(v,point){
   gl.viewport(0,0,canvas.width,canvas.height);
   for(const k of ['origin','right','up','eye'])gl.uniform3fv(u(k),v[k]);
   for(const k of ['scale','pan'])gl.uniform2fv(u(k),v[k]);
   gl.uniform1f(u('pick'),point?1:0);gl.uniform1f(u('focus'),v.selected+1);
   gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
   gl.enable(gl.DEPTH_TEST);gl.drawArrays(gl.TRIANGLES,0,tris);
   if(point){
    const p=new Uint8Array(4);
    gl.readPixels(Math.floor(point[0]*canvas.width),canvas.height-1-Math.floor(point[1]*canvas.height),1,1,gl.RGBA,gl.UNSIGNED_BYTE,p);
    return p[0]+p[1]*256+p[2]*65536-1
   }
   gl.disable(gl.DEPTH_TEST);if(lines)gl.drawArrays(gl.LINES,tris,lines)
  }
  return {upload,draw,budget:4000000}
 }
 // Orthographic fallback for browsers without GPU acceleration.
 function software(canvas){
  const ctx=canvas.getContext('2d');
  let buf,count;
  return {budget:1100000,upload(b,n){buf=b;count=n*7},draw(v,click){
   const w=canvas.width,h=canvas.height,rows=[];
   function project(i){
    const x=buf[i]-v.origin[0],y=buf[i+1]-v.origin[1],z=buf[i+2]-v.origin[2];
    const d=a=>x*a[0]+y*a[1]+z*a[2];
    return [(1+v.pan[0]+v.scale[0]*d(v.right))*w/2,(1-v.pan[1]-v.scale[1]*d(v.up))*h/2,d(v.eye)]
   }
   ctx.clearRect(0,0,w,h);
   for(let i=0;i<count;i+=21){
    const a=project(i),b=project(i+7),c=project(i+14);
    if((b[0]-a[0])*(c[1]-a[1])>=(b[1]-a[1])*(c[0]-a[0]))continue;
    rows.push([a[2]+b[2]+c[2],a,b,c,i])
   }
   rows.sort((a,b)=>a[0]-b[0]);let id=-1;
   const color=i=>'rgb('+[3,4,5].map(k=>Math.round(buf[i+k]*255)).join(',')+')';
   for(const [,a,b,c,i] of rows){
    ctx.beginPath();ctx.moveTo(a[0],a[1]);ctx.lineTo(b[0],b[1]);ctx.lineTo(c[0],c[1]);ctx.closePath();
    if(click&&ctx.isPointInPath(click[0]*w,click[1]*h))id=buf[i+6]-1;
    ctx.fillStyle=buf[i+6]===v.selected+1?'#fff36b':color(i);ctx.fill()
   }
   for(let i=count;i<buf.length;i+=14){
    const a=project(i),b=project(i+7);ctx.beginPath();ctx.moveTo(a[0],a[1]);ctx.lineTo(b[0],b[1]);ctx.strokeStyle=color(i);ctx.stroke()
   }
   return id
  }}
 }
 const modal=get('layout'),canvas=get('shipCanvas'),axis=get('sliceAxis'),at=get('sliceAt'),slice=get('sliceMode');
 const isolate=get('layoutIsolate'),items=get('layoutItem'),status=get('layoutStatus');
 const paint=get('layoutPaint'),paintKey='orbita.layout.paint';
 try{paint.checked=localStorage.getItem(paintKey)==='1'}catch{}
 paint.onchange=()=>{
  try{localStorage.setItem(paintKey,paint.checked?'1':'0')}catch{}
  if(model)changeMode(mode)
 };
 let source,sessionKey,generation=0,gpu,model,blocks=[],stocks,net,lo,hi,mode='hull',selected=-1,colors=[];
 let zoom=1,heading=-.62,pitch=.43,pan=[0,0],drag,frame,diameter,origin,shown=new Set(),dirty=false;
 function prepareMesh(){
  if(dirty){dirty=false;rebuildMesh()}
 }
 function schedule(rebuild=false){
  dirty||=rebuild;
  if(!frame)frame=requestAnimationFrame(()=>{
   frame=0;if(!modal.open||!model)return;
   try{
    prepareMesh();
    gpu.draw(view())
   }catch(e){status.textContent=loc('Ошибка отрисовки схемы');console.error(e)}
  })
 }
 function view(){
  const w=canvas.clientWidth||1,h=canvas.clientHeight||1,dpr=Math.min(devicePixelRatio||1,1.75);
  if(canvas.width!==Math.round(w*dpr)||canvas.height!==Math.round(h*dpr)){
   canvas.width=Math.round(w*dpr);canvas.height=Math.round(h*dpr)
  }
  const right=[Math.cos(heading),0,-Math.sin(heading)],eye=[Math.sin(heading)*Math.cos(pitch),Math.sin(pitch),Math.cos(pitch)*Math.cos(heading)];
  const k=1.85*zoom*Math.min(w,h)/diameter;
  return {right,up:cross(eye,right),eye:eye.map(x=>x/(diameter*1.1)),scale:[k/w,k/h],origin,pan,selected}
 }
 function fit(){
  pan=[0,0];origin=average(lo,hi);zoom=1;schedule()
 }
 function face(s){
  [heading,pitch]=({XY:[0,0],XZ:[0,Math.PI/2],YZ:[Math.PI/2,0],'3D':[-.62,.43]})[s];
  for(const b of modal.querySelectorAll('[data-face]'))b.classList.toggle('on',b.dataset.face===s);
  fit()
 }
 function setup(m){
  if(!m.cells?.length||m.cells.length%6)throw Error(loc('Нет блоков для просмотра.'));
  gpu??=renderer(canvas);
  lo=[Infinity,Infinity,Infinity];hi=lo.map(x=>-x);blocks=[];stocks=new Map();
  const counts=new Map(),meshes=m.shapes.map(geometry);
  for(let i=0;i<m.cells.length;i+=6){
   const p=m.cells.slice(i,i+3),key=m.cells[i+3],s=m.shapes[key],end=p.map((x,j)=>x+s.size[j]);
   for(let k=0;k<3;k++){lo[k]=Math.min(lo[k],p[k]);hi[k]=Math.max(hi[k],end[k])}
   const tint=m.palette?.[m.paint?.[i/6]];
   blocks.push({p,end,center:average(p,end),mesh:meshes[key],name:s.name,health:m.cells[i+4],build:m.cells[i+5],tint})
  }
  for(const row of m.stock){
   if(!stocks.has(row.block))stocks.set(row.block,[]);
   stocks.get(row.block).push(row);
   const item=counts.get(row.key)||{label:row.name,amount:0};item.amount+=row.amount;counts.set(row.key,item)
  }
  const last=items.value;
  items.replaceChildren(new Option(loc('Все грузы'),''));
  for(const [key,k] of [...counts].sort((a,b)=>a[1].label.localeCompare(b[1].label)))
   items.add(new Option(k.label+' · '+fmt(k.amount,2),key));
  if(counts.has(last))items.value=last;
  net=network(m.nodes);diameter=Math.max(1,Math.hypot(...sub(hi,lo)));selected=-1;
  get('layoutStamp').textContent=loc('Снимок · ')+new Date(m.time).toLocaleTimeString(languages.culture);
  get('layoutCount').textContent=fmt(blocks.length,0)+loc(' блоков · ')+sub(hi,lo).map(x=>fmt(x*.25,2)).join(' × ')+loc(' м')+
   (m.missing?loc(' · неполных записей ')+m.missing:'')+(m.simplified?loc(' · упрощено форм ')+m.simplified:'');
  model=m;slice.value='all';resetSlice();face('3D');changeMode(mode);
 }
 function resetSlice(){
  const j=+axis.value;
  at.min=lo[j];at.max=hi[j]-1;at.value=Math.floor((lo[j]+hi[j]-1)/2);schedule(true)
 }
 function changeMode(s){
  mode=s;
  for(const b of modal.querySelectorAll('[data-layer]'))b.classList.toggle('on',b.dataset.layer===s);
  items.hidden=s!=='cargo';get('isolateRow').hidden=s==='hull';
  get('paintRow').hidden=s!=='hull';
  const legend=get('layoutLegend');legend.replaceChildren();
  function row(color,text){
   const r=el('div'),chip=el('i');chip.style.background=color;r.append(chip,document.createTextNode(text));legend.append(r)
  }
  const damaged=b=>b.health>=0&&b.health<1000,unfinished=b=>b.build>=0&&b.build<1000;
  colors=blocks.map((b,i)=>{
   if(s==='hull')return paint.checked?(b.tint||hullColor):(stocks.has(i)?blue:hullColor);
   if(s==='health')return damaged(b)?red:unfinished(b)?amber:null;
   if(s==='cargo')return stocks.get(i)?.some(a=>!items.value||a.key===items.value)?teal:null;
   if(net.bad.has(i))return red;
   if(net.isolated.has(i))return amber;
   return net.part.has(i)?palette[net.part.get(i)%palette.length]:null
  });
  if(s==='hull'){
   if(paint.checked){
    const painted=blocks.filter(b=>b.tint).length;
    legend.append(el('div',loc('Окрашено · ')+fmt(painted,0)+loc(' из ')+fmt(blocks.length,0)));
    if(painted<blocks.length)row(hullColor,loc('Без заданного цвета'))
   }else{
    row(hullColor,loc('Установленные блоки'));row(blue,loc('Блоки с грузом · ')+stocks.size)
   }
  }else if(s==='health'){
   row(red,loc('Повреждены · ')+blocks.filter(damaged).length);row(amber,loc('Недостроены · ')+blocks.filter(unfinished).length)
  }else if(s==='cargo')row(teal,loc('Блоков с грузом · ')+colors.filter(Boolean).length);
  else if(!model.network)legend.textContent=loc('Граф конвейеров недоступен.');
  else{
   row(teal,loc('Участков сети · ')+net.groups.length);
   row(red,loc('Отключено или есть разрыв · ')+net.bad.size);
   row(amber,loc('Без активных соседей · ')+net.isolated.size);
   legend.append(el('small',loc('Цветом разделены участки внутри конструкции. Отдельная ветвь может быть штатной. Фильтры грузов и внешние стыковки не учитываются.')+(net.unknown?loc(' Неполных связей · ')+net.unknown:'')))
  }
  schedule(true)
 }
 function choose(i,focus=false){
  selected=shown.has(i)?i:-1;
  if(focus&&selected>=0){
   const b=blocks[i];origin=b.center;pan=[0,0];
   zoom=Math.max(1,diameter/(Math.hypot(...sub(b.end,b.p))*4))
  }
  details();schedule()
 }
 function details(){
  const b=blocks[selected],text=get('layoutPicked');
  if(!b){text.textContent=loc('Выберите блок на схеме');return}
  const percent=v=>v<0?'—':fmt(v/10,1)+' %';
  const props=[b.name,'['+b.p.join(', ')+']',loc('Целостность · ')+percent(b.health),loc('Готовность · ')+percent(b.build)];
  if(mode==='hull'&&paint.checked)props.push(b.tint?loc('Окраска · ')+b.tint:loc('Без заданного цвета'));
  if(net.part.has(selected))props.push(loc('Участок сети · ')+(net.part.get(selected)+1));
  if(net.bad.has(selected))props.push(loc('Узел или соединение отключены'));
  if(net.isolated.has(selected))props.push(loc('Нет активных соседей'));
  for(const t of stocks.get(selected)||[])props.push(t.name+' · '+fmt(t.amount,2));
  text.textContent=props.join('\n')
 }
 function rebuildMesh(){
  const j=+axis.value,k=+at.value,cut=slice.value,only=mode!=='hull'&&isolate.checked;
  get('sliceValue').textContent=(cut==='all'?loc('Слои ')+at.min+' … '+at.max:loc('Слой ')+k+' · '+fmt(k*.25,2)+loc(' м'))+' · '+axis.selectedOptions[0].text;
  shown.clear();
  const list=get('layoutMatches');list.replaceChildren();let match=0,verts=0;
  for(let i=0;i<blocks.length;i++){
   const b=blocks[i];
   if(only&&!colors[i])continue;
   if((cut==='single'||cut==='low')&&b.p[j]>k||(cut==='single'||cut==='high')&&b.end[j]<=k)continue;
   if(colors[i]&&mode!=='hull'&&(mode!=='net'||net.bad.has(i)||net.isolated.has(i))&&match++<40){
    const button=el('button',b.name+' · '+b.p.join(', '));button.onclick=()=>choose(i,true);list.append(button)
   }
   shown.add(i);verts+=b.mesh.length/4
  }
  if(match>40)list.append(el('small',loc('Первые 40 из ')+match+loc(' в списке. На схеме видны все совпадения.')));
  if(!shown.has(selected))selected=-1;
  details();
  status.textContent=shown.size?'':loc('Нет блоков при текущих фильтрах');
  const edges=mode==='net'?net.links.filter(l=>shown.has(l.a)&&shown.has(l.b)):[];
  if(verts+edges.length*2>gpu.budget){
   status.textContent=loc('Слишком много граней. Выберите один слой или выделите нужные блоки.');
   gpu.upload(new Float32Array(),0);return
  }
  const buf=new Float32Array(7*(verts+edges.length*2));
  let o=0;
  const table=new Map();
  function color(code){if(!table.has(code))table.set(code,rgb(code));return table.get(code)}
  for(const id of shown){
   const {mesh,p}=blocks[id],c=color(colors[id]||dim);
   for(let i=0;i<mesh.length;i+=4){
    buf[o++]=mesh[i]+p[0];buf[o++]=mesh[i+1]+p[1];buf[o++]=mesh[i+2]+p[2];
    buf[o++]=mesh[i+3]*c[0];buf[o++]=mesh[i+3]*c[1];buf[o++]=mesh[i+3]*c[2];buf[o++]=id+1
   }
  }
  for(const edge of edges)for(const id of [edge.a,edge.b]){
   buf.set(blocks[id].center,o);buf.set(color(edge.enabled?'#f2ffff':red),o+3);buf[o+6]=id+1;o+=7
  }
  gpu.upload(buf,verts)
 }
 function clear(){
  ++generation;model=null;blocks=[];net=stocks=null;shown.clear();drag=null;
  canvas.hidden=true;get('layoutControls').hidden=true;get('layoutStamp').textContent='';
  gpu?.upload(new Float32Array(),0)
 }
 async function load(){
  clear();
  const token=generation,ticket=crypto.randomUUID().replaceAll('-',''),start=Date.now();
  status.textContent=loc('Чтение блоков…');
  try{
   while(token===generation&&modal.open){
    const response=await fetch('/api/layout?'+source.id+'&'+sessionKey+'&'+ticket,{signal:AbortSignal.timeout(12000)});
    if(!response.ok)throw Error(loc('Объект недоступен в текущем мире.'));
    const reply=await response.json();
    if(token!==generation||!modal.open)return;
    if(reply.error)throw Error(reply.error);
    if(reply.model){
     canvas.hidden=false;get('layoutControls').hidden=false;
     setup(reply.model);return
    }
    if(Date.now()-start>120000)throw Error(loc('Истекло время ожидания схемы.'));
    status.textContent=loc('Чтение блоков · ')+reply.progress+' %';
    await new Promise(resolve=>setTimeout(resolve,350))
   }
  }catch(e){if(token===generation)status.textContent=languages.message(e.message)||loc('Ошибка загрузки')}
 }
 function card(box,b){
  if(demo)return;
  const btn=el('button',loc('3D · Схема конструкции'));btn.id='layoutLaunch';btn.disabled=!connected;
  btn.onclick=()=>{
   source=b;sessionKey=data.sessionKey;mode='hull';isolate.checked=true;items.value='';axis.value='1';
   get('layoutTitle').textContent=b.name+' · #'+b.id;modal.showModal();load()
  };
  box.append(btn)
 }
 get('layoutReload').onclick=load;
 modal.querySelector('.close').onclick=()=>modal.close();
 modal.onclose=()=>{
  clear();source=null;colors=[];
  items.replaceChildren();
  for(const id of ['layoutPicked','layoutMatches','layoutLegend'])get(id).replaceChildren()
 };
 for(const b of modal.querySelectorAll('[data-layer]'))b.onclick=()=>changeMode(b.dataset.layer);
 for(const b of modal.querySelectorAll('[data-face]'))b.onclick=()=>{if(model)face(b.dataset.face)};
 get('layoutFit').onclick=()=>{if(model)fit()};
 items.onchange=()=>changeMode('cargo');isolate.onchange=()=>schedule(true);
 function move(delta){
  if(slice.value==='all')slice.value='single';at.value=+at.value+delta;schedule(true)
 }
 axis.onchange=resetSlice;slice.onchange=()=>schedule(true);at.oninput=()=>move(0);
 get('slicePrev').onclick=()=>move(-1);get('sliceNext').onclick=()=>move(1);
 canvas.onpointerdown=e=>{
  if(!model)return;
  canvas.setPointerCapture(e.pointerId);drag={x:e.clientX,y:e.clientY,pan:e.shiftKey||e.button!==0,d:0}
 };
 canvas.oncontextmenu=e=>e.preventDefault();
 canvas.onpointermove=e=>{
  if(!drag)return;
  const x=e.clientX-drag.x,y=e.clientY-drag.y;drag.d+=Math.hypot(x,y);drag.x=e.clientX;drag.y=e.clientY;
  if(drag.pan){pan[0]+=2*x/canvas.clientWidth;pan[1]-=2*y/canvas.clientHeight}
  else if(drag.d>3){
   heading-=x*.008;pitch=Math.max(-1.571,Math.min(1.571,pitch+y*.008));
   for(const b of modal.querySelectorAll('[data-face]'))b.classList.remove('on')
  }
  schedule()
 };
 canvas.onpointerup=e=>{
  if(drag&&drag.d<=3&&model){
   prepareMesh();
   const id=gpu.draw(view(),[e.offsetX/canvas.clientWidth,e.offsetY/canvas.clientHeight]);
   choose(id)
  }
  drag=null
 };
 canvas.onpointercancel=()=>drag=null;
 canvas.onwheel=e=>{
  e.preventDefault();
  const next=Math.min(5000,Math.max(.08,zoom*Math.exp(-e.deltaY*.0015)));
  const x=e.offsetX/canvas.clientWidth*2-1,y=1-e.offsetY/canvas.clientHeight*2;
  pan=[x-(x-pan[0])*next/zoom,y-(y-pan[1])*next/zoom];zoom=next;schedule()
 };
 new ResizeObserver(()=>schedule()).observe(canvas);
 return {card,session(key){
  if(modal.open&&(key!==sessionKey||!canInspect(bodies.find(b=>b.id===source.id))))modal.close()
 }}
})();
