(function(){"use strict";
var T=window.__PB||{},sel=document.getElementById("langSel"),b=document.getElementById("pfBtn"),m=document.getElementById("pfMenu"),d=document.getElementById("dlBtn"),n=document.getElementById("pfNote");
var KEY="pb-lang",fallback="https://github.com/CypherDev121/pulsebeat/releases/latest",cur=null;
function safeGet(){try{var v=localStorage.getItem(KEY);return v&&T[v]?v:null}catch(e){return null}}
function safeSet(v){try{localStorage.setItem(KEY,v)}catch(e){}}
function tr(k){var L=T[cur]||T.en;return (L&&L[k])||T.en[k]||""}
function safeUrl(v){try{var u=new URL(v,location.href);return u.protocol==="https:"&&u.hostname==="github.com"&&u.pathname.indexOf("/CypherDev121/pulsebeat")===0?u.href:null}catch(e){return null}}
function apply(l){
  if(!T[l])l="en";
  cur=l;
  var a=document.querySelectorAll("[data-i18n]"),i;
  for(i=0;i<a.length;i++)a[i].textContent=tr(a[i].getAttribute("data-i18n"));
  var h=document.querySelectorAll("[data-i18n-html]");
  for(i=0;i<h.length;i++)h[i].innerHTML=tr(h[i].getAttribute("data-i18n-html"));
  var r=document.querySelectorAll("[data-i18n-aria]");
  for(i=0;i<r.length;i++)r[i].setAttribute("aria-label",tr(r[i].getAttribute("data-i18n-aria")));
  var g=document.querySelectorAll("[data-i18n-alt]");
  for(i=0;i<g.length;i++)g[i].alt=tr(g[i].getAttribute("data-i18n-alt"));
  var p=document.querySelectorAll("[data-pf]");
  for(i=0;i<p.length;i++)p[i].textContent=tr(p[i].getAttribute("data-pf"));
  document.title=tr("t");
  var md=document.getElementById("metaDesc");if(md)md.content=tr("d");
  document.documentElement.lang=l;
  document.documentElement.dir=l==="ar"?"rtl":"ltr";
  if(sel&&sel.value!==l)sel.value=l;
  if(n)n.textContent="";
}
if(sel){
  sel.addEventListener("change",function(){apply(sel.value);safeSet(cur)});
  apply(safeGet()||"en");
}else{apply("en")}
if(b&&m&&d){
  function label(item){return item.textContent.trim()}
  function setOpen(o){m.hidden=!o;b.setAttribute("aria-expanded",o?"true":"false")}
  b.addEventListener("click",function(e){e.stopPropagation();setOpen(m.hidden)});
  document.addEventListener("click",function(e){if(!m.hidden&&!m.contains(e.target))setOpen(false)});
  document.addEventListener("keydown",function(e){if(e.key==="Escape")setOpen(false)});
  m.addEventListener("click",function(e){
    var t=e.target.closest("button[data-pf]");if(!t)return;
    var lb=label(t),ok=t.getAttribute("data-available")==="1",u=ok?safeUrl(t.getAttribute("data-url")||""):null;
    var pl=b.querySelector(".pfl");if(pl)pl.textContent=lb;
    if(u){d.href=u;if(n)n.textContent=tr("nw")}
    else{d.href=fallback;if(n)n.textContent=tr("ns").replace("{p}",lb)}
    setOpen(false);b.focus()
  });
}
})();
