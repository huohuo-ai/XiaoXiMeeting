using System;
using System.IO;
using System.Text;
using SherpaOnnx;

// Raw little-endian 16 kHz PCM on stdin. Only the current hypothesis and
// finalized lines travel back to the parent. No socket or temporary audio.
class Speech {
 static string last="";
 static int start;
 static void Emit(string kind,int offset,string value){
  var text=(value??"").Replace('\t',' ').Replace('\n',' ').Replace('\r',' ').Trim();
  Console.WriteLine(kind+"\t"+offset+"\t"+text);Console.Out.Flush();
 }
 static void Drain(OnlineRecognizer recognizer,OnlineStream stream,int samples,bool end){
  while(recognizer.IsReady(stream)){
   recognizer.Decode(stream);
   string text=recognizer.GetResult(stream).Text.Trim();
   if(text!=last){last=text;Emit("P",start,text);}
   if(!end&&recognizer.IsEndpoint(stream)){
    Emit("F",start,text);last="";start=samples/16000;
    recognizer.Reset(stream);
   }
  }
 }
 public static int Main(){
  Console.OutputEncoding=new UTF8Encoding(false);
  try{
   foreach(var node in new[]{"encoder.onnx","decoder.onnx","joiner.onnx","tokens.txt"})
    if(!File.Exists(node))throw new FileNotFoundException("本地模型缺失，请重新安装小西会议。");
   var c=new OnlineRecognizerConfig();
   c.FeatConfig.SampleRate=16000;c.FeatConfig.FeatureDim=80;
   c.ModelConfig.Transducer.Encoder="encoder.onnx";
   c.ModelConfig.Transducer.Decoder="decoder.onnx";
   c.ModelConfig.Transducer.Joiner="joiner.onnx";
   c.ModelConfig.Tokens="tokens.txt";c.ModelConfig.NumThreads=2;
   c.ModelConfig.Provider="cpu";c.DecodingMethod="greedy_search";
   c.EnableEndpoint=1;c.Rule1MinTrailingSilence=2.4f;c.Rule2MinTrailingSilence=1.05f;c.Rule3MinUtteranceLength=30;
   using(var r=new OnlineRecognizer(c))
   using(var s=r.CreateStream())
   using(var input=Console.OpenStandardInput()){
    Emit("R",0,"");
    byte[] bytes=new byte[3200];int total=0;
    for(;;){
     int n=0;
     while(n<bytes.Length){int k=input.Read(bytes,n,bytes.Length-n);if(k==0)break;n+=k;}
     if(n==0)break;
     float[] samples=new float[n/2];
     for(int i=0;i<samples.Length;i++)samples[i]=BitConverter.ToInt16(bytes,2*i)/32768f;
     total+=samples.Length;
     s.AcceptWaveform(16000,samples);Drain(r,s,total,false);
     if(total%16000==0)Emit("T",total/16000,"");
    }
    s.AcceptWaveform(16000,new float[32000]);s.InputFinished();Drain(r,s,total,true);
    Emit("F",start,r.GetResult(s).Text);Emit("D",total/16000,"");
   }
   return 0;
  }catch(Exception e){Emit("E",0,e.GetBaseException().Message);return 2;}
 }
}

