using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.InteropServices;

using NAudio.Wave;
using NAudio.Wave.SampleProviders;
namespace XiaoXi {
public static class Wave {
 public const int Rate=32000;
 const int Limit=Rate*3600*12;
 public static int Import(string path,string target,CancellationToken ct=default(CancellationToken),IProgress<int> progress=null){
  ct.ThrowIfCancellationRequested();
  string ext=Path.GetExtension(path).ToLowerInvariant();
  if(ext!=".wav"&&ext!=".aac"&&ext!=".m4a"&&ext!=".mp3")
   throw new IOException("请选择 WAV、AAC、M4A 或 MP3 录音。");
  path=Path.GetFullPath(path);
  if(!File.Exists(path)||new FileInfo(path).Length<12)throw new IOException("文件不存在、为空或不完整。");
  string temp=target+"."+Guid.NewGuid().ToString("N")+".part";
  try{
   int count=ext==".wav"?ImportPcm(path,temp,ct,progress):0;
   if(count==0)count=Decode(path,temp,ct,progress);
   ct.ThrowIfCancellationRequested();
   File.Move(temp,target);
   return count;
  }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 static int Decode(string path,string target,CancellationToken ct,IProgress<int> progress){
  try{
   using(var source=new NAudio.Wave.MediaFoundationReader(path))
   using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
    ct.ThrowIfCancellationRequested();
    output.Write(Header(0),0,44);
    var format=source.WaveFormat;
    bool direct=format.Channels==1&&format.SampleRate==16000&&format.BitsPerSample==16;
    using(var resampler=direct?null:new NAudio.Wave.MediaFoundationResampler(source,new NAudio.Wave.WaveFormat(16000,16,1))){
     NAudio.Wave.IWaveProvider provider=direct?(NAudio.Wave.IWaveProvider)source:resampler;
     // Compressed sources may have approximate duration. Limit by actual decoded samples.
     long estimated=source.Length;
     int bytes=0,previous=-2;
     var block=new byte[Rate];
     while(true){
      ct.ThrowIfCancellationRequested();
      int n=provider.Read(block,0,block.Length);
      if(n==0)break;
      if(n<0||n%2!=0)throw new InvalidDataException("音频数据不完整。");
      if(bytes>Limit-n)throw new InvalidDataException("单次导入最长支持 12 小时。");
      output.Write(block,0,n);bytes+=n;
      int percent=estimated>0?(int)Math.Min(99,100.0*source.Position/estimated):-1;
      if(progress!=null&&percent!=previous){progress.Report(percent);previous=percent;}
     }
     if(bytes==0)throw new InvalidDataException("未读到有效音频，请检查文件是否损坏或受保护。");
     Fix(output);return bytes;
    }
   }
  }catch(OperationCanceledException){throw;}
   catch(InvalidDataException){throw;}
   catch(IOException){throw;}
   catch(Exception ex){
    throw new InvalidDataException("无法解码该录音。请检查文件是否损坏、加密，或 Windows 是否缺少媒体功能。也可以导入 16 kHz 单声道 PCM WAV。",ex);
   }
 }
 // Preserve existing native 16 kHz PCM audio without resampling.
 static int ImportPcm(string path,string target,CancellationToken ct,IProgress<int> progress){
  using(var f=File.OpenRead(path))using(var b=new BinaryReader(f)){
   string hint="WAV 文件头无效或录音不完整。";
   if(b.ReadUInt32()!=0x46464952)throw new IOException(hint);
   b.ReadUInt32();if(b.ReadUInt32()!=0x45564157)throw new IOException(hint);
   bool pcm=false;
   while(f.Position+8<=f.Length){
    uint tag=b.ReadUInt32(),n=b.ReadUInt32();long next=f.Position+n;
    if(next>f.Length)throw new IOException(hint);
    if(tag==0x20746D66&&n>=16){
     pcm=b.ReadUInt16()==1&&b.ReadUInt16()==1&&b.ReadUInt32()==16000&&b.ReadUInt32()==Rate&&b.ReadUInt16()==2&&b.ReadUInt16()==16;
    }
    if(tag==0x61746164&&!pcm)return 0;
    if(tag==0x61746164&&n>Limit)throw new IOException("单次导入最长支持 12 小时。");
    if(tag==0x61746164&&pcm&&n>0&&n%2==0){
     using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write)){
      output.Write(Header((int)n),0,44);byte[] buf=new byte[65536];
      int previous=-1;
      while(f.Position<next){
       ct.ThrowIfCancellationRequested();
       int read=f.Read(buf,0,(int)Math.Min(buf.Length,next-f.Position));
       if(read==0)throw new EndOfStreamException();output.Write(buf,0,read);
       int percent=(int)(output.Length*100L/(44L+n));
       if(progress!=null&&percent!=previous){previous=percent;progress.Report(percent);}
      }
     }
     return (int)n;
    }
    f.Position=next+(n%2);
   }
   throw new IOException(hint);
  }
 }
 public static byte[] Header(int n){
  using(var m=new MemoryStream()) using(var b=new BinaryWriter(m)){
   b.Write(Encoding.ASCII.GetBytes("RIFF")); b.Write(n+36); b.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
   b.Write(16); b.Write((short)1); b.Write((short)1); b.Write(16000); b.Write(Rate);
   b.Write((short)2); b.Write((short)16); b.Write(Encoding.ASCII.GetBytes("data")); b.Write(n); return m.ToArray();
  }
 }
 public static void Fix(FileStream f){
  f.Position=0; f.Write(Header((int)f.Length-44),0,44); f.Position=f.Length; f.Flush();
 }
 public static int Repair(string path){
  using(var f=File.Open(path,FileMode.Open,FileAccess.ReadWrite)){
   if(f.Length<44||f.Length>int.MaxValue-36) return 0;
   Fix(f);return (int)f.Length-44;
  }
 }
}
public sealed class Recorder:IDisposable{
 public static string[] Inputs(){
  var list=new List<string>{"系统默认麦克风"};
  for(int i=0;i<WaveIn.DeviceCount;i++)list.Add(WaveIn.GetCapabilities(i).ProductName);
  return list.ToArray();
 }
 sealed class Channel{
  public IWaveIn dev;
  public BufferedWaveProvider buf;
  ISampleProvider mono;
  public float[] samples=new float[800];
  public Channel(IWaveIn capture,Recorder owner){
   dev=capture;var ext=dev.WaveFormat as WaveFormatExtensible;
   buf=new BufferedWaveProvider(ext==null?dev.WaveFormat:ext.ToStandardWaveFormat()){ReadFully=true,BufferDuration=TimeSpan.FromSeconds(8)};
   var source=buf.ToSampleProvider();
   if(source.WaveFormat.Channels==2)source=new StereoToMonoSampleProvider(source);
   else if(source.WaveFormat.Channels!=1)throw new Exception("请将播放设备设为单声道或立体声。");
   mono=source.WaveFormat.SampleRate==16000?source:new WdlResamplingSampleProvider(source,16000);
   dev.DataAvailable+=(s,e)=>{try{if(!owner.Paused&&!owner.stopping)buf.AddSamples(e.Buffer,0,e.BytesRecorded);}catch(Exception ex){owner.Error=ex.Message;}};
   dev.RecordingStopped+=(s,e)=>{if(!owner.stopping)owner.Error=e.Exception==null?"录音设备已断开":e.Exception.Message;};
  }
  public void Read(){int n=mono.Read(samples,0,samples.Length);if(n<samples.Length)Array.Clear(samples,n,samples.Length-n);}
 }
 readonly List<Channel> channels=new List<Channel>();FileStream file;Thread worker;
 volatile bool stopping;public volatile bool Paused;public volatile int Count,Peak;public volatile string Error;
 public void Start(string path,int device,int mode){
  if(mode!=1)Add(new WaveInEvent{DeviceNumber=device-1,WaveFormat=new WaveFormat(16000,16,1),BufferMilliseconds=40});
  if(mode!=0)Add(new WasapiLoopbackCapture());
  OpenFile(path);
 }
 internal void Add(IWaveIn dev){
  try{channels.Add(new Channel(dev,this));}catch{dev.Dispose();throw;}
 }
 internal void OpenFile(string path){
  file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read);file.Write(Wave.Header(0),0,44);
  foreach(var c in channels)c.dev.StartRecording();
  worker=new Thread(Run){IsBackground=true};worker.Start();
 }
 void Run(){
  try{
   var watch=System.Diagnostics.Stopwatch.StartNew();long tick=150;
   var block=new byte[1600];
   while(!stopping||tick<=watch.ElapsedMilliseconds+100){
    if(!stopping&&tick>watch.ElapsedMilliseconds){Thread.Sleep(5);continue;}
    tick+=50;
    if(Paused){foreach(var c in channels)c.buf.ClearBuffer();continue;}
    foreach(var c in channels)c.Read();
    int peak=0;
    for(int j=0;j<800;j++){
     float v=0;foreach(var c in channels)v+=c.samples[j];
     int value=(int)Math.Min(32767,Math.Max(-32768,v*(channels.Count==1?32767:22000)));
     peak=Math.Max(peak,Math.Abs(value));block[j*2]=(byte)value;block[j*2+1]=(byte)(value>>8);
    }
    Peak=peak;file.Write(block,0,block.Length);Count+=block.Length;
    if(Count%(Wave.Rate*5)==0)Wave.Fix(file);else if(Count%6400==0)file.Flush();
    if(Count>=Wave.Rate*3600*12)throw new IOException("单次录音已达 12 小时。");
   }
  }catch(Exception ex){Error=ex.Message;}
 }
 public void Dispose(){
  stopping=true;
  foreach(var c in channels)try{c.dev.StopRecording();}catch{}
  if(worker!=null)worker.Join();
  foreach(var c in channels)try{c.dev.Dispose();}catch{}
  if(file!=null){try{Wave.Fix(file);}catch(Exception ex){Error=ex.Message;}finally{file.Dispose();file=null;}}
 }
}
}
