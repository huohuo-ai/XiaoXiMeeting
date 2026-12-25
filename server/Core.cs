global using Npgsql;
global using System.Text;
global using System.Text.Json;
global using System.Security.Cryptography;
global using System.Text.RegularExpressions;
global using static Core;

class Fault(string message,int status=400):Exception(message){public int Status=status;}
class Row:Dictionary<string,object?>{
 public string S(string k)=>this.GetValueOrDefault(k)?.ToString()??"";
 public bool B(string k)=>this.GetValueOrDefault(k) is true;
 public int I(string k)=>int.TryParse(S(k),out var i)?i:0;
 public bool Admin=>S("role")=="admin";
 public bool Manager=>Admin||S("role")=="manager";
 public string Id=>S("id");
}
static class Core{
 public static string Env(string k)=>Environment.GetEnvironmentVariable("XX_"+k)??"";
 public static readonly NpgsqlDataSource Db=NpgsqlDataSource.Create(Env("DB"));
 public static readonly string Audio=Env("AUDIO")==""?"/data":Env("AUDIO");
 static readonly byte[] Key=Convert.FromBase64String(Env("KEY"));
 public static void Check(bool ok,string msg="没有访问权限",int status=403){if(!ok)throw new Fault(msg,status);}
 public static string Uid()=>Guid.NewGuid().ToString("N");
 public static string Hash(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
 public static string Password(string pass,string? stored=null){
  Check(pass.Length is >=10 and <=128,"密码请使用 10 至 128 个字符",400);
  var salt=stored==null?RandomNumberGenerator.GetBytes(16):Convert.FromBase64String(stored.Split('.')[0]);
  return Convert.ToBase64String(salt)+"."+Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(pass,salt,600000,HashAlgorithmName.SHA256,32));
 }
 public static bool Match(string pass,string hash)=>pass.Length is >=10 and <=128 && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Password(pass,hash)),Encoding.ASCII.GetBytes(hash));
 public static string Seal(string s){
  using var a=new AesGcm(Key,16);
  var n=RandomNumberGenerator.GetBytes(12);var b=Encoding.UTF8.GetBytes(s);var t=new byte[16];var c=new byte[b.Length];
  a.Encrypt(n,b,c,t);return Convert.ToBase64String([..n,..t,..c]);
 }
 public static string Reveal(string s){
  using var a=new AesGcm(Key,16);var b=Convert.FromBase64String(s);var c=new byte[b.Length-28];
  a.Decrypt(b[..12],b[28..],b[12..28],c);return Encoding.UTF8.GetString(c);
 }
 public static async Task Init(){
  Check(Key.Length==32,"XX_KEY 必须为 32 字节 Base64");
  Directory.CreateDirectory(Audio);
  await Exec(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"schema.sql")));
  if((await One("select id from users limit 1")).Count==0)
   await Exec("insert into users(id,login,name,hash,role,cloud) values($1,'admin','系统管理员',$2,'admin',true) on conflict do nothing",Uid(),Password(Env("ADMIN")));
 }
 public static NpgsqlCommand Cmd(string sql,object[] p){
  var c=Db.CreateCommand(sql);
  foreach(var x in p)c.Parameters.Add(new NpgsqlParameter{Value=x});return c;
 }
 public static async Task<int> Exec(string sql,params object[] p){await using var c=Cmd(sql,p);return await c.ExecuteNonQueryAsync();}
 public static async Task<List<Row>> Rows(string sql,params object[] p){
  await using var c=Cmd(sql,p);await using var r=await c.ExecuteReaderAsync();
  List<Row> list=[];
  while(await r.ReadAsync()){
   var row=new Row();for(int i=0;i<r.FieldCount;i++)row[r.GetName(i)]=r.IsDBNull(i)?null:r.GetValue(i);
   list.Add(row);
  }
  return list;
 }
 public static async Task<Row> One(string sql,params object[] p)=>(await Rows(sql,p)).FirstOrDefault()??new();
 public static Task Audit(Row u,string act,string target)=>Exec("insert into audit(actor,action,target) values($1,$2,$3)",u.S("login"),act,target);
 public static string Val(this JsonElement j,string k,int max=200,bool require=false){
  string s=j.ValueKind==JsonValueKind.Object&&j.TryGetProperty(k,out var v)?v.ToString().Trim():"";
  Check(s.Length<=max&&(!require||s!="")&&!s.Contains('\0'),"请检查字段 "+k,400);return s;
 }
 public static bool Flag(this JsonElement j,string k)=>j.Val(k).Equals("true",StringComparison.OrdinalIgnoreCase);
 public static int Num(this JsonElement j,string k,int def=0)=>int.TryParse(j.Val(k),out int i)?i:def;
 public static string ValidId(string s){Check(Regex.IsMatch(s,"^[a-f0-9]{32}$"),"编号不正确",400);return s;}
 public const string Public="id,login,name,role,dept,groups,reader,cloud,active,reset";
 public static async Task<Row> User(string token){
  var u=await One($"select {Public} from users where active and not deleted and id=(select uid from sessions where token=$1 and expires>now())",Hash(token));
  Check(u.Count>0,"登录已失效，请重新登录",401);return u;
 }
 public static async Task<object> Profile(Row u,string token="")=>new{user=u,token,policy=await One("select * from policy"),templates=await Rows("select name from templates order by name")};
 public static async Task<object> Login(JsonElement j){
  string login=j.Val("login",64,true).ToLowerInvariant(),pass=j.Val("password",128,true);
  await Exec("delete from failed where at<now()-interval '10 min'");
  Check((await One("select count(*) n from failed where login=$1",login)).I("n")<8,"登录尝试过多，请稍后再试",429);
  var u=await One($"select {Public},hash from users where login=$1 and active and not deleted",login);
  if(u.Count==0||!Match(pass,u.S("hash"))){await Exec("insert into failed(login) values($1)",login);throw new Fault("账号或密码错误，或账号已被停用",401);}
  u.Remove("hash");await Exec("delete from failed where login=$1",login);var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
  await Exec("delete from sessions where expires<now()");
  await Exec("insert into sessions values($1,$2,now()+interval '7 days')",Hash(token),u.Id);
  await Audit(u,"登录",login);return await Profile(u,token);
 }
 public static async Task<object> AdminOp(Row u,string op,JsonElement j){
  Check(u.Admin);
  var id=j.Val("id");
  switch(op){
   case "users":return await Rows($"select {Public} from users where not deleted order by login");
   case "audit":return await Rows("select * from audit order by at desc limit 300");
   case "config":return new{policy=await One("select * from policy"),models=await Rows("select kind,url,model from models"),templates=await Rows("select * from templates order by name")};
   case "user":{
    var login=j.Val("login",64,true).ToLowerInvariant();var role=j.Val("role");string p=j.Val("password",128);
    Check(role is "admin" or "member" or "manager" && Regex.IsMatch(login,@"^[a-z0-9_@.-]+$"),"请检查账号或角色",400);
    string name=j.Val("name",80,true),dept=j.Val("dept",80),groups=j.Val("groups",500);
    if(id==""){
     id=Uid();await Exec("insert into users(id,login,name,hash,dept,groups,role,reader,cloud) values($1,$2,$3,$4,$5,$6,$7,$8,$9)",id,login,name,Password(p),dept,groups,role,j.Flag("reader"),j.Flag("cloud"));
    }else{
     Check(id!=u.Id||role=="admin"&&j.Flag("active")&&p=="","不能停用、降级或重置自己的账号",400);
     Check(await Exec("update users set name=$2,dept=$3,groups=$4,role=$5,reader=$6,cloud=$7,active=$8,hash=coalesce(nullif($9,''),hash),reset=reset or $9<>'' where id=$1 and not deleted",id,name,dept,groups,role,j.Flag("reader"),j.Flag("cloud"),j.Flag("active"),p==""?"":Password(p))==1);
     if(!j.Flag("active")||p!="")await Exec("delete from sessions where uid=$1",id);
    }break;
   }
   case "deleteUser":case "revoke":
    Check(id!=u.Id);
    if(op=="deleteUser")await Exec("update users set active=false,deleted=true where id=$1",ValidId(id));
    await Exec("delete from sessions where uid=$1",ValidId(id));break;
   case "policy":
    var audio=j.Val("audio");Check(audio is "text" or "optional" or "all");
    await Exec("update policy set audio=$1,auto=$2,ai=$3,offline=$4",audio,j.Flag("auto"),j.Flag("ai"),j.Flag("offline"));break;
   case "template":
    id=j.Val("name",50,true);await Exec("insert into templates values($1,$2) on conflict(name) do update set prompt=$2",id,j.Val("prompt",4000,true));break;
   case "model":case "probe":
    id=j.Val("kind");await AI.Configure(j,op=="probe");break;
   default:throw new Fault("未知操作",404);
  }
  await Audit(u,op,id);return new{ok=true};
 }
}
