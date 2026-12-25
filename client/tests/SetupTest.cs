using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
class SetupTest {
 static void MakeHandles(System.Windows.Forms.Control c){
  var h=c.Handle;foreach(System.Windows.Forms.Control child in c.Controls)MakeHandles(child);
 }
 static byte[] Hash(string path){using(var alg=SHA256.Create())using(var f=File.OpenRead(path))return alg.ComputeHash(f);}
 [STAThread] public static int Main(string[] args){
  try{
   var assembly=Assembly.LoadFile(Path.GetFullPath(@"bin\XiaoXi-Setup.exe"));
   var type=assembly.GetType("Setup",true);
   string test=Path.GetFullPath(@"bin\testdata\Installed");
   var flags=BindingFlags.Static|BindingFlags.NonPublic;
   using(var form=(System.Windows.Forms.Form)type.GetMethod("CreateForm",flags).Invoke(null,null)){
    MakeHandles(form);
    using(var bmp=new System.Drawing.Bitmap(form.Width,form.Height)){
     form.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,0,bmp.Width,bmp.Height));
     bmp.Save("bin/installer.png",System.Drawing.Imaging.ImageFormat.Png);
    }
   }
   type.GetMethod("Extract",flags).Invoke(null,new object[]{test});
   var files=(string[])type.GetField("files",flags).GetValue(null);
   foreach(var name in files){
    if(!Hash(Path.Combine(test,name)).SequenceEqual(Hash(Path.Combine("bin",name))))throw new Exception("Mismatch: "+name);
   }
   string link=Path.GetFullPath(@"bin\testdata\Test.lnk");
   type.GetMethod("Shortcut",flags).Invoke(null,new object[]{Path.Combine(test,"XiaoXi.exe"),link});
   if(!File.Exists(link))throw new Exception("Shortcut creation failed");
   Console.WriteLine("PASS "+files.Length+" installer files, models, executable and shortcut");return 0;
  }catch(Exception e){Console.WriteLine(e);return 1;}
 }
}


