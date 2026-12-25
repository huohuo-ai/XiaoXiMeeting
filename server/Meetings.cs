class Meetings {
 const string Scope="(m.owner=$1 or (not m.private and ($2 or $3=any(string_to_array(m.shared,',')))))";
 const string Join=" from meetings m join users u on u.id=m.owner ";
 static object[] Access(Row u)=>[u.Id,u.B("reader"),u.S("login")];
 public static async Task<Row> Get(Row u,string id){
  var m=await One("select m.*,u.name,u.dept "+Join+"where "+Scope+" and m.id=$4",[..Access(u),ValidId(id)]);
  Check(m.Count>0,"无权访问该会议或会议不存在",403);return m;
 }
 static async Task<Row> Save(Row u,JsonElement j){
  var id=ValidId(j.Val("id"));var mutation=ValidId(j.Val("mutation"));
  var bytes=j.Num("bytes");var rev=j.Num("rev");
  var category=j.Val("category",50,true);string mode=j.Val("mode");
  Check(bytes is >=0 and <=1382400000&&mode is "local" or "cloud","会议参数无效",400);
  Check(DateTime.TryParseExact(j.Val("started"),"yyyy-MM-dd HH:mm:ss",null,System.Globalization.DateTimeStyles.None,out var dt),"时间格式错误",400);
  object[] data=[id,u.Id,j.Val("title",200,true),dt,j.Val("people",1000),j.Val("notes",500000),j.Val("transcript",3000000),j.Val("summary",500000),bytes,bytes/32000,mode,category,mutation,j.Flag("private")];
  Row result;
  if(rev==0) result=await One("""
    insert into meetings(id,owner,title,started,people,notes,transcript,summary,bytes,seconds,mode,category,mutation,private)
    values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14)
    on conflict do nothing returning rev,archived
    """,data);
  else result=await One("""
    update meetings set title=$3,started=$4,people=$5,notes=$6,transcript=$7,summary=$8,bytes=$9,seconds=$10,mode=$11,category=$12,mutation=$13,
      private=$14,shared=case when $14 then '' else shared end,analysis='',rev=rev+1,updated=now()
    where id=$1 and owner=$2 and rev=$15 and (not archived or bytes=$9) returning rev,archived
    """,[..data,rev]);
  bool duplicate=result.Count==0;
  if(duplicate){
   result=await One("select rev,archived from meetings where id=$1 and owner=$2 and mutation=$3 and rev=$4",id,u.Id,mutation,rev+1);
   Check(result.Count>0,"会议版本已变化，请先查看网页新版并处理冲突",409);
  }
  var policy=await One("select * from policy");result["audio"]=policy.S("audio");
  if(!duplicate&&!j.Flag("private") && j.Val("transcript",3000000)!=""){
   if(policy.B("auto")&&j.Val("summary",500000)==""&&!j.Flag("manual"))await AI.Queue(u,id,result.I("rev"),"minutes","");
   if(policy.B("ai"))await AI.Queue(u,id,result.I("rev"),"analysis",mutation);
  }
  return result;
 }
 public static async Task<object> Op(Row u,string op,JsonElement j){
  string id=j.Val("id");
  switch(op){
   case "save":return await Save(u,j);
   case "list":{
    string filter=" where "+Scope+"""
      and ($4='' or strpos(lower(concat_ws(' ',m.title,m.notes,m.transcript,m.summary,m.people)),lower($4))>0)
      and ($5='' or strpos(lower(u.login||' '||u.name),lower($5))>0)
      and ($6='' or m.started>=nullif($6,'')::date)
      and ($7='' or m.started<nullif($7,'')::date+1)
      and ($8='' or $8=case when m.summary<>'' then 'ready' when m.transcript='' then 'empty' else 'pending' end)
      and ($9='' or u.dept=$9) and ($10='' or $10=m.mode)
      and ($11='' or $11=any(string_to_array(u.groups,','))) and ($12='' or $12=m.category)
      """;
    object[] args=[..Access(u),j.Val("q"),j.Val("who"),j.Val("from",10),j.Val("to",10),j.Val("state"),j.Val("dept"),j.Val("mode"),j.Val("group"),j.Val("category")];
    return new{total=(await One("select count(*) n "+Join+filter,args)).I("n"),
     rows=await Rows("select m.id,m.owner,m.title,m.started,u.name,u.dept,m.seconds,m.bytes,m.mode,m.category,m.private,m.archived,m.summary<>'' ready,m.transcript<>'' transcribed,m.rev "+Join+filter+" order by m.started desc,m.id limit 15 offset $13",[..args,Math.Clamp(j.Num("page",1)-1,0,100000)*15])};
   }
   case "detail":var detail=await Get(u,id);await Audit(u,"查看会议",id);return detail;
   case "share":{
    var m=await Get(u,id);Check(u.Id==m.S("owner")&&!m.B("private"));
    var list=j.Val("shared",2000).Replace('，',',').Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();
    Check(list.Length==0||(await One("select count(*) n from users where active and login=any($1)",(object)list)).I("n")==list.Length,"请检查共享账号",400);
    await Exec("update meetings set shared=$2 where id=$1 and not private",id,string.Join(",",list));await Audit(u,"共享调整",id);return new{ok=true};
   }
   case "stats":case "report":{
    string a=j.Val("from",10),b=j.Val("to",10),dept=j.Val("dept");
    var rows=await Rows("""
     select u.dept,count(*) n,sum(m.seconds) seconds,count(*) filter(where m.summary<>'') ready,
     count(*) filter(where m.seconds>3600) long,count(*) filter(where m.mode='cloud') cloud,
     count(*) filter(where m.private) restricted
     from meetings m join users u on u.id=m.owner where ($1 or owner=$2) and ($3='' or m.started>=nullif($3,'')::date)
     and ($4='' or m.started<nullif($4,'')::date+1) and ($5='' or u.dept=$5) group by u.dept order by seconds desc
     """,u.Manager,u.Id,a,b,dept);
    if(op=="stats")return rows;
    Check(u.Manager);
    return await AI.Queue(u,"",0,"report",JsonSerializer.Serialize(new{a,b,dept,rows}));
   }
   case "minutes":case "analysis":{
    var m=await Get(u,id);Check(!m.B("private")&&(m.S("owner")==u.Id||u.Manager));
    Check(m.S("transcript")!="","暂无转写文字",400);
    Check(j.Num("rev")==m.I("rev"),"版本已更新，请刷新",409);
    await Audit(u,op,id);return await AI.Queue(u,id,m.I("rev"),op,m.S("mutation"));
   }
   case "jobs":return await Rows("select id,mid,kind,state,created,err from jobs where uid=$1 order by created desc limit 50",u.Id);
   case "job":{
    var job=await One("select id,mid,kind,state,result,err from jobs where id=$1 and uid=$2",id,u.Id);
    Check(job.Count>0);
    if(job.S("mid")!="")await Get(u,job.S("mid"));else Check(u.Manager);
    return job;
   }
   default:throw new Fault("未知操作",404);
  }
 }
 public static async Task<object> Upload(HttpContext ctx,Row u,string id){
  var m=await Get(u,id);Check(m.S("owner")==u.Id&&(await One("select audio from policy")).S("audio")!="text");
  Check(ctx.Request.ContentLength==m.I("bytes")+44,"录音大小不匹配",400);
  var dest=Path.Combine(Audio,id+".wav");var temp=dest+Uid()+".part";
  try{
   await using(var f=File.Create(temp))await ctx.Request.Body.CopyToAsync(f,ctx.RequestAborted);
   await using(var f=File.OpenRead(temp)){byte[] h=new byte[44];await f.ReadExactlyAsync(h);AI.Wav(h,f.Length);}
   File.Move(temp,dest,true);await Exec("update meetings set archived=true where id=$1",id);
   await Audit(u,"录音归档",id);return new{ok=true};
  }finally{File.Delete(temp);}
 }
}
