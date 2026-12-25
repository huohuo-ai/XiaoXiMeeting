using System;
using System.IO;
using NAudio.Wave;
class MakeFixtures {
 static int Main(string[] args){
  NAudio.MediaFoundation.MediaFoundationApi.Startup();
  int errors=0;
  Directory.CreateDirectory("bin/fixtures");
  foreach(string ext in new[]{"mp3","aac","m4a","wav"}){
   try{
    string file=Path.GetFullPath("bin/fixtures/会议 sample."+ext);
    using(var input=new WaveFileReader(args[0]))
    using(var pcm=new MediaFoundationResampler(input,new WaveFormat(ext=="mp3"?44100:48000,16,2))){
     if(ext=="mp3")MediaFoundationEncoder.EncodeToMp3(pcm,file,128000);
     else if(ext=="wav")WaveFileWriter.CreateWaveFile(file,pcm);
     else MediaFoundationEncoder.EncodeToAac(pcm,file,128000);
    }
    Console.WriteLine(ext+" "+new FileInfo(file).Length);
    using(var reader=new MediaFoundationReader(file))
    using(var convert=new MediaFoundationResampler(reader,new WaveFormat(16000,16,1))){
     Console.WriteLine(reader.WaveFormat+" "+reader.TotalTime);
     var bytes=new byte[64000];int read,count=0;
     while((read=convert.Read(bytes,0,bytes.Length))!=0)count+=read;
     Console.WriteLine("decoded bytes="+count);
    }
   }catch(Exception e){Console.WriteLine(e.ToString());errors++;}
  }
  return errors;
 }
}
