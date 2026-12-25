using System;
using System.IO;
using System.IO.Compression;
using XiaoXi;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;
[assembly:AssemblyTitle("小西会议安装程序")]
[assembly:AssemblyVersion("3.0.0.0")]
class Setup {
 const string Name="小西会议";
 const string Reg=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\XiaoXiDesktop";
 static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","XiaoXi");
 static readonly string Exe=Path.Combine(Root,"XiaoXi.exe");
 static readonly string Manager=Path.Combine(Root,"Maintenance.exe");
 static readonly string Link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),Name+".lnk");
 static void Available(){
  Mutex m;
  if(Mutex.TryOpenExisting(@"Local\ShengJianDesktop_10",out m)){m.Dispose();throw new Exception("请先退出正在运行的小西会议。");}
 }
 static void Shortcut(string target,string link){
  dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
  dynamic sc=shell.CreateShortcut(link);sc.TargetPath=target;
  sc.WorkingDirectory=Path.GetDirectoryName(target);sc.Description=Name;sc.IconLocation=target+",0";sc.Save();
 }

 static readonly string[] files={"XiaoXi.exe","XiaoXi.Speech.exe","Maintenance.exe","sherpa-onnx-c-api.dll","sherpa-onnx.dll","onnxruntime.dll","encoder.onnx","decoder.onnx","joiner.onnx","tokens.txt","license.txt","licenseASR.txt","mit.txt","notices.txt","ThirdParty.txt","NAudio.dll","NAudio-LICENSE.txt"};
 internal static void Extract(string dir){
  Directory.CreateDirectory(dir);
  using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
  using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
   foreach(var name in files){
    var e=zip.GetEntry(name);if(e==null)throw new IOException("安装包不完整，请重新下载。");
    var path=Path.Combine(dir,name);
    e.ExtractToFile(path+".new",true);
    if(new FileInfo(path+".new").Length!=e.Length)throw new IOException("文件解压失败。");
   }
   foreach(var name in files){
    var path=Path.Combine(dir,name);
    if(File.Exists(path))File.Replace(path+".new",path,null);else File.Move(path+".new",path);
   }
  }
 }
 static void Install(){
  Available();
  Extract(Root);
  
  Directory.CreateDirectory(Path.GetDirectoryName(Link));Shortcut(Exe,Link);
  using(var key=Registry.CurrentUser.CreateSubKey(Reg)){
   key.SetValue("DisplayName",Name);key.SetValue("DisplayVersion","3.0.0");
   key.SetValue("DisplayIcon",Exe);key.SetValue("InstallLocation",Root);
   key.SetValue("UninstallString","\""+Manager+"\" /uninstall");
   key.SetValue("NoModify",1);key.SetValue("NoRepair",1);
  }
 }
 static void Uninstall(){
  Available();
  if(MessageBox.Show("卸载小西会议？本机会保留会议记录和录音，并清除本版本的登录信息。",Name,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
  File.Delete(Link);
  foreach(string name in files)if(name!="Maintenance.exe")File.Delete(Path.Combine(Root,name));
  File.Delete(Store.Settings);
  using(var parent=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall",true)){if(parent!=null)parent.DeleteSubKey("XiaoXiDesktop",false);}
  MessageBox.Show("已卸载小西会议。原有录音与文字记录已保留。",Name);
  // A separate copy removes the fixed maintenance executable once this process exits.
  var temp=Path.Combine(Path.GetTempPath(),"XiaoXi-"+Guid.NewGuid().ToString("N")+".exe");
  File.Copy(Application.ExecutablePath,temp);
  Process.Start(temp,"/finish");
 }
 static void Finish(){
  for(int n=0;n<30;n++){
   try{
    if(Registry.CurrentUser.OpenSubKey(Reg)!=null||File.Exists(Exe))return;
    File.Delete(Manager);
    if(Directory.Exists(Root)&&Directory.GetFileSystemEntries(Root).Length==0)Directory.Delete(Root);
    return;
   }catch(IOException){Thread.Sleep(250);}catch(UnauthorizedAccessException){Thread.Sleep(250);}
  }
 }
 [STAThread] public static void Main(string[] args){
  Application.EnableVisualStyles();
  try{
   if(args.Length==1&&args[0]=="/uninstall"){Uninstall();return;}
   if(args.Length==1&&args[0]=="/finish"){Finish();return;}

   if(Assembly.GetExecutingAssembly().GetManifestResourceInfo("payload.zip")==null){Uninstall();return;}
   Application.Run(CreateForm());
  }catch(Exception e){MessageBox.Show(e.Message,Name);}
 }
 static Form CreateForm(){
  var f=new Form{Text="小西会议 3.0 · 企业版",ClientSize=new Size(535,295),FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterScreen,MaximizeBox=false,MinimizeBox=false,BackColor=Color.White,Font=new Font("Microsoft YaHei UI",10),Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)};
  var c=Color.FromArgb(8,124,104);
  var h=new Label{Text="小西会议   /   企业版 3.0",Font=new Font(f.Font.FontFamily,17,FontStyle.Bold),ForeColor=c,Left=30,Top=28,Width=470,Height=48};
  var p=new Label{Text="内含中英双语本地识别模型，安装后使用企业账号登录。\n\n服务器  huiyi.xiya3333.com\n会议文字会自动同步。录音归档取决于公司策略。\n旧版会议仅在您主动选择迁移后同步。",Left=32,Top=88,Width=472,Height=130};
  var ok=new Button{Text="安装小西会议",Left=315,Top=232,Width=180,Height=42,BackColor=c,ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
  bool busy=false,done=false;
  f.Controls.AddRange(new Control[]{h,p,ok});f.FormClosing+=(s,e)=>{e.Cancel=busy;};
  ok.Click+=async delegate{
   if(done){Process.Start(Exe);f.Close();return;}
   busy=true;ok.Enabled=false;ok.Text="正在安装…";
   try{await System.Threading.Tasks.Task.Run(()=>Install());done=true;ok.Text="打开小西会议";h.Text="安装完成";p.Text="请确认公司服务端已部署。首次登录需要联网。";}
   catch(Exception ex){MessageBox.Show(ex.Message,Name);ok.Text="重试安装";}
   finally{busy=false;ok.Enabled=true;}
  };return f;
 }
}
