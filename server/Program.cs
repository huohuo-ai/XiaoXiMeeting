using Microsoft.AspNetCore.Http.Features;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
var b=WebApplication.CreateBuilder(args);
b.Logging.SetMinimumLevel(LogLevel.Warning);
b.Services.AddRateLimiter(x=>{
 x.RejectionStatusCode=429;
 x.AddConcurrencyLimiter("access",o=>{o.PermitLimit=40;o.QueueLimit=40;});
});
if(Env("ROLE")!="api")b.Services.AddHostedService<AI>();
var app=b.Build();
for(int retry=0;;retry++){
 try{await Init();break;}
 catch(NpgsqlException)when(retry<25){await Task.Delay(3000);}
}
app.Use(async(ctx,next)=>{
 ctx.Response.Headers["X-Content-Type-Options"]="nosniff";
 ctx.Response.Headers["X-Frame-Options"]="DENY";
 ctx.Response.Headers["Referrer-Policy"]="no-referrer";
 ctx.Response.Headers["Content-Security-Policy"]="default-src 'self'; script-src 'self' 'unsafe-eval'; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'";
 ctx.Response.Headers.CacheControl="no-store";
 try{await next();}
 catch(Exception e) when(!ctx.Response.HasStarted){
  ctx.Response.StatusCode=e switch{Fault f=>f.Status,JsonException or BadHttpRequestException=>400,PostgresException=>409,_=>500};
  var msg=e switch{Fault=>e.Message,PostgresException p when p.SqlState=="23505"=>"账号或记录已存在",JsonException=>"请求格式错误",_=>"请求失败，请检查输入或联系管理员"};
  Console.Error.WriteLine(e.GetType().Name+(e is PostgresException p2?p2.SqlState:""));
  await ctx.Response.WriteAsJsonAsync(new{error=msg});
 }
});
app.MapGet("/health",()=>Results.Ok(new{ok=true}));
app.MapGet("/ready",async()=>Results.Ok(await One("select 1 ok")));
if(Env("ROLE")!="worker"){
 app.UseStaticFiles();
 app.UseRateLimiter();
 app.MapGet("/",()=>Results.File(Path.Combine(app.Environment.WebRootPath,"index.html"),"text/html"));
 app.MapGet("/admin",()=>Results.File(Path.Combine(app.Environment.WebRootPath,"index.html"),"text/html"));
 app.MapGet("/api/v1/audio/{id}",async(HttpContext ctx,string id)=>{
  var u=await User(ctx.Request.Cookies["xx"]??"");Check(!u.B("reset"));
  var m=await Meetings.Get(u,id);Check(m.B("archived"));await Audit(u,"播放录音",id);
  return Results.File(Path.Combine(Audio,id+".wav"),"audio/wav",enableRangeProcessing:true);
 });
 app.MapPost("/api/v1/{op}",Handle).RequireRateLimiting("access");
}
app.Run();
async Task<IResult> Handle(HttpContext ctx,string op){
 var r=ctx.Request;
 Check(r.Headers["X-XiaoXi"]=="3");
 string token=r.Headers.Authorization.ToString() is string h&&h.StartsWith("Bearer ")?h[7..]:r.Cookies["xx"]??"";
 Row u=op=="login"?new():await User(token);
 if(u.B("reset"))Check(op is "password" or "me" or "logout","请先修改初始密码");
 if(op=="upload"){
  ctx.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize=1382400044;
  return Results.Json(await Meetings.Upload(ctx,u,r.Query["id"].ToString()));
 }
 if(op=="asr"){
  Check(u.B("cloud")&&r.ContentLength is >44 and <=9600044);
  using var s=new MemoryStream();await r.Body.CopyToAsync(s);
  return Results.Json(new{text=await AI.Transcribe(u,s.ToArray())});
 }
 Check(r.HasJsonContentType()&&r.ContentLength is null or <=16000000,"请求格式或大小不符合要求",400);
 var j=await r.ReadFromJsonAsync<JsonElement>();
 switch(op){
  case "login":{
   var p=await Login(j);
   if(j.Flag("web")){
    var obj=JsonSerializer.SerializeToElement(p);
    ctx.Response.Cookies.Append("xx",obj.Val("token"),new CookieOptions{HttpOnly=true,Secure=!app.Environment.IsDevelopment(),SameSite=SameSiteMode.Strict,Path="/"});
    return Results.Json(new{user=obj.GetProperty("user"),templates=obj.GetProperty("templates"),policy=obj.GetProperty("policy")});
   }
   return Results.Json(p);
  }
  case "me":return Results.Json(await Profile(u));
  case "logout":await Exec("delete from sessions where token=$1",Hash(token));ctx.Response.Cookies.Delete("xx");return Results.Ok(new{ok=true});
  case "password":{
   string p=j.Val("password",128,true),old=j.Val("old",128,true);
   var hash=(await One("select hash from users where id=$1",u.Id)).S("hash");
   Check(p!=old&&Match(old,hash),"请检查原密码，新密码不能与原密码相同",400);
   Check(await Exec("update users set hash=$2,reset=false where id=$1 and hash=$3",u.Id,Password(p),hash)==1);
   await Exec("delete from sessions where uid=$1 and token<>$2",u.Id,Hash(token));await Audit(u,"修改密码",u.Id);
   return Results.Json(await Profile(await User(token)));
  }
  default:return Results.Json(op is "users" or "user" or "config" or "template" or "policy" or "model" or "probe" or "revoke" or "deleteUser" or "audit"
   ?await AdminOp(u,op,j):await Meetings.Op(u,op,j));
 }
}
