using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Shapes;
using System.Collections.Generic;
using Microsoft.Win32;
using Path=System.IO.Path;
[assembly:AssemblyTitle("小西会议")]
[assembly:AssemblyVersion("3.0.0.0")]

namespace XiaoXi {
partial class App {
 Window win;
 readonly List<Meeting> meetings=new List<Meeting>();
 readonly MediaPlayer player=new MediaPlayer();
 readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
 Recorder rec;Meeting current;
 int quiet;bool heard;
 LocalAsr live;CancellationTokenSource liveStop;int shown=-1;bool finishing;
 bool playing,updating,dirty,binding;int tab,ticks,screen;CancellationTokenSource operation;
 FrameworkElement[] pages;Button[] nav,tabs;TextBox[] editors;
 static Brush Ink(string color){return (Brush)new BrushConverter().ConvertFromString(color);}
 static void Show(UIElement v,bool show){v.Visibility=show?Visibility.Visible:Visibility.Collapsed;}
 static string Time(double s){return TimeSpan.FromSeconds(Math.Max(0,s)).ToString(@"hh\:mm\:ss");}
 void Info(string s){MessageBox.Show(win,s,"小西会议",MessageBoxButton.OK,MessageBoxImage.Information);}
 bool Ask(string s){return MessageBox.Show(win,s,"小西会议",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;}
 static string Problem(Exception e){
  if(e is OperationCanceledException)return "已取消或请求超时，可稍后重试。";
  if(e is System.Net.Http.HttpRequestException)return "无法连接云端，请检查网络和服务地址。";
  return e.Message;
 }
 public App(){
  System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
  using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))win=(Window)XamlReader.Load(s);
  Bind(); Directory.CreateDirectory(Store.Root);
  int failures=0;
  foreach(string f in Directory.GetFiles(Store.Root,"*.sj")){
   try{
    var m=Store.Load<Meeting>(f);
    if(m.Id!=Path.GetFileNameWithoutExtension(f))throw new IOException();
    if(m.InProgress){
     if(File.Exists(m.Audio()))m.Bytes=Wave.Repair(m.Audio());
     m.InProgress=false;m.AwaitCloud=false;m.Queue();
    }
    if(m.AwaitCloud||(!m.Pending&&m.Rev==0)){m.AwaitCloud=false;m.Queue();}meetings.Add(m);
   }catch{failures++;}
  }
  win.Loaded+=delegate{if(failures>0)Info("有 "+failures+" 个本地文件未能读取。已保留原文件，请检查用户账户及磁盘权限。");};
  pages=new FrameworkElement[]{NewPage,ListPage,ConfigPage,DetailPage};
  nav=new[]{NavNew,NavList,NavConfig};tabs=new[]{Tab0,Tab1,Tab2};editors=new[]{Text0,Text1,Text2};
  for(int i=0;i<3;i++){
   int n=i;nav[i].Click+=delegate{Page(n);};tabs[i].Click+=delegate{Select(n);};
   editors[i].TextChanged+=delegate{Changed();Hint();};
  }
  DTitle.TextChanged+=delegate{Changed();};DPeople.TextChanged+=delegate{Changed();};
  Back.Click+=delegate{Page(1);};NewMeeting.Click+=delegate{Page(0);};
  Search.TextChanged+=delegate{List();};
  StartStop.Click+=delegate{
   if(finishing){StartStop.IsEnabled=false;liveStop.Cancel();return;}
   if(rec==null)Begin();else End(true);
  };
  Pause.Click+=delegate{rec.Paused=!rec.Paused;Pause.Content=rec.Paused?"继续":"暂停";MicState.Text=rec.Paused?"已暂停":"正在录音";};
  Stamp.Click+=delegate{LiveNotes.AppendText((LiveNotes.Text.Length==0?"":"\r\n")+"["+Clock.Text+"] ");LiveNotes.Focus();LiveNotes.CaretIndex=LiveNotes.Text.Length;LiveNotes.ScrollToEnd();};
  for(int i=0;i<73;i++)Meter.Children.Add(new Rectangle{Width=2.5,Height=4,RadiusX=2,RadiusY=2,Fill=Ink("#249E87"),VerticalAlignment=VerticalAlignment.Center});
  Device.ItemsSource=Recorder.Inputs();Device.SelectedIndex=0;
  Device.DropDownOpened+=delegate{
   string selected=Device.SelectedItem as string;var devices=Recorder.Inputs();
   Device.ItemsSource=devices;Device.SelectedIndex=Math.Max(0,Array.IndexOf(devices,selected));
  };
  BindEnterprise();
  Import.Click+=async delegate{await ImportRecording();};
  StopImport.Click+=delegate{if(operation!=null){StopImport.IsEnabled=false;operation.Cancel();}};
  Save.Click+=delegate{Commit();Status.Text="修改已保存，联网后自动同步。";Kick();};
  Export.Click+=delegate{Output(false);};ExportAudio.Click+=delegate{Output(true);};
  Remove.Click+=delegate{DeleteMeeting();};
  Retry.Click+=async delegate{if(operation!=null)operation.Cancel();else await Process(false);};
  Generate.Click+=async delegate{await Process(true);};
  Play.Click+=delegate{
   if(playing){player.Pause();playing=false;Play.Content="播放";}
   else{player.Play();playing=true;Play.Content="暂停";}
  };
  player.MediaEnded+=delegate{StopPlay(false);};
  player.MediaFailed+=delegate{StopPlay(true);Status.Text="无法回放，请导出 WAV 后使用系统播放器。";};
  Seek.ValueChanged+=delegate{if(!updating){player.Position=TimeSpan.FromSeconds(Seek.Value);Position.Text=Time(Seek.Value);}};
  timer.Tick+=delegate{Tick();};timer.Start();
  win.Closing+=(s,e)=>{

   if(operation!=null||finishing){e.Cancel=true;Info("请等待当前任务完成，或先取消任务。");return;}
   if(rec!=null){e.Cancel=true;if(Ask("结束录音并完成本地转写后退出？"))End(false);return;}
   try{Commit();}catch(Exception ex){e.Cancel=true;Info(ex.Message);return;}player.Close();
  };
  Reset();Refresh();Page(0);
 }
 void Refresh(){
  ModeLabel.Text=(pref.cloud?"云端转写":"本地识别")+"  ·  "+(pref.restricted?"保密":"普通");
  RecordHint.Text=(new[]{"麦克风","系统声音","混合录音"})[pref.source]+"  ·  "+(pref.cloud?"会后上传音频转写":"本地实时转写")+"  ·  文字自动同步"+(Archive.IsChecked==true?"，录音归档":"");
 }
 void Reset(){
  Subject.Text=DateTime.Now.ToString("M 月 d 日 HH:mm")+" 会议";Attendees.Clear();Consent.IsChecked=false;LiveNotes.Clear();
  LiveText.Clear();LiveState.Text="本机识别";Show(LivePlaceholder,true);Clock.Text="00:00:00";MicState.Text="准备就绪";Lamp.Fill=Ink("#75908F");
  foreach(Rectangle bar in Meter.Children)bar.Height=4;
 }
 void Page(int n){

  if(rec!=null||operation!=null||finishing)return;
  Commit();StopPlay(true);screen=n;
  for(int i=0;i<4;i++)Show(pages[i],i==n);
  for(int i=0;i<3;i++)nav[i].Background=i==(n==3?1:n)?Ink("#275C55"):Brushes.Transparent;
  Today.Text=DateTime.Now.ToString("yyyy 年 M 月 d 日  dddd",new System.Globalization.CultureInfo("zh-CN"));
  if(n==1)List();
  if(n==2)DisplaySettings();
 }
 void Lock(bool yes){foreach(var b in nav)b.IsEnabled=!yes;}
 void LiveSave(){
  current.Title=Subject.Text.Trim()==""?"未命名会议":Subject.Text.Trim();current.People=Attendees.Text;current.Notes=LiveNotes.Text;current.Bytes=rec.Count;if(live!=null)current.Transcript=live.Text.TrimEnd();current.Save();
 }
 void Begin(){
  if(Consent.IsChecked!=true){Info("开始前请告知参会人并勾选授权确认。");return;}
  if(Hub.Expired||(!Hub.Online&&!Hub.S.Offline())){Info("请先联网并重新登录。");return;}
  if(Device.SelectedIndex<0)return;
  current=NewRecord();current.InProgress=true;rec=new Recorder();quiet=0;heard=false;
  try{
   LiveSave();rec.Start(current.Audio(),Device.SelectedIndex,pref.source);
  }catch(Exception ex){
   rec.Dispose();rec=null;File.Delete(current.FileName());File.Delete(current.Audio());Info(ex.Message);return;
  }
  shown=-1;liveStop=new CancellationTokenSource();live=new LocalAsr(current.Audio(),true,liveStop.Token);LiveState.Text="加载模型中…";
  Lock(true);Consent.IsEnabled=Device.IsEnabled=false;Stamp.IsEnabled=true;Show(Pause,true);Pause.Content="暂停";
  RecordIcon.CornerRadius=new CornerRadius(2);StartStop.Background=Ink("#BE4A40");RecordLabel.Text="结束录音";Lamp.Fill=Ink("#E35247");MicState.Text="正在录音";
 }
 async void End(bool open){
  if(finishing||rec==null)return;finishing=true;
  StartStop.IsEnabled=Stamp.IsEnabled=Pause.IsEnabled=false;
  rec.Dispose();var error=rec.Error;var session=live;
  MicState.Text="正在保存";LiveState.Text="完成最后一段…";RecordLabel.Text="整理中";
  session.Finish();
  await Task.Yield();
  while(!session.Job.IsCompleted){
   if(await Task.WhenAny(session.Job,Task.Delay(2000))!=session.Job){
    RecordLabel.Text="只保留已识别部分";StartStop.IsEnabled=!liveStop.IsCancellationRequested;
    LiveState.Text="收尾中  ·  "+Time(session.Seconds)+" / "+Clock.Text;
   }
  }
  await session.Job;liveStop.Dispose();
  current.InProgress=false;
  current.Finished=session.Error==""&&!String.IsNullOrWhiteSpace(session.Text);
  bool saved=false;
  try{LiveSave();saved=true;}catch(Exception ex){error=ex.Message;}
  live=null;rec=null;finishing=false;
  Lock(false);StartStop.IsEnabled=Pause.IsEnabled=Consent.IsEnabled=Device.IsEnabled=true;Show(Pause,false);
  RecordIcon.CornerRadius=new CornerRadius(7);StartStop.Background=Ink("#087C68");RecordLabel.Text="开始录音";
  meetings.Add(current);Reset();Refresh();
  if(saved&&!current.AwaitCloud){current.Queue();Kick();}
  if(saved&&current.AwaitCloud){Detail(current);await Process(false,true);if(!open){while(syncing)await Task.Delay(200);win.Close();}return;}
  if(error!=null)Info("录音已停止，请检查本地文件。\n"+error);
  if(!open&&saved&&error==null){while(syncing)await Task.Delay(200);win.Close();return;}
  Detail(current);
  if(!saved){dirty=true;Status.Text="保存失败，请检查磁盘并导出文本。";}
  else if(session.Error!="")Status.Text="录音已保留，可重新转写。"+session.Error;
  else if(!current.Finished)Status.Text=heard?"未识别到有效文字，可以回放或重新转写。":"请检查麦克风及音量，未识别到语音。";
  else Status.Text=File.Exists(current.Audio())?"已完成本地转写，请核对人名和数字。":"已完成本地转写，已按设置清除原录音。";
 }
 void Tick(){
  ticks++;if(ticks%300==0)Kick();
  if((Hub.Expired||(!Hub.Online&&Hub.S.checkedAt>0&&!Hub.S.Offline()))&&rec==null&&!closing&&operation==null){closing=true;Info("登录失效。请重新打开软件并登录。");win.Close();return;}
  if(rec!=null&&!finishing){
   if(live!=null){
    if(live.Error!="")LiveState.Text="识别中断，录音继续，可会后重试";
    else if(live.Ready)LiveState.Text=rec.Paused?"已暂停":"本机识别中  ·  "+Time(live.Seconds);
    if(shown!=live.Revision){shown=live.Revision;
     bool follow=LiveText.VerticalOffset>=LiveText.ExtentHeight-LiveText.ViewportHeight-25;
     LiveText.Text=live.Text;Show(LivePlaceholder,LiveText.Text=="");if(follow)LiveText.ScrollToEnd();
    }
   }
   if(rec.Error!=null){End(true);return;}
   Clock.Text=Time(rec.Count/(double)Wave.Rate);
   if(!rec.Paused){
    if(rec.Peak>=100){heard=true;if(quiet>=60)Refresh();quiet=0;}
    else if(++quiet==60)RecordHint.Text="持续低音量，请检查是否静音或选错麦克风";
   }
   if(ticks%40==0)try{LiveSave();}catch{RecordHint.Text="文字暂存失败，请检查磁盘空间。";}
   int last=Meter.Children.Count-1;
   for(int i=0;i<last;i++)((Rectangle)Meter.Children[i]).Height=((Rectangle)Meter.Children[i+1]).Height;
   ((Rectangle)Meter.Children[last]).Height=rec.Paused?4:4+58*Math.Sqrt(rec.Peak/32768.0);
  }
  if(playing){updating=true;Seek.Value=player.Position.TotalSeconds;Position.Text=Time(Seek.Value);updating=false;}
  if(dirty&&ticks%30==0)try{Commit();}catch{Status.Text="本机保存失败，请检查磁盘并导出文本。";}
 }
 void List(){
  string q=Search.Text.Trim();Rows.Children.Clear();
  foreach(var m in meetings.OrderByDescending(x=>x.Started)){
   if(String.Join(" ",m.Title,m.People,m.Notes,m.Transcript,m.Summary,m.Started).IndexOf(q,StringComparison.OrdinalIgnoreCase)<0)continue;
   var p=new StackPanel();
   p.Children.Add(new TextBlock{Text=m.Title,FontSize=17,FontWeight=FontWeights.DemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
   p.Children.Add(new TextBlock{Text=m.Started+"     ·     "+Time(m.Bytes/(double)Wave.Rate)+"     ·     "+State(m)+(m.People==""?"":"     ·     "+m.People),Margin=new Thickness(0,8,0,0),Foreground=Ink("#52736E"),FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis});
   var row=new Button{Content=p,Background=Brushes.White,HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,0,6,9),Padding=new Thickness(20,17,20,17)};
   row.Click+=delegate{Detail(m);};Rows.Children.Add(row);
  }
  int count=Rows.Children.Count;ListCount.Text=count>0?"本机共找到 "+count+" 场会议":q==""?"还没有会议记录，开始录音后会自动保存到这里。":"没有匹配的会议。";
 }
 string State(Meeting m){return m.Conflict?"版本冲突":(m.Pending||m.NeedsUpload)?"待同步":m.Rev>0?"已同步":m.Finished?"已转写":String.IsNullOrWhiteSpace(m.Transcript)?"待转写":"有文字记录";}
 void StopPlay(bool close){
  playing=false;Play.Content="播放";player.Stop();if(close)player.Close();
  updating=true;Seek.Value=0;Position.Text="00:00:00";updating=false;
 }
 void Detail(Meeting m){
  Page(3);current=m;binding=true;DTitle.Text=m.Title;DPeople.Text=m.People;
  Text0.Text=m.Transcript;Text1.Text=m.Summary;Text2.Text=m.Notes;binding=false;dirty=false;
  Select(m.Transcript==""&&m.Notes!=""?2:0);
  Seek.Maximum=m.Bytes/(double)Wave.Rate;
  if(m.Bytes>0&&File.Exists(m.Audio()))player.Open(new Uri(m.Audio()));
  Actions();SyncStatus();Status.Text=m.Problem!=""?m.Problem:"修改自动同步至企业服务器。请核对转写稿和 AI 纪要。";
 }
 void Actions(){
  var m=current;bool audio=File.Exists(m.Audio())&&m.Bytes>0,busy=operation!=null;
  Play.IsEnabled=Seek.IsEnabled=ExportAudio.IsEnabled=audio;
  Retry.IsEnabled=busy||audio;Retry.Content=busy?"取消任务":m.Finished?"重新转写":pref.cloud&&!m.Private?"云端转写":"本地转写";
  Meta.Text=m.Started+"    ·    "+Time(m.Bytes/(double)Wave.Rate)+"    ·    "+State(m)+(audio?"":"    ·    无本地录音");
  Lock(busy);Back.IsEnabled=Remove.IsEnabled=Generate.IsEnabled=Save.IsEnabled=Export.IsEnabled=!busy;
  foreach(var editor in editors)editor.IsReadOnly=busy;DTitle.IsReadOnly=DPeople.IsReadOnly=busy;
 }
 void Select(int n){
  tab=n;
  for(int i=0;i<3;i++){Show(editors[i],n==i);tabs[i].Background=Ink(i==n?"#C9EDE3":"#E6EEEF");}
  Hint();
 }
 void Hint(){
  Placeholder.Text=new[]{"点击「本地转写」识别这段录音，也可以手动输入。","生成纪要或手动记录讨论、决议和后续事项。","记录会议中的重点和想法。"}[tab];
  Show(Placeholder,editors[tab].Text.Length==0);
 }
 void Changed(){if(!binding&&screen==3)dirty=true;}
 void Commit(){
  if(!dirty||current==null)return;
  current.Title=String.IsNullOrWhiteSpace(DTitle.Text)?"未命名会议":DTitle.Text.Trim();current.People=DPeople.Text;
  current.Transcript=Text0.Text;current.Summary=Text1.Text;current.Notes=Text2.Text;current.Queue();dirty=false;SyncStatus();
 }
 void Output(bool wav){
  Commit();var d=new SaveFileDialog{Filter=wav?"WAV 录音|*.wav":"文本文件|*.txt",FileName=String.Join("_",current.Title.Split(Path.GetInvalidFileNameChars()))};
  if(d.ShowDialog(win)!=true)return;
  if(wav)File.Copy(current.Audio(),d.FileName,true);
  else File.WriteAllText(d.FileName,String.Join("\r\n",current.Title,current.Started+"    "+Time(Seek.Maximum),"参会人："+current.People,"","\u3010会议纪要 · 请核对\u3011",current.Summary,"","【随手记】",current.Notes,"","【转写稿】",current.Transcript),Encoding.UTF8);
  Status.Text="已导出。请妥善保管文件。";
 }
 void DeleteMeeting(){
  Commit();var m=current;
  if(syncing||m.Pending||m.NeedsUpload){Info("请先完成同步再删除本地记录。");return;}
  if(!Ask("永久删除本机的录音和文字记录？\n已导出的文件及任何历史远端副本不受影响。"))return;
  try{
   StopPlay(true);File.Delete(m.Audio());File.Delete(m.FileName());meetings.Remove(m);
  }catch(Exception e){Status.Text="删除未完成。"+Problem(e);return;}
  Page(1);
 }
 async Task ImportRecording(){
  if(Hub.Expired||(!Hub.Online&&!Hub.S.Offline())){Info("请先联网登录。");return;}
  var d=new OpenFileDialog{Filter="支持的录音 (*.wav, *.aac, *.m4a, *.mp3)|*.wav;*.aac;*.m4a;*.mp3|AAC 录音 (*.aac, *.m4a)|*.aac;*.m4a|MP3 录音 (*.mp3)|*.mp3|WAV 录音 (*.wav)|*.wav",Title="导入录音 · 在本机转换和识别"};
  if(d.ShowDialog(win)!=true)return;
  if(!Ask("请确认有权识别并同步该录音。"+RecordHint.Text+"\n软件将在本机保存 WAV 副本，每小时约 115 MB。原文件不变。"))return;
  string src=d.FileName;
  var m=NewRecord();m.Title=Path.GetFileNameWithoutExtension(src);
  var cancel=new CancellationTokenSource();operation=cancel;
  try{
   Lock(true);Import.IsEnabled=NewMeeting.IsEnabled=Rows.IsEnabled=Search.IsEnabled=false;
   StopImport.IsEnabled=true;ImportProgress.IsIndeterminate=true;Show(ImportInfo,true);
   ImportStatus.Text="正在导入  ·  "+m.Title;
   var progress=new Progress<int>(p=>{
    if(operation!=cancel)return;
    ImportProgress.IsIndeterminate=p<0;
    if(p>=0)ImportProgress.Value=p;
    ImportStatus.Text=(p<0?"正在转换":("正在转换 "+p+"%"))+"  ·  "+m.Title;
   });
   m.Bytes=await Task.Run(()=>Wave.Import(src,m.Audio(),cancel.Token,progress));
   cancel.Token.ThrowIfCancellationRequested();m.Save();meetings.Add(m);
  }catch(Exception e){
   File.Delete(m.Audio());if(!(e is OperationCanceledException))Info("导入失败。"+e.Message);return;
  }finally{
   operation=null;cancel.Dispose();Lock(false);Show(ImportInfo,false);
   Import.IsEnabled=NewMeeting.IsEnabled=Rows.IsEnabled=Search.IsEnabled=true;
  }
  Detail(m);await Process(false,true);
 }
 async Task Process(bool summary,bool initial=false){
  Commit();var m=current;
  if(summary){
   if(String.IsNullOrWhiteSpace(m.Transcript)){Info("请先转写或输入会议文字。");return;}
   if(m.Private){Info("保密会议不允许调用外部模型。");return;}
   if(!Ask("将最新文字、参会人和随手记同步到公司服务端，交由企业配置的模型生成纪要？成功后替换现有纪要。"))return;
  }else if(!initial&&m.Transcript!=""&&!Ask("按当前转写设置重新识别整段录音？成功后替换原转写稿及人工修改。"))return;
  operation=new CancellationTokenSource();var ct=operation.Token;Actions();
  try{
   if(summary){
    Status.Text="正在同步最新文字…";await GenerateMinutes(m,ct);
   }else if(pref.cloud&&!m.Private){
    string fail="";
    try{
     var result=await Hub.Cloud(m,ct,s=>Status.Text=s);
     m.Remote=true;m.AwaitCloud=false;m.Finished=true;Text0.Text=result;dirty=true;Commit();Select(0);Status.Text="云端转写完成。";
    }catch(Exception ex){fail=Problem(ex);}
    if(fail!=""){
     m.AwaitCloud=false;m.Remote=false;
     if(m.Transcript==""&&!ct.IsCancellationRequested){
      Status.Text="云端失败，正在改用本地识别…";var fallback=new LocalAsr(m.Audio(),false,ct);await fallback.Job;
      if(fallback.Error==""&&fallback.Text.Trim()!=""){Text0.Text=fallback.Text.TrimEnd();m.Finished=true;dirty=true;Commit();}
     }
     m.Queue();Status.Text="云端识别失败，已保留本地资料。"+fail;
    }
   }else{
    Select(0);Status.Text="正在加载本地模型…";var session=new LocalAsr(m.Audio(),false,ct);
    while(!session.Job.IsCompleted){
     await Task.WhenAny(session.Job,Task.Delay(300));
     if(session.Ready)Status.Text="本地转写  "+Time(session.Seconds)+" / "+Time(m.Bytes/(double)Wave.Rate);
    }
    await session.Job;ct.ThrowIfCancellationRequested();
    if(session.Error!="")throw new Exception(session.Error);
    var result=session.Text.TrimEnd();if(result=="")throw new Exception("未识别到有效语音，原稿保持不变。");
    m.Remote=false;m.AwaitCloud=false;Text0.Text=result;m.Finished=true;dirty=true;Commit();Text0.ScrollToHome();
    Status.Text="本地转写完成，请核对人名和数字。";
   }
  }catch(Exception ex){Status.Text=Problem(ex);}
  finally{operation.Dispose();operation=null;Actions();Kick();}
 }
 [STAThread] public static void Main(){
  bool first;
  using(var gate=new Mutex(true,"Local\\ShengJianDesktop_10",out first)){
   if(!first){MessageBox.Show("小西会议已经运行，请检查任务栏。");return;}
   try{
    Store.UseExistingLibrary();Store.Legacy=Store.Root;var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};app.DispatcherUnhandledException+=(s,e)=>{MessageBox.Show(Problem(e.Exception),"小西会议");e.Handled=true;};
    if(!Hub.Login())return;Store.SelectAccount(Hub.S.user.id);var ui=new App();app.MainWindow=ui.win;app.ShutdownMode=ShutdownMode.OnMainWindowClose;app.Run(ui.win);
   }catch(Exception ex){MessageBox.Show(ex.GetBaseException().Message,"小西会议启动失败");}
  }
 }
}
}
