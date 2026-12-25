using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
namespace XiaoXi {
public static class Store {
 static string baseDir=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
 public static string Settings=Path.Combine(baseDir,"XiaoXiMeeting","session3.dat");
 public static string Root=Path.Combine(baseDir,"XiaoXiMeeting","Library");
 public static void UseExistingLibrary(){
  string old=Path.Combine(baseDir,"ShengJian","Library");
  if(!Directory.Exists(Root)&&Directory.Exists(old)&&Directory.GetFiles(old,"*.sj").Length>0)Root=old;
 }
 public static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=32000000};}
 public static void Save(string path,object value){
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  var data=ProtectedData.Protect(Encoding.UTF8.GetBytes(Json().Serialize(value)),null,DataProtectionScope.CurrentUser);
  File.WriteAllBytes(path+".tmp",data);
  if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);
 }
 public static T Load<T>(string path){
  return Json().Deserialize<T>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser)));
 }

 public static string Legacy=Root;
 public static void SelectAccount(string uid){
  if(!Regex.IsMatch(uid,"^[a-f0-9]{32}$"))throw new Exception("账户数据异常");
  Root=Path.Combine(Path.GetDirectoryName(Settings),"Enterprise",uid);
  Directory.CreateDirectory(Root);
 }
}
}
