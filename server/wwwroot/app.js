const filters=()=>({q:'',who:'',mode:'',category:'',dept:'',group:'',from:'',to:'',state:'',page:1})
const ui=Vue.createApp({
 data:()=>({user:null,login:'',pass:'',newpass:'',page:'list',toast:'',busy:false,templates:[],rows:[],total:0,m:{},tab:'summary',filter:filters(),stats:[],result:'',users:[],entry:null,uq:'',settings:{},model:{},kind:'minutes',tpl:{},policy:{},logs:[],jobs:[],
 roles:{member:'员工',manager:'分析员',admin:'管理员'},purposes:{minutes:'会议纪要',analysis:'效率分析',asr:'云端转写'},states:{queued:'排队中',running:'生成中',done:'已完成',failed:'失败'},
 tabs:[['summary','会议纪要'],['transcript','完整转写'],['notes','随手记录'],['analysis','效率分析']],today:new Date().toLocaleDateString('zh-CN')}),
 computed:{
  manager(){return ['manager','admin'].includes(this.user?.role)},
  canGen(){return this.user.id===this.m.owner||this.manager},
  menu(){
   const items=[['list',this.user?.reader?'全部会议':'我的会议','M4 4h16v16H4zM8 9h8M8 14h6'],['jobs','生成记录','M4 12a8 8 0 1 0 2-5L3 10m0-6v6h6m3-3v6l3 2']]
   if(this.manager)items.splice(1,0,['stats','效率分析','M3 3v18h18M8 16v-4m5 4V5m5 11V9'])
   if(this.user?.role=='admin')items.push(['users','组织与用户','M3 21v-2a6 5 0 0 1 12 0v2M5 7a4 4 0 1 0 8 0a4 4 0 1 0-8 0M16 4a4 4 0 0 1 0 7m1 3q4 1 4 6'],['config','模型与策略','M3 6h5m4 0h9M3 17h10m4 0h4M8 3h4v6H8zm5 11h4v6h-4z'],['audit','操作审计','M12 2l9 4v5q0 7-9 11-9-4-9-11V6zM8 12l3 3 5-6'])
   return items
  },
  metrics(){let sum=k=>this.stats.reduce((a,b)=>a+b[k],0),n=sum('n'),s=sum('seconds')
   return [['会议场次',n],['累计时长',(s/3600).toFixed(1)+' h'],['平均时长',n?Math.round(s/n/60)+' 分钟':'—'],['超过一小时',sum('long')+' 场'],['已有纪要',sum('ready')+' 场']]}
 },
 async mounted(){try{this.enter(await this.api('me'))}catch{}},
 methods:{
  notify(t){this.toast=t;clearTimeout(this.tm);this.tm=setTimeout(()=>this.toast='',4800)},
  async api(op,data={}){
   let r=await fetch('/api/v1/'+op,{method:'POST',headers:{'Content-Type':'application/json','X-XiaoXi':'3'},body:JSON.stringify(data)})
   let out=await r.json().catch(()=>({}))
   if(r.status===401)this.user=null
   if(!r.ok)throw Error(out.error||'请求失败，请稍后再试')
   return out
  },
  enter(p){this.user=p.user;this.templates=p.templates;this.pass=this.newpass='';if(!this.user.reset)this.go(location.pathname=='/admin'&&this.manager?'stats':'list')},
  async auth(){this.busy=true;try{this.enter(this.user?await this.api('password',{old:this.pass,password:this.newpass}):await this.api('login',{login:this.login,password:this.pass,web:true}))}finally{this.busy=false}},
  async logout(){await this.api('logout');location.reload()},
  date(s){return new Date(s).toLocaleString('zh-CN',{hour12:false})},
  size(b){return (b/1048576).toFixed(1)+' MB'},
  duration(s){return Math.floor(s/60)+'分'+s%60+'秒'},
  async go(page){this.page=page;this.result='';this.entry=null;this.filter=filters();await this.reload()},
  async reset(){this.filter=filters();await this.reload()},
  async search(){this.filter.page=1;await this.reload()},
  async turn(d){this.filter.page+=d;await this.reload()},
  async reload(){
   switch(this.page){
    case 'list':Object.assign(this,await this.api('list',this.filter));break
    case 'stats':this.stats=await this.api('stats',this.filter);break
    case 'detail':this.m=await this.api('detail',{id:this.m.id});break
    case 'users':this.users=await this.api('users');break
    case 'config':this.settings=await this.api('config');this.policy=this.settings.policy;this.templates=this.settings.templates;this.choose(this.kind);break
    case 'audit':this.logs=await this.api('audit');break
    case 'jobs':this.jobs=await this.api('jobs');break
   }
  },
  async open(id){this.m=await this.api('detail',{id});this.tab=this.m.summary?'summary':'transcript';this.page='detail'},
  seek(line){let t=line.match(/\[(\d+):(\d+):(\d+)\]/);if(t){let a=this.$refs.audio;a.currentTime=t[1]*3600+t[2]*60+Number(t[3]);a.play()}},
  async share(){let shared=prompt('输入公司账号，以逗号分隔。留空取消共享。',this.m.shared);if(shared===null)return;await this.api('share',{id:this.m.id,shared});await this.reload();this.notify('共享范围已更新')},
  exportText(){let a=document.createElement('a');a.href=URL.createObjectURL(new Blob(['\ufeff',this.m.title,'\n',this.date(this.m.started),...this.tabs.map(([k,t])=>'\n\n'+t+'\n'+(this.m[k]||''))],{type:'text/plain'}));a.download=this.m.title+'.txt';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),5000)},
  print(){window.print()},
  async generate(kind){
   const report=kind=='report',id=this.m.id
   if(!confirm(report?'将汇总指标和已有分析样本提交给公司配置的模型？':'将会议文字、参会信息及随手记录交给公司配置的模型？成功后会替换对应的旧结果。'))return
   this.busy=true
   try{
    let job=await this.api(kind,report?this.filter:{id,rev:this.m.rev})
    this.notify('已提交，离开页面后可在生成记录中查看')
    for(let i=0;i<180;i++){
     await new Promise(r=>setTimeout(r,2500))
     if(report?this.page!='stats':this.page!='detail'||id!=this.m.id)return
     let j=await this.api('job',{id:job.id})
     if(j.state=='failed')throw Error(j.err)
     if(j.state=='done'){if(report)this.result=j.result;else{await this.reload();this.tab=kind=='minutes'?'summary':'analysis'}this.notify('生成完成');return}
    }
   }finally{this.busy=false}
  },
  async viewJob(j){if(j.mid)await this.open(j.mid);else this.result=(await this.api('job',{id:j.id})).result||j.err||this.states[j.state]},
  edit(v){this.entry={...v,password:''}},
  async saveUser(){let e={...this.entry};e.groups=(e.groups||'').replace(/，/g,',').split(',').map(x=>x.trim()).filter(Boolean).join(',');await this.api('user',e);this.entry=null;await this.reload();this.notify('用户已保存')},
  async changeUser(v,op){if(!confirm((op=='revoke'?'强制退出 ':'停用并删除账号，保留历史会议归属 ')+v.name+'？'))return;await this.api(op,{id:v.id});await this.reload();this.notify('操作完成')},
  choose(k){this.kind=k;let x=this.settings.models.find(x=>x.kind===k);this.model={...x,kind:k,saved:!!x,key:''}},
  async modelOp(op){this.busy=true;try{await this.api(op,this.model);if(op=='model')await this.reload();this.notify(op=='probe'?'模型响应正常':'模型已保存')}finally{this.busy=false}},
  async saveConfig(op,data){await this.api(op,data);await this.reload();this.notify('更新成功')}
 }
})
ui.config.errorHandler=(e,vm)=>{if(vm?.notify)vm.notify(e.message||'操作失败');else console.error(e)}
ui.mount('#app')
