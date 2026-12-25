const {chromium}=require(process.env.PLAYWRIGHT_PATH||'playwright-core')
const assert=require('node:assert/strict')
;(async()=>{
const b=await chromium.launch({channel:'msedge',headless:true,args:['--disable-background-networking','--no-first-run']})
try{
const p=await b.newPage({viewport:{width:1280,height:850}})
p.setDefaultTimeout(6500)
p.on('console',msg=>{if(msg.type()==='error')console.log(msg.text().slice(0,180))})
p.on('pageerror',e=>console.log(e.message))
await p.route('**/*',r=>r.request().url().startsWith('http://127.0.0.1:5143/')?r.continue():r.abort())
await p.goto('http://127.0.0.1:5143/admin')
await p.fill('input[autocomplete="username"]','admin');await p.fill('input[type=password]','Example!Local88');await p.click('button.primary')
await p.waitForSelector('.chart')
await p.screenshot({path:'../test-web.png'})
for(let label of ['组织与用户','模型与策略','操作审计','我的会议','生成记录']){
 await p.locator('nav').getByText(label).click()
 await p.waitForTimeout(250)
 assert((await p.locator('main').innerText()).includes(label))
 console.log('PASS',label)
}
await p.setViewportSize({width:390,height:850})
await p.locator('nav').getByText('我的会议').click()
await p.waitForTimeout(350)
await p.screenshot({path:'../test-mobile.png'})
assert(await p.evaluate(()=>document.documentElement.scrollWidth<=390))
console.log('PASS mobile')
}finally{await b.close()}
})()
