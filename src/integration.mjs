import {openAiModel} from './flecten/src/providers/discovery-models.ts'
import http from 'node:http'
import assert from 'node:assert/strict'
import {spawn} from 'node:child_process'
import {createOpenAiChat} from './flecten/src/providers/openai-chat.ts'
import {createOpenAiResponses} from './flecten/src/providers/openai-responses.ts'
const baseUrl="http://127.0.0.1:19877/v1", apiKey="test-local-only"
let turns=0
const server=http.createServer(async(req,res)=>{
 const auth=req.headers.authorization
 assert.ok(["Bearer test-a","Bearer test-b"].includes(auth))
 res.setHeader("x-ratelimit-remaining-requests","7")
 res.setHeader("Content-Type","application/json")
 if(req.url==="/v1/models")return res.end(JSON.stringify({data:[{id:"alpha"},{id:"beta"}]}))
 const chunks=[];for await(const chunk of req)chunks.push(chunk)
 const raw=Buffer.concat(chunks).toString()
 if(req.url==="/v1/files"){assert.ok(raw.includes("file-content"));return res.end('{"id":"file-1"}')}
 const body=JSON.parse(raw)
 if(body.input==="switch-test")return res.end(JSON.stringify({account:auth==="Bearer test-a"?"a":"b",model:body.model}))
 if(body.tools?.some(t=>(t.name??t.function?.name)==="worker")){
  assert.equal(body.model,"alpha")
  const args=JSON.stringify({operation:"start",mode:"standard",seconds:900,task:"Проверка",assignment:{seconds:99}})
  res.setHeader("Content-Type","text/event-stream")
  const send=obj=>res.write("data: "+JSON.stringify(obj)+"\r\n\r\n")
  if(req.url==="/v1/responses"){
   const item={type:"function_call",id:"fc_w",call_id:"cw",name:"worker",namespace:"flecten",arguments:""}
   send({type:"response.output_item.added",output_index:0,item})
   for(const delta of [args.slice(0,20),args.slice(20)])send({type:"response.function_call_arguments.delta",item_id:"fc_w",output_index:0,delta})
   send({type:"response.function_call_arguments.done",output_index:0,item_id:"fc_w",arguments:args})
   item.arguments=args
   send({type:"response.output_item.done",output_index:0,item})
   send({type:"response.completed",response:{id:"resp_worker",status:"completed",output:[item]}})
  }else{
   send({choices:[{index:0,delta:{tool_calls:[{index:0,id:"cw",type:"function",function:{name:"worker",arguments:args.slice(0,20)}}]}}]})
   send({choices:[{index:0,delta:{tool_calls:[{index:0,function:{arguments:args.slice(20)}}]}}]})
   send({choices:[{index:0,delta:{},finish_reason:"tool_calls"}]})
   res.write("data: [DONE]\n\n")
  }
  return res.end()
 }
 if(body.model==="gpt-6.3-astra"){
  assert.equal(auth,"Bearer test-b")
  assert.equal(req.url,"/v1/responses")
  if(body.reasoning.effort==="max")return res.end('{"ok":true}')
  assert.equal(body.reasoning.effort,undefined)
  assert.equal(body.reasoning.experimental.persistent.deadline,"24h")
  assert.equal(body.store,false)
  assert.ok(body.include.includes("reasoning.encrypted_content"))
  assert.equal(body.tools.filter(x=>x.type==="clock").length,1)
  const items=[{type:"reasoning_deadline",deadline:"2026-12-17T14:00:00Z",reason:"activated"},{type:"clock_call",call_id:"time1"},{type:"clock_call_output",call_id:"time1",output:"2026-12-16T14:00:00Z"},{type:"function_call",id:"fc_1",call_id:"c2",name:"inspect",arguments:"{}"}]
  if(turns++)assert.deepEqual(body.input.slice(-5,-1),items)
  res.setHeader("Content-Type","text/event-stream")
  const send=obj=>res.write("data: "+JSON.stringify(obj)+"\n\n")
  if(turns===1)items.forEach((item,output_index)=>send({type:"response.output_item.done",output_index,item}))
  else send({type:"response.output_text.delta",delta:"Done"})
  send({type:"response.completed",response:{id:"r2",status:"completed",output:turns===1?items:[]}})
  return res.end()
 }
 if(body.model==="limited"){res.writeHead(429,{"Retry-After":"3"});return res.end('{"error":{"message":"quota"}}')}
 if(!body.stream){assert.equal(body.messages[0].content[0].type,"image_url");return res.end('{"id":"ok","usage":{"prompt_tokens":12,"completion_tokens":4,"total_tokens":16}}')}
 assert.equal(body.tools.length,1)
 const chat=req.url==="/v1/chat/completions"
 assert.equal(req.url,chat?"/v1/chat/completions":"/v1/responses")
 assert.equal(body.model,chat?"alpha":"beta")
 assert.equal(auth,chat?"Bearer test-a":"Bearer test-b")
 assert.equal(chat?body.reasoning_effort:body.reasoning.effort,chat?"low":"high")
 res.setHeader("Content-Type",chat?"text/event-stream":"application/json")
 if(!chat){
  res.write("\r\ne")
  await new Promise(resolve=>setTimeout(resolve,20))
  res.write("vent: response.output_text.delta\n")
 }
 const send=obj=>res.write("data: "+JSON.stringify(obj)+"\n\n")
 if(chat){
 send({choices:[{index:0,delta:{role:"assistant",content:"OK"}}]})
 send({choices:[{index:0,delta:{tool_calls:[{index:0,id:"c1",type:"function",function:{name:"inspect",arguments:"{}"}}]},finish_reason:"tool_calls"}]})
 send({choices:[],usage:{prompt_tokens:120,completion_tokens:10,total_tokens:130,prompt_tokens_details:{cached_tokens:30}}})
 res.end("data: [DONE]\n\n")
 }else{
 send({type:"response.output_text.delta",delta:"OK"})
 send({type:"response.completed",response:{id:"r1",status:"completed",output:[],usage:{input_tokens:100,output_tokens:55,total_tokens:155,output_tokens_details:{reasoning_tokens:35}}}})
 res.end()
 }
})
await new Promise(r=>server.listen(19876,'127.0.0.1',r))
try{
 const p=spawn('dotnet',['run','--project','src','--no-restore','-p:Smoke=true'],{stdio:['ignore','pipe','inherit']})
 const done=new Promise(r=>p.on('exit',r))
 await new Promise((ok,fail)=>{p.stdout.on('data',d=>{console.log(d.toString());if(d.toString().includes('READY'))ok()});done.then(()=>fail(Error('Startup failed')))})
 const headers={Authorization:"Bearer "+apiKey}
 assert.equal((await fetch(baseUrl+"/models")).status,401)
 assert.equal((await fetch(baseUrl+"/models",{headers:{...headers,Origin:"https://example.com"}})).status,403)
 assert.deepEqual((await (await fetch(baseUrl+"/models",{headers})).json()).data.slice(0,2).map(m=>{assert.ok(openAiModel(m));return m.id}),["flecten-talker","flecten-worker"])
 const post=body=>fetch(baseUrl+"/chat/completions",{headers,method:"POST",body:JSON.stringify(body)})
 assert.equal((await post({})).status,400)
 const limited=await post({model:"limited"})
 assert.equal(limited.status,429);assert.equal(limited.headers.get("retry-after"),"3")
 assert.equal((await (await post({model:"alpha",messages:[{content:[{type:"image_url",image_url:{url:"data:image/png;base64,AAAA"}}]}]})).json()).id,"ok")
 const file=new FormData();file.append("file",new Blob(["file-content"]),"test.txt")
 assert.equal((await (await fetch(baseUrl+"/files",{method:"POST",headers,body:file})).json()).id,"file-1")
 console.log("Auth, origin, models, validation, 429, image payload, files OK")
 const models=(await (await fetch(baseUrl+"/models",{headers})).json()).data.map(x=>x.id)
 assert.ok(models.includes("jully-astra-persistent")&&models.includes("jully-astra-max"))
 assert.equal((await post({model:"jully-astra-persistent"})).status,400)
 assert.equal((await fetch(baseUrl+"/responses",{headers,method:"POST",body:JSON.stringify({model:"jully-astra-max",input:"hi"})})).status,200)
 const astra=createOpenAiResponses({providerId:"local-test",protocol:"openai-responses",baseUrl,apiKey,headers:{},config:{protocol:"openai-responses",models:{}},modelConfig:()=>undefined})
 const task={model:"jully-astra-persistent",system:"Test",messages:[{role:"user",content:"Hi"}],reasoning:"high",tools:[{name:"inspect",description:"Inspect",parameters:{type:"object",properties:{}}}],maxTokens:128}
 const run=async()=>{const events=[];for await(const ev of astra.stream(task,AbortSignal.timeout(6000)))events.push(ev);return events}
 const first=await run()
 const data=first.find(e=>e.type==="provider_data").data
 assert.ok(first.some(e=>e.type==="tool_call"&&e.name==="inspect"))
 task.messages.push({role:"assistant",content:"",providerData:data,toolCalls:[]},{role:"tool",toolCallId:"c2",content:"ok"})
 assert.ok((await run()).some(e=>e.type==="text"&&e.delta==="Done"))
 console.log("Astra Max + Persistent deadline replay through Flecten OK")
 for(const [create,model,protocol] of [[createOpenAiChat,"flecten-talker","openai-chat"],[createOpenAiResponses,"flecten-worker","openai-responses"]]){
 const provider=create({providerId:"local-test",protocol,baseUrl,apiKey,headers:{},config:{protocol,models:{}},modelConfig:()=>undefined})
 const events=[]
 for await(const ev of provider.stream({model,system:"Test",messages:[{role:"user",content:"Hi"}],tools:[{name:"inspect",description:"Inspect",parameters:{type:"object",properties:{}}}],maxTokens:128},AbortSignal.timeout(6000)))events.push(ev)
 console.log(protocol,events.map(x=>x.type))
 assert.ok(events.some(x=>x.type==="text"&&x.delta==="OK"))
 if(create===createOpenAiChat)assert.ok(events.some(x=>x.type==="tool_call"&&x.name==="inspect"))
 const calls=[]
 for await(const ev of provider.stream({...task,model:"flecten-talker",messages:[{role:"user",content:"test"}],tools:[{name:"worker",description:"worker",parameters:{type:"object",properties:{}}}]},AbortSignal.timeout(5000)))if(ev.type==="tool_call")calls.push(ev.args)
 assert.deepEqual(calls,[{operation:"start",mode:"standard",task:"Проверка",assignment:{seconds:99}}])
 console.log(protocol,"Worker timer removed OK")
 }
 assert.equal(await done,0)
}finally{server.closeAllConnections();server.close()}


