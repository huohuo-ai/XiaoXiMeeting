using System;
using System.IO;
using System.Text;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace XiaoXi {
public class Meeting {
 public string Id=Guid.NewGuid().ToString("N"),Title="",People="",Notes="",Transcript="",Summary="",Started=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
 public int Bytes,Rev;
 public bool Finished,InProgress,Remote,Pending,Conflict,Private,Archive,Archived,AwaitCloud,NeedsUpload;
 public string Category="通用会议",Mutation="",Problem="";
 public void Queue(){Mutation=Guid.NewGuid().ToString("N");Pending=true;Problem="";Save();}
 public string Audio(){return Path.Combine(Store.Root,Id+".wav");}
 public string FileName(){return Path.Combine(Store.Root,Id+".sj");}
 public void Save(){Store.Save(FileName(),this);}
}
public class Person {public string name="",login="",dept="",id="";public bool reset,cloud;}
public class Rules {public string audio="text";public bool offline,auto,ai;}
public class Template {public string name="";}
public class Session {
 public Person user=new Person();public Rules policy=new Rules();public Template[] templates=new Template[0];
 public string token="",server="";public long checkedAt;public bool remember=true;
 public bool Offline(){return policy.offline&&!user.reset&&checkedAt<=DateTime.UtcNow.Ticks&&DateTime.UtcNow.Ticks-checkedAt<TimeSpan.TicksPerDay;}
}
public class Pref {public int source;public bool cloud,restricted,archive;public string category="通用会议";}
public class Reply {public string id="",error="",err="",state="",text="",summary="",audio="",transcript="",title="",notes="",people="";public int rev;public bool archived;}
class Rejected:Exception{public int code;public Rejected(int c,string msg):base(msg){code=c;}}
static class Hub {
 public static Session S=new Session();
 public static string Server="https://huiyi.xiya3333.com";
 public static bool Online,Expired;
 static HttpClient client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromMinutes(30)};
 public static async Task<T> Post<T>(string op,object payload,CancellationToken ct=default(CancellationToken)){
  using(var limit=CancellationTokenSource.CreateLinkedTokenSource(ct))
  using(var req=new HttpRequestMessage(HttpMethod.Post,Server+"/api/v1/"+op)){
   limit.CancelAfter(op=="me"?7000:op=="asr"?180000:op.StartsWith("upload")?1800000:30000);
   req.Headers.Add("X-XiaoXi","3");
   if(S.token!=""&&op!="login")req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",S.token);
   req.Content=payload as HttpContent??new StringContent(Store.Json().Serialize(payload),Encoding.UTF8,"application/json");
   using(var res=await client.SendAsync(req,limit.Token)){
    string json=await res.Content.ReadAsStringAsync();
    if(!res.IsSuccessStatusCode){
     string msg="服务器返回 "+(int)res.StatusCode;
     try{var err=Store.Json().Deserialize<Reply>(json);if(err.error!="")msg=err.error;}catch{}
     if((int)res.StatusCode==401&&op!="login"){Expired=true;Online=false;if(File.Exists(Store.Settings))File.Delete(Store.Settings);}
     throw new Rejected((int)res.StatusCode,msg);
    }
    return Store.Json().Deserialize<T>(json);
   }
  }
 }
 public static void Accept(Session s,bool keep){
  if(String.IsNullOrEmpty(s.token))s.token=S.token;
  s.server=Server;s.checkedAt=DateTime.UtcNow.Ticks;s.remember=keep;
  S=s;Online=true;Expired=false;
  if(keep&&!s.user.reset)Store.Save(Store.Settings,s);
  else if(File.Exists(Store.Settings))File.Delete(Store.Settings);
 }
 public static async Task Validate(){
  var s=await Post<Session>("me",new{});
  if(s.user.id!=S.user.id||s.user.reset){Expired=true;Online=false;throw new Exception("请重新登录");}
  Accept(s,S.remember);
 }
 public static async Task<string> Cloud(Meeting m,CancellationToken ct,Action<string> status){
  var sb=new StringBuilder();
  using(var f=File.OpenRead(m.Audio())){
   f.Position=44;
   while(f.Position<f.Length){
    long sec=(f.Position-44)/Wave.Rate;
    var mark=TimeSpan.FromSeconds(sec).ToString(@"hh\:mm\:ss");
    status("云端识别  ·  "+mark);
    int n=(int)Math.Min(300*Wave.Rate,f.Length-f.Position);
    byte[] data=new byte[n+44];Wave.Header(n).CopyTo(data,0);
    int pos=44;while(pos<data.Length){int read=await f.ReadAsync(data,pos,data.Length-pos,ct);if(read<=0)throw new EndOfStreamException();pos+=read;}
    var r=await Post<Reply>("asr",new ByteArrayContent(data),ct);
    if(!String.IsNullOrWhiteSpace(r.text))sb.AppendLine("["+mark+"]  "+r.text);
   }
  }
  if(sb.Length==0)throw new Exception("没有识别到语音。");return sb.ToString().TrimEnd();
 }
 public static bool Login(){
  var custom=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"server.txt");
  if(File.Exists(custom)){
   Uri uri=new Uri(File.ReadAllText(custom).Trim());
   if(uri.Scheme!="https"||uri.UserInfo!="")throw new Exception("企业地址需要 HTTPS");
   Server=uri.GetLeftPart(UriPartial.Authority);
  }
  var w=new Window{Title="小西会议 · 企业登录",Width=438,Height=550,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen,FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=14,Background=Brushes.White};
  var p=new StackPanel{Margin=new Thickness(40,34,40,12)};w.Content=p;
  var color=(Brush)new BrushConverter().ConvertFromString("#087C68");
  p.Children.Add(new TextBlock{Text="小西会议",FontSize=28,Foreground=color,FontWeight=FontWeights.Bold});
  p.Children.Add(new TextBlock{Text=Server,Foreground=Brushes.SlateGray,Margin=new Thickness(0,8,0,20)});
  var login=new TextBox{Height=38,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(9,0,9,0)};
  var pass=new PasswordBox{Height=38,Padding=login.Padding,VerticalContentAlignment=VerticalAlignment.Center};
  var next=new PasswordBox{Height=38,Padding=login.Padding,VerticalContentAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed};
  var label=new TextBlock{Text="用户名"};var pw=new TextBlock{Text="密码",Margin=new Thickness(0,14,0,5)};
  var extra=new TextBlock{Text="首次登录，请设置新密码（至少 10 位）",Margin=pw.Margin,Visibility=Visibility.Collapsed};
  var keep=new CheckBox{Content="在此 Windows 账户保持登录",IsChecked=true,Margin=new Thickness(0,14,0,14)};
  var ok=new Button{Content="登录",Foreground=Brushes.White,Background=color,Height=42,IsDefault=true,IsEnabled=false};
  var msg=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0),Foreground=Brushes.DarkSlateGray};
  foreach(var v in new UIElement[]{label,login,pw,pass,extra,next,keep,ok,msg})p.Children.Add(v);
  bool changing=false;
  Action accept=()=>{if(w.IsVisible)w.DialogResult=true;};
  w.Loaded+=async delegate{
   try{
    if(File.Exists(Store.Settings)){
     var prev=Store.Load<Session>(Store.Settings);
     if(prev.server==Server&&prev.remember){
      S=prev;login.Text=prev.user.login;msg.Text="正在验证登录…";
      try{await Validate();accept();return;}
      catch(Exception ex){
       if(!Expired&&S.Offline()&&(ex is HttpRequestException||ex is TaskCanceledException)){Online=false;accept();return;}
       msg.Text="请重新登录。";S=new Session();
      }
     }
    }else{
     msg.Text="正在连接企业服务器…";
     using(var timeout=new CancellationTokenSource(6000))
     using(var r=await client.GetAsync(Server+"/health",timeout.Token))msg.Text=r.IsSuccessStatusCode?"已连接企业服务器":"服务器暂时无法登录";
    }
   }catch{msg.Text="未连通企业服务器，请检查网络或联系管理员。";}
   ok.IsEnabled=true;login.Focus();
  };
  ok.Click+=async delegate{
   ok.IsEnabled=false;
   try{
    var s=changing?await Post<Session>("password",new{old=pass.Password,password=next.Password}):await Post<Session>("login",new{login=login.Text,password=pass.Password});
    Accept(s,keep.IsChecked==true);
    if(s.user.reset){changing=true;login.IsEnabled=false;next.Visibility=extra.Visibility=Visibility.Visible;ok.Content="更新密码并进入";msg.Text="";next.Focus();}
    else accept();
   }catch(Exception ex){msg.Text=ex is Rejected?ex.Message:"无法登录，请检查网络及企业服务状态。";}
   finally{ok.IsEnabled=true;}
  };
  return w.ShowDialog()==true;
 }
}
}
