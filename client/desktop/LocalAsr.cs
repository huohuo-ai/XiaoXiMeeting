using System;
using System.Text;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

namespace XiaoXi {
 public sealed class LocalAsr {
  readonly object sync=new object();
  readonly StringBuilder lines=new StringBuilder();
  string draft="",failure="";
  public volatile int Seconds,Revision;
  public volatile bool Ready;
  volatile bool complete,finished;
  public string Text{get{lock(sync)return lines.ToString()+draft;}}
  public string Error{get{lock(sync)return failure;}}
  public Task Job{get;private set;}
  public void Finish(){finished=true;}
  void Receive(string message){
   if(String.IsNullOrEmpty(message))return;
   var pieces=message.Split(new[]{'\t'},3);int sec;
   if(pieces.Length!=3||!Int32.TryParse(pieces[1],out sec))return;
   string value=pieces[2].Trim();
   lock(sync){
    switch(pieces[0]){
     case "R":Ready=true;break;
     case "T":Seconds=sec;break;
     case "D":complete=true;Seconds=sec;break;
     case "E":failure=value;break;
     case "P":case "F":
      draft=value==""?"":"["+TimeSpan.FromSeconds(sec).ToString(@"hh\:mm\:ss")+"]  "+value;
      if(pieces[0]=="F"){
       if(draft!="")lines.AppendLine(draft);draft="";
      }
      Revision++;break;
    }
   }
  }
  public LocalAsr(string wav,bool live,CancellationToken ct){
   finished=!live;
   Job=Task.Run(()=>Run(wav,ct));
  }
  void Run(string wav,CancellationToken ct){
   string dir=AppDomain.CurrentDomain.BaseDirectory;
   using(var proc=new Process()){
    proc.StartInfo=new ProcessStartInfo(Path.Combine(dir,"XiaoXi.Speech.exe")){
     UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=dir,
     RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
     StandardOutputEncoding=new UTF8Encoding(false)
    };
    proc.OutputDataReceived+=(s,e)=>Receive(e.Data);
    proc.ErrorDataReceived+=(s,e)=>{};
    try{
     proc.Start();proc.BeginOutputReadLine();proc.BeginErrorReadLine();
     using(ct.Register(()=>{try{if(!proc.HasExited)proc.Kill();}catch{}}))
     using(var input=new FileStream(wav,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,4096,FileOptions.SequentialScan)){
      input.Position=44;
      var dest=proc.StandardInput.BaseStream;
      byte[] buf=new byte[16000];
      for(;;){
       ct.ThrowIfCancellationRequested();
       bool finalRead=finished;
       int n=input.Read(buf,0,buf.Length);
       if(n>0){dest.Write(buf,0,n);continue;}
       if(finalRead)break;
       if(proc.HasExited)throw new IOException("语音引擎提前退出。");
       Thread.Sleep(70);
      }
      dest.Flush();dest.Close();
      proc.WaitForExit();
      if(proc.ExitCode!=0||!complete)throw new IOException("本地引擎运行失败，请检查模型文件并重新转写。");
     }
    }catch(Exception e){
     lock(sync)if(failure=="")failure=ct.IsCancellationRequested?"已取消本地转写。":e.Message;
    }finally{try{if(!proc.HasExited)proc.Kill();}catch{}}
   }
  }
 }
}
