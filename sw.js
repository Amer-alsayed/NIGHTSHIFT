self.addEventListener('install',()=>self.skipWaiting());
self.addEventListener('activate',e=>e.waitUntil(self.clients.claim()));
self.addEventListener('message',e=>{if(e.data==='skipWaiting')self.skipWaiting()});
self.addEventListener('fetch',event=>{
 const request=event.request;
 if(request.cache==='only-if-cached'&&request.mode!=='same-origin')return;
 event.respondWith((async()=>{
  const response=await fetch(request);
  if(response.status===0)return response;
  const headers=new Headers(response.headers);
  headers.set('Cross-Origin-Resource-Policy','cross-origin');
  headers.set('Cross-Origin-Embedder-Policy','require-corp');
  if(request.mode==='navigate'){
   headers.set('Cross-Origin-Opener-Policy','same-origin');
  }
  headers.set('Cache-Control','no-cache');
  return new Response(response.body,{status:response.status,statusText:response.statusText,headers});
 })());
});
