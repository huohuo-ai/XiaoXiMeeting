import assert from 'node:assert/strict'
import http from 'node:http'
const id=()=>crypto.randomUUID().replaceAll('-','')
const root='http://127.0.0.1:5143/api/v1/',url='http://127.0.0.1:5144/v1'
const mock=http.createServer(async(req,res)=>{
 const parts=[];for await(const chunk of req)parts.push(chunk)
 assert.equal(req.headers.authorization,'Bearer test-only')
 let audio=req.url.includes('transcriptions')
 if(audio)assert(Buffer.concat(parts).includes('RIFF'))
 else assert.equal(JSON.parse(Buffer.concat(parts)).model,'test')
 res.setHeader('content-type','application/json')
 res.end(JSON.stringify(audio?{text:'转写成功'}:{choices:[{message:{content:'测试结果'}}]}))
})
mock.listen(5144,'127.0.0.1')
async function call(token,path,data={},status=200){
 const binary=Buffer.isBuffer(data)
 let r=await fetch(root+path,{method:'POST',headers:{'X-XiaoXi':'3','Content-Type':binary?'audio/wav':'application/json','Authorization':'Bearer '+token},body:binary?data:JSON.stringify(data)})
 let out=await r.json()
 assert.equal(r.status,status,path+' '+r.status+' '+(out.error||''))
 return out
}
try{
 const password='Example!Local88',admin=process.env.XX_ADMIN

 let a=await call('','login',{login:'admin',password}).catch(()=>call('','login',{login:'admin',password:admin}))
 let A=(...args)=>call(a.token,...args)
 if(a.user.reset)await A('password',{old:admin,password})
 let user={login:'u'+id().slice(0,8),password:'new-example01',dept:'研发',name:'测试员工',role:'member',cloud:true,active:true,groups:'产品,工程'}
 await A('user',user)
 let b=await call('','login',user),B=(...args)=>call(b.token,...args)
 await B('list',{},403);await B('password',{old:user.password,password});await B('users',{},403)
 console.log('PASS login, first reset, admin boundaries')
 await A('policy',{offline:true,audio:'optional'})
 for(let kind of ['minutes','analysis','asr']){
  let p={kind,url,model:'test',key:'test-only'}
  await A('model',p);await A('probe',{...p,key:''})
 }
 assert(!JSON.stringify(await A('config')).includes('test-only'))
 let wav=Buffer.alloc(32044);wav.write('RIFF');wav.writeUInt32LE(32036,4);wav.write('WAVEfmt ',8);wav.writeUInt32LE(16,16);wav.writeUInt32LE(65537,20);wav.writeUInt32LE(16000,24);wav.writeUInt32LE(32000,28);wav.writeUInt16LE(2,32);wav.writeUInt16LE(16,34);wav.write('data',36);wav.writeUInt32LE(32000,40)
 assert.equal((await B('asr',wav)).text,'转写成功')
 console.log('PASS ASR, probes, redaction')
 let m={id:id(),mutation:id(),title:'会议样本',started:'2026-12-25 11:00:00',notes:'随手记',transcript:'测试内容',mode:'local',category:'通用会议',bytes:32000}
 assert.equal((await B('save',m)).rev,1);assert.equal((await B('save',m)).rev,1)
 await B('save',{...m,mutation:id()},409)
 await B('upload?id='+m.id,wav)
 assert.equal((await B('list',{group:'产品',from:'2026-10-20',to:'2026-12-25',state:'pending',q:'随手记'})).total,1)
 await A('detail',m,403);await B('share',{id:m.id,shared:'admin'})
 assert.equal((await A('detail',m)).archived,true)
 console.log('PASS automatic sync, idempotency, conflict, archive, permissions, share, filters')
 async function run(fn,op,data){
  let job=await fn(op,data)
  for(let i=0;i<30;i++){
   let j=await fn('job',{id:job.id})
   if(j.state=='failed')throw Error(j.err)
   if(j.state=='done'){assert.equal(j.result,'测试结果');return}
   await new Promise(r=>setTimeout(r,500))
  }throw Error('timeout')
 }
 await run(B,'minutes',{id:m.id,rev:1});await run(B,'analysis',{id:m.id,rev:2})
 assert.equal((await B('detail',m)).summary,'测试结果')
 await run(A,'report',{});assert((await A('stats')).length)
 await B('save',{...m,mutation:id(),private:true,rev:2})
 await A('detail',m,403);await B('minutes',{id:m.id,rev:3},403)
 console.log('PASS asynchronous minutes, analysis, report and confidential meeting')
 await A('policy',{audio:'text',auto:true,ai:true,offline:true})
 const auto={...m,id:id(),mutation:id(),title:'自动生成回归测试'}
 await B('save',auto)
 for(let n=0;n<35;n++){
  let d=await B('detail',auto)
  if(d.analysis&&d.summary)break
  if(n===34)throw Error('auto job not finished')
  await new Promise(r=>setTimeout(r,400))
 }
 await B('upload?id='+auto.id,wav,403)
 await A('policy',{audio:'optional',auto:false,ai:false,offline:true})
 console.log('PASS simultaneous automatic minutes and analysis, text-only policy')
 await A('user',{...user,id:b.user.id,password:'',active:false});await B('me',{},401)
 await A('deleteUser',{id:b.user.id});assert((await A('audit')).length)
 console.log('PASS disable, revoke, delete, audit')
 if(process.argv.includes('--client')){
  const {spawn}=await import('node:child_process')
  let child=spawn('bin/Test.exe',['--api'],{cwd:'../client',stdio:'inherit',windowsHide:true})
  assert.equal(await new Promise(r=>child.on('exit',r)),0)
 }
}finally{mock.close()}
