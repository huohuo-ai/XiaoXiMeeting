using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Net.Http;
namespace XiaoXi {
partial class App{
 Pref pref=new Pref();bool syncing,setting,closing;string syncError="";
 string Options{get{return Path.Combine(Store.Root,"preferences.dat");}}
 void BindEnterprise(){
  if(File.Exists(Options))try{pref=Store.Load<Pref>(Options);}catch{}
  Portal.Click+=delegate{OpenPortal();};
  ChangePass.Click+=delegate{OpenPortal();Info("在网页版左侧账号菜单选择「修改密码」，修改后请重新登录客户端。");};
  Logout.Click+=async delegate{
   if(syncing||operation!=null||rec!=null){Info("请等待当前操作完成。");return;}
   if(!Ask("退出企业账号并关闭软件？未同步会议将在此账号下次登录时继续同步。"))return;
   closing=true;try{await Hub.Post<Reply>("logout",new{});}catch{}
   File.Delete(Store.Settings);win.Close();
  };
  Migrate.Click+=delegate{MigrateLegacy();};
  RetrySync.Click+=async delegate{await Sync();};
  Resolve.Click+=async delegate{
   if(syncing||operation!=null)return;
   var m=current;Commit();
   if(!Ask("采用服务器新版？本机未同步的文字会另存至加密的 .backup 文件，不会覆盖服务器。"))return;
   try{
    var r=await Hub.Post<Reply>("detail",new{id=m.Id});
    if(current!=m||screen!=3)return;
    Commit();Store.Save(m.FileName()+"."+DateTime.UtcNow.Ticks+".backup",m);
    m.Rev=r.rev;m.Transcript=r.transcript;m.Notes=r.notes;m.People=r.people;m.Title=r.title;m.Summary=r.summary;m.Pending=m.Conflict=false;m.Problem="";m.Save();Detail(m);
   }catch(Exception ex){Info(Problem(ex));}
  };
  SourceMode.SelectionChanged+=delegate{Preferences();};AsrMode.SelectionChanged+=delegate{Preferences();};Category.SelectionChanged+=delegate{Preferences();};
  Archive.Click+=delegate{Preferences();};PrivateMode.Click+=delegate{Preferences();};
  DisplaySettings();win.Loaded+=async delegate{await Sync();};
 }
 void OpenPortal(){System.Diagnostics.Process.Start(new ProcessStartInfo(Hub.Server){UseShellExecute=true});}
 void Preferences(){
  if(setting)return;
  pref.source=Math.Max(0,SourceMode.SelectedIndex);pref.restricted=PrivateMode.IsChecked==true;
  pref.cloud=AsrMode.SelectedIndex==1&&Hub.S.user.cloud&&!pref.restricted;
  pref.category=Category.SelectedItem as string??"通用会议";
  pref.archive=Archive.IsChecked==true;Store.Save(Options,pref);DisplaySettings();Refresh();
 }
 void DisplaySettings(){
  setting=true;var s=Hub.S;
  Account.Text=s.user.name+"   ·   "+s.user.dept+"   "+s.user.login;
  SourceMode.SelectedIndex=pref.source;PrivateMode.IsChecked=pref.restricted;
  AsrMode.IsEnabled=s.user.cloud&&!pref.restricted;
  if(!AsrMode.IsEnabled)pref.cloud=false;
  AsrMode.SelectedIndex=pref.cloud?1:0;
  Category.ItemsSource=s.templates.Select(t=>t.name).Concat(new[]{"通用会议"}).Distinct().ToArray();
  Category.SelectedItem=pref.category;if(Category.SelectedIndex<0)Category.SelectedIndex=0;
  Archive.IsEnabled=s.policy.audio=="optional";Archive.IsChecked=s.policy.audio=="all"||Archive.IsEnabled&&pref.archive;
  PolicyInfo.Text="会议文字自动同步。"+(s.user.cloud?"云端模式会传输音频。":"云端转写需管理员授权。")+(s.policy.auto?"普通会议自动生成纪要。":"")+(s.policy.ai?"普通会议自动提交模型分析。":"");
  setting=false;SyncStatus();
 }
 void SyncStatus(){
  var n=meetings.Count(x=>x.Pending||x.NeedsUpload||x.Conflict||x.AwaitCloud);
  string state=Hub.Expired?"请重新登录":syncing?"同步中":Hub.Online?"已连接":"离线";
  SyncLabel.Text=state+"  ·  待同步 "+n;
  string why=syncError!=""?syncError:meetings.Where(x=>x.Problem!="").Select(x=>x.Problem).FirstOrDefault();
  Connection.Text=Hub.Server+"   "+state+"   "+why;
  if(screen==3&&current!=null)Show(Resolve,current.Conflict);
 }
 Meeting NewRecord(){return new Meeting{Private=pref.restricted,Category=pref.category,Archive=Archive.IsChecked==true,AwaitCloud=pref.cloud};}
 void MigrateLegacy(){
  if(!Hub.Online&&!Hub.S.Offline()){Info("请先联网登录。");return;}
  if(!Directory.Exists(Store.Legacy)){Info("未找到旧版会议。");return;}
  var picker=new Microsoft.Win32.OpenFileDialog{InitialDirectory=Store.Legacy,Filter="旧版会议|*.sj",Multiselect=true};
  if(picker.ShowDialog(win)!=true)return;
  if(!Ask("将所选 "+picker.FileNames.Length+" 场旧会议复制到 "+Hub.S.user.login+" 并按当前企业策略自动上传？旧版原件和密钥不变。"))return;
  int n=0;
  foreach(var f in picker.FileNames){
   try{
    var m=Store.Load<Meeting>(f);
    if(!System.Text.RegularExpressions.Regex.IsMatch(m.Id,"^[a-f0-9]{32}$")||m.Id!=Path.GetFileNameWithoutExtension(f)||File.Exists(m.FileName())||m.InProgress)continue;
    var audio=Path.ChangeExtension(f,".wav");if(File.Exists(audio))File.Copy(audio,m.Audio());
    m.Private=pref.restricted;m.Archive=Archive.IsChecked==true;m.Rev=0;m.Queue();meetings.Add(m);n++;
   }catch{}
  }
  Info("已加入同步队列 "+n+" 场，其余为重复、未完成或无法读取的会议。");Kick();
 }
 async Task Push(Meeting m,bool manual,CancellationToken ct){
  if(m.Conflict)throw new Exception("请先处理版本冲突。");
  if(!m.Pending&&!m.NeedsUpload)return;
  string version=m.Mutation;
  try{
   if(m.Pending){
   var res=await Hub.Post<Reply>("save",new{id=m.Id,rev=m.Rev,mutation=version,title=m.Title,started=m.Started,people=m.People,notes=m.Notes,transcript=m.Transcript,summary=m.Summary,bytes=m.Bytes,mode=m.Remote?"cloud":"local",category=m.Category,@private=m.Private,manual=manual},ct);
   m.Rev=res.rev;m.Archived=res.archived;
   m.NeedsUpload=File.Exists(m.Audio())&&m.Bytes>0&&!m.Archived&&(res.audio=="all"||res.audio=="optional"&&m.Archive);
   m.Pending=m.Mutation!=version;m.Save();
   }else if(Hub.S.policy.audio=="text")m.NeedsUpload=false;
   if(m.NeedsUpload){
    using(var stream=File.OpenRead(m.Audio()))await Hub.Post<Reply>("upload?id="+m.Id,new StreamContent(stream),ct);
    m.Archived=true;m.NeedsUpload=false;
   }
   m.Problem="";
  }catch(Rejected ex){if(ex.code==409)m.Conflict=true;throw;}
  finally{if(meetings.Contains(m))m.Save();}
 }
 async Task Pull(Meeting m){
  if(m.Rev==0||m.Pending||dirty||operation!=null)return;
  var r=await Hub.Post<Reply>("detail",new{id=m.Id});
  if(m.Pending||dirty||operation!=null||!meetings.Contains(m)||m.Rev>=r.rev)return;
  m.Summary=r.summary;m.Rev=r.rev;m.Title=r.title;m.People=r.people;m.Notes=r.notes;m.Transcript=r.transcript;m.Save();
  if(current==m&&screen==3){binding=true;Text1.Text=m.Summary;DTitle.Text=m.Title;DPeople.Text=m.People;Text0.Text=m.Transcript;Text2.Text=m.Notes;binding=false;Status.Text="已同步服务器上的最新纪要。";}
 }
 async void Kick(){await Sync();}
 async Task Sync(){
  if(syncing||closing||operation!=null||rec!=null||Hub.Expired)return;
  syncing=true;SyncStatus();
  try{
   await Hub.Validate();syncError="";DisplaySettings();Refresh();
   foreach(var m in meetings.Where(x=>(x.Pending||x.NeedsUpload)&&!x.Conflict&&!x.AwaitCloud).ToList()){
    if(operation!=null||rec!=null||closing||!meetings.Contains(m))break;
    try{await Push(m,false,CancellationToken.None);}
    catch(Exception ex){m.Problem=Problem(ex);m.Save();}
   }
   if(screen==3&&current!=null&&rec==null)await Pull(current);
   if(screen==1)List();
  }catch(Exception ex){Hub.Online=false;syncError=Problem(ex);}
  finally{syncing=false;SyncStatus();}
 }
 async Task GenerateMinutes(Meeting m,CancellationToken ct){
  while(syncing)await Task.Delay(200,ct);
  await Push(m,true,ct);
  var job=await Hub.Post<Reply>("minutes",new{id=m.Id,rev=m.Rev},ct);
  Status.Text="服务端正在生成，取消等待不会终止已提交的生成。";
  for(int i=0;i<300;i++){
   await Task.Delay(2100,ct);var r=await Hub.Post<Reply>("job",new{id=job.id},ct);
   if(r.state=="failed")throw new Exception(r.err);
   if(r.state=="done"){
    var full=await Hub.Post<Reply>("detail",new{id=m.Id},ct);
    m.Rev=full.rev;m.Summary=full.summary;m.Save();binding=true;Text1.Text=m.Summary;binding=false;Select(1);Status.Text="纪要已同步，请核对。";return;
   }
  }
  Status.Text="仍在生成，可稍后在网页版查看。";
 }
}
}
