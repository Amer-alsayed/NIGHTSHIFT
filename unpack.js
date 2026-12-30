async function unpack(entry,response){
 const [path,size,name,length,parts]=entry;
 const stream=response.body.pipeThrough(new DecompressionStream('gzip'));
 const data=new Uint8Array(await new Response(stream).arrayBuffer());
 for(const [start,count,stride,mode] of parts){
  if(start+stride*count>data.length)throw Error('Invalid asset range');
  const bytes=data.slice(start,start+count*stride);
  for(let lane=0;lane<stride;lane++){
   let prev=0,src=lane*count;
   for(let k=start+lane,end=k+stride*count;k<end;k+=stride){
    const v=bytes[src++];
    data[k]=mode===1?(prev=(prev+v)&255):v;
   }
  }
  if(mode===2){
   const pcm=new Uint16Array(data.buffer,start,count*stride/2);
   for(let i=stride/2;i<pcm.length;i++)pcm[i]+=pcm[i-stride/2];
  }
 }
 if(path.endsWith('.bin')){
  const n=parts[0][1],idx=new Uint32Array(data.buffer,n*28);
  const words=new Uint32Array(data.buffer,0,n*7),output=new Uint32Array(length/4);
  if(idx.length*28!==length)throw Error('Invalid traffic data');
  for(let i=0;i<idx.length;i++){
   if(idx[i]>=n)throw Error('Invalid mesh index');
   for(let j=0;j<7;j++)output[i*7+j]=words[idx[i]*7+j];
  }
  return new Uint8Array(output.buffer);
 }
 if(data.length!==length)throw Error('Incomplete '+path);
 return data;
}
if(typeof self!=='undefined')self.onmessage=async({data:entry})=>{
 try{
  const r=await fetch(new URL(entry[2],self.location.href));
  if(!r.ok)throw Error('Download failed');
  const bytes=await unpack(entry,r);
  self.postMessage(bytes,[bytes.buffer]);
 }catch(e){self.postMessage(String(e))}
};
if(typeof module!=='undefined')module.exports=unpack;
