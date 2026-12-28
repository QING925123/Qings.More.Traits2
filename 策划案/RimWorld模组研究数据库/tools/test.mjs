import {readFileSync,existsSync} from 'node:fs'
import {setTimeout as wait} from 'node:timers/promises'
let file=process.argv[2]+'/DevToolsActivePort'
for(let i=0;i<100&&!existsSync(file);i++)await wait(100)
let [port,path]=readFileSync(file,'utf8').trim().split(/\r?\n/),host='127.0.0.1:'+port
async function send(url,method,params={}){
 let ws=new WebSocket(url)
 return new Promise((resolve,reject)=>{
 ws.onopen=()=>ws.send(JSON.stringify({method,id:1,params}))
 ws.onerror=reject
 ws.onmessage=e=>{let m=JSON.parse(e.data);if(m.id===1){ws.close();resolve(m.result)}}
 })
}
try{
 for(let i=0;i<50;i++){
 let pages=await(await fetch('http://'+host+'/json/list')).json(),page=pages.find(x=>x.url.endsWith('/offline.html'))
 if(page){
 let r=await send(page.webSocketDebuggerUrl,'Runtime.evaluate',{expression:'document.readyState==="complete"?document.body.innerText.slice(0,500):""',returnByValue:true})
 if(r.result.value){console.log(r.result.value);break}
 }
 await wait(150)
 }
}finally{await send('ws://'+host+path,'Browser.close')}
