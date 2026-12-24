'use strict';
// Only translate interface literals. Names, notes, GPS, search values,
// item names and network command identifiers must round-trip unchanged.
const languages=(()=>{
 const {names,translations,server}=orbitaWords;
 const read=(key,fallback)=>{try{return localStorage.getItem(key)||fallback}catch{return fallback}};
 const preference=read('orbita.language','ru-RU');
 const choice=preference==='auto'?read('orbita.gameLanguage','ru-RU'):preference;
 const id=Object.hasOwn(names,choice)?choice:'ru-RU';
 const culture=id==='cz-CZ'?'cs-CZ':id;
 const table=translations[id];
 const text=s=>{
  if(!table||typeof s!=='string')return s;
  const k=s.trim();
  return k&&Object.hasOwn(table,k)?s.replace(k,()=>table[k]):s
 };
 const parts=table?server.filter(k=>k.length>2).sort((a,b)=>b.length-a.length):[];
 function message(s){
  if(!table||typeof s!=='string'||!/[а-яё]/i.test(s))return s;
  if(Object.hasOwn(table,s.trim()))return text(s);
  // Server status messages contain live counts and countdowns.
  for(const key of parts)if(s.includes(key))s=s.split(key).join(text(key));
  return s
 }
 const menu=document.getElementById('language');
 function game(culture){
  if(!culture)return;
  const code=culture.toLowerCase().split(/[-_]/)[0];
  const found=Object.keys(names).find(k=>k.startsWith((code==='cs'?'cz':code)+'-'));
  if(!found)return;
  try{
   if(read('orbita.gameLanguage','')!==found)localStorage.setItem('orbita.gameLanguage',found);
   if(preference==='auto'&&found!==id&&read('orbita.gameLanguage','')===found)location.reload()
  }catch{}
 }
 document.documentElement.lang=culture;
 if(table){
  const walker=document.createTreeWalker(document.documentElement,NodeFilter.SHOW_TEXT);
  for(let node=walker.nextNode();node;node=walker.nextNode()){
   if(node.parentElement.matches('script,style'))continue;
   if(node.parentElement.tagName==='OPTION'&&!node.parentElement.hasAttribute('value'))node.parentElement.value=node.nodeValue.trim();
   node.nodeValue=text(node.nodeValue)
  }
  for(const a of ['title','aria-label','placeholder','alt'])for(const node of document.querySelectorAll('['+a+']'))node.setAttribute(a,text(node.getAttribute(a)))
 }
 menu.add(new Option(text('Как в игре'),'auto'));
 for(const [code,name] of Object.entries(names))menu.add(new Option(name,code));
 menu.value=preference==='auto'?'auto':id;
 menu.onchange=()=>{
  try{localStorage.setItem('orbita.language',menu.value);location.reload()}
  catch{menu.value=preference;toast(text('Не удалось сохранить настройки'))}
 };
 return {id,culture,text,message,game}
})();
const loc=languages.text;
