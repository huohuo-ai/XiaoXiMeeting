using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;
using System.Threading.Tasks;
namespace XiaoXi{
 partial class App{
  void Snap(string name,int w=1070,int h=733){
   var c=(FrameworkElement)win.Content;
   c.Measure(new Size(w,h));c.Arrange(new Rect(0,0,w,h));c.UpdateLayout();
   var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);image.Render(c);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
   using(var f=File.Create("bin/"+name+".png"))png.Save(f);
  }
  public async Task Integration(){
   Hub.Server="http://127.0.0.1:5143";
   Hub.Accept(await Hub.Post<Session>("login",new{login="admin",password="Example!Local88"}),true);
   await Hub.Validate();
   if(Hub.S.user.name==""||!Hub.S.user.cloud||!Hub.S.Offline())throw new Exception("Session");
   var m=new Meeting{Title="Windows 会议同步测试",Notes="本机接口测试",People="测试人员",Transcript="讨论产品",Bytes=32000,Archive=true};
   using(var f=File.Create(m.Audio())){f.Write(Wave.Header(m.Bytes),0,44);f.SetLength(m.Bytes+44);}
   meetings.Add(m);m.Queue();
   await Push(m,false,CancellationToken.None);
   if(m.Pending||m.Rev!=1||!m.Archived)throw new Exception("Sync");
   var r=await Hub.Post<Reply>("detail",new{id=m.Id});
   if(r.transcript!=m.Transcript||r.notes!=m.Notes)throw new Exception("Detail");
   var cloud=await Hub.Cloud(m,CancellationToken.None,x=>{});
   if(!cloud.Contains("转写成功"))throw new Exception("Cloud");
   Detail(m);
   await GenerateMinutes(m,CancellationToken.None);
   if(m.Summary!="测试结果")throw new Exception("Minutes");
   var saved=Store.Load<Meeting>(m.FileName());
   if(saved.Rev!=2||saved.Summary!=m.Summary)throw new Exception("Cache");
   await Hub.Post<Reply>("logout",new{});
   File.Delete(m.Audio());File.Delete(m.FileName());File.Delete(Store.Settings);
   Console.WriteLine("PASS C# login, offline cache, sync, archive, ASR, minutes, persistence, logout");
  }
  public void LiveTest(){
   SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(win.Dispatcher));
   var job=Integration();
   while(!job.IsCompleted){win.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background,new Action(delegate{}));Thread.Sleep(15);}
   job.GetAwaiter().GetResult();
  }
  class Simulated:NAudio.Wave.IWaveIn{
   public NAudio.Wave.WaveFormat WaveFormat{get;set;}
   public event EventHandler<NAudio.Wave.WaveInEventArgs> DataAvailable;
   public event EventHandler<NAudio.Wave.StoppedEventArgs> RecordingStopped;
   public void Dispose(){}
   public void StopRecording(){if(RecordingStopped!=null)RecordingStopped(this,new NAudio.Wave.StoppedEventArgs());}
   public void StartRecording(){
    byte[] bytes=new byte[WaveFormat.AverageBytesPerSecond];
    for(int i=0;i<bytes.Length;i+=WaveFormat.BitsPerSample/8){
     if(WaveFormat.BitsPerSample==32)BitConverter.GetBytes(0.2f).CopyTo(bytes,i);else BitConverter.GetBytes((short)6553).CopyTo(bytes,i);
    }
    DataAvailable(this,new NAudio.Wave.WaveInEventArgs(bytes,bytes.Length));
   }
  }
  public void TestSources(){
   for(int mode=0;mode<3;mode++){
    var r=new Recorder();var path=Path.Combine(Store.Root,Guid.NewGuid().ToString()+".wav");
    if(mode!=1)r.Add(new Simulated{WaveFormat=new NAudio.Wave.WaveFormat(16000,16,1)});
    if(mode!=0)r.Add(new Simulated{WaveFormat=new NAudio.Wave.WaveFormatExtensible(48000,32,2)});
    r.OpenFile(path);Thread.Sleep(430);r.Dispose();
    if(r.Error!=null||r.Count<4800||Math.Abs(BitConverter.ToInt16(File.ReadAllBytes(path),3600)-(mode==2?8800:6553))>50)throw new Exception("Mix failure "+mode+" "+r.Error);
    File.Delete(path);
   }
   Console.WriteLine("PASS simulated microphone PCM, stereo system float resampling, mixed capture");
  }
  public void Smoke(){
   TestSources();
   Snap("main");Page(2);Snap("config");var m=new Meeting{Title="测试会议",Notes="交付验收",People="记录员",Bytes=Wave.Rate+16000};
   m.Save();m.Notes+="通过";m.Save();
   if(Store.Load<Meeting>(m.FileName()).Notes!=m.Notes)throw new Exception("DPAPI");
   meetings.Add(m);Page(1);Search.Text="交付";if(Rows.Children.Count!=1)throw new Exception("Search");
   Search.Clear();Snap("imports",1070,733);
   Detail(m);Text0.Text="第一段发言";Commit();Snap("detail",906,650);
   Page(0);Snap("min",880,590);
   using(var f=File.Create(m.Audio())){f.Write(Wave.Header(0),0,44);f.SetLength(44+m.Bytes);}
   if(Wave.Repair(m.Audio())!=m.Bytes)throw new Exception("WAV");
   File.Delete(m.Audio());File.Delete(m.FileName());
   Console.WriteLine("PASS WPF views, search, edits, encrypted metadata, WAV repair and profile. Inputs: "+(Device.Items.Count-1));
  }
 }
 class AppTest{
  [STAThread]public static int Main(string[] args){
   AppDomain.CurrentDomain.UnhandledException+=(s,e)=>{var ex=e.ExceptionObject as Exception;if(ex!=null)Console.WriteLine("Unhandled "+ex.GetType().Name+" "+ex.Message);};
   try{
    Store.Root=Path.GetFullPath("bin/testdata");
    Store.Settings=Path.Combine(Store.Root,"profile.dat");
    Directory.CreateDirectory(Store.Root);
    Hub.S.user.name="测试用户";Hub.S.templates=new[]{new Template{name="部门周会"}};
    new Application();if(args.Length>0&&args[0]=="--api"){new App().LiveTest();return 0;}new App().Smoke();
    if(args.Length>0&&args[0]=="--formats"){TestFormats();return 0;}
    if(args.Length>0)RunAsr(args[0]);
    return 0;
   }catch(Exception e){Console.WriteLine(e);return 1;}
  }
  sealed class StopOnData : IProgress<int> {
   public CancellationTokenSource Source;
   public void Report(int progress){Source.Cancel();}
  }
  static void TestFormats(){
   Console.OutputEncoding=new System.Text.UTF8Encoding(false);
   string wav=Path.Combine(Store.Root,Guid.NewGuid().ToString()+".wav");
   foreach(string format in new[]{"aac","mp3","m4a","wav"}){
    string src=Path.GetFullPath("bin/fixtures/会议 sample."+format);
    var original=File.ReadAllBytes(src);
    int n=Wave.Import(src,wav);
    using(var stream=File.OpenRead(wav)){
     byte[] header=new byte[44];stream.Read(header,0,44);
     if(n+44!=stream.Length||!System.Linq.Enumerable.SequenceEqual(header,Wave.Header(n))||n<32000*9||n>32000*11)throw new Exception("PCM header or duration");
    }
    var job=new LocalAsr(wav,false,CancellationToken.None);
    if(!job.Job.Wait(60000)||job.Error!=""||!job.Text.Contains("Monday")||!job.Text.Contains("星期三"))throw new Exception("Transcript "+format+" "+job.Error+" "+job.Text);
    Console.WriteLine("PASS {0} {1:F2}s {2}",format,n/(double)Wave.Rate,job.Text.Trim());
    File.Delete(wav);
    using(var cts=new CancellationTokenSource()){
     try{Wave.Import(src,wav,cts.Token,new StopOnData{Source=cts});throw new Exception("Cancelled import completed");}
     catch(OperationCanceledException){}
    }
    if(File.Exists(wav)||Directory.GetFiles(Store.Root,Path.GetFileName(wav)+".*.part").Length>0||
     !System.Linq.Enumerable.SequenceEqual(original,File.ReadAllBytes(src)))throw new Exception("Cancelled file or original changed");
   }
   foreach(string ext in new[]{".MP3",".aac",".m4a",".wav"}){
    var invalid=wav+ext;
    File.WriteAllBytes(invalid,new byte[1024]);
    try{Wave.Import(invalid,wav);throw new Exception("Corruption accepted: "+ext);}
    catch(InvalidDataException){}catch(IOException){}
    if(File.Exists(wav)||Directory.GetFiles(Store.Root,Path.GetFileName(wav)+".*.part").Length>0)throw new Exception("Partial import");
    File.Delete(invalid);
   }
   Console.WriteLine("PASS cancel during conversion, original file integrity and corrupt inputs");
  }
  static void RunAsr(string sample){
   string wav=Path.Combine(Store.Root,Guid.NewGuid().ToString()+".wav");
   int bytes=Wave.Import(sample,wav);
   var watch=System.Diagnostics.Stopwatch.StartNew();
   var s=new LocalAsr(wav,false,CancellationToken.None);
   if(!s.Job.Wait(60000)||s.Error!=""||String.IsNullOrWhiteSpace(s.Text))throw new Exception("ASR failed "+s.Error);
   Console.OutputEncoding=new System.Text.UTF8Encoding(false);
   Console.WriteLine("PASS WAV {0:0.00}s in {1:0.00}s: {2}",bytes/32000.0,watch.Elapsed.TotalSeconds,s.Text);
   string growing=wav+".live";
   using(var output=new FileStream(growing,FileMode.Create,FileAccess.Write,FileShare.Read)){
    output.Write(Wave.Header(0),0,44);output.Flush();
    var live=new LocalAsr(growing,true,CancellationToken.None);
    byte[] src=File.ReadAllBytes(wav);
    for(int i=44;i<src.Length;i+=3200){
     output.Write(src,i,Math.Min(3200,src.Length-i));output.Flush();Thread.Sleep(30);
    }
    for(int j=0;j<100&&live.Text.Length==0&&live.Error=="";j++)Thread.Sleep(50);
    if(live.Text.Length==0)throw new Exception("No partial hypothesis "+live.Error);
    Console.WriteLine("PASS partial before EOF: "+live.Text);
    live.Finish();if(!live.Job.Wait(30000)||live.Text!=s.Text)throw new Exception("Incomplete live recognition "+live.Text);
    Console.WriteLine("PASS live final == file transcription");
   }
   File.Delete(wav);File.Delete(growing);
  }
 }
}
