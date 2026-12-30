self.addEventListener('fetch',event=>{
 const request=event.request;
 event.respondWith((async()=>{
  const response=await fetch(request);
  const headers=new Headers(response.headers);
  headers.set('Cross-Origin-Resource-Policy','cross-origin');
  if(request.mode==='navigate'){
   headers.set('Cross-Origin-Opener-Policy','same-origin');
   headers.set('Cross-Origin-Embedder-Policy','require-corp');
  }
  headers.set('Cache-Control','no-cache');
  return new Response(response.body,{status:response.status,statusText:response.statusText,headers});
 })());
});


