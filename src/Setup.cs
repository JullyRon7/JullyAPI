using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

class Setup {
 const string Title="JullyApi",Id="JullyApi",Exe="JullyApi.exe";
 const string Reg=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\FlectenGateway";
 static string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","FlectenGateway");
 static string Link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),Title+".lnk");
 static string Uninstaller=Path.Combine(Root,"Удалить.exe");
 static void Extract(string dest){
  Directory.CreateDirectory(dest);
  using(var zip=new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("payload"),ZipArchiveMode.Read)){
   foreach(var item in zip.Entries){
    string file=Path.GetFullPath(Path.Combine(dest,item.FullName));
    if(!file.StartsWith(dest+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
    Directory.CreateDirectory(Path.GetDirectoryName(file));
    if(item.Name!="")item.ExtractToFile(file,true);
   }
  }
  if(!File.Exists(Path.Combine(dest,Exe)))throw new InvalidDataException();
 }
 [STAThread] static int Main(string[] args){
  try{
   if(args.Length==1&&args[0]=="/verify"){
    var tmp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
    Extract(tmp);Directory.Delete(tmp,true);return 0;
   }
   if(args.Length==1 && args[0]=="/cleanup"){for(int i=0;i<40;i++){try{File.Delete(Uninstaller);return 0;}catch(IOException){System.Threading.Thread.Sleep(200);}}return 1;}
   if(!Environment.Is64BitOperatingSystem)throw new Exception("Требуется 64-разрядная Windows.");
   bool remove=args.Length==1&&args[0]=="/remove";
   if(MessageBox.Show(remove?"Удалить приложение? Зашифрованные настройки сохранятся.":"Установить "+Title+" для текущего пользователя?\n\n"+Root,Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return 0;
   if(Process.GetProcessesByName(Id).Length!=0||Process.GetProcessesByName("FlectenGateway").Length!=0)throw new Exception("Завершите работу JullyApi или Flecten API Gateway через меню в трее и повторите.");
   if(remove){
    using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))key.DeleteValue(Id,false);
    File.Delete(Link);
    using(var zip=new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("payload"),ZipArchiveMode.Read)){
     foreach(var item in zip.Entries)if(item.Name!="")File.Delete(Path.Combine(Root,item.FullName));
    }
    Registry.CurrentUser.DeleteSubKeyTree(Reg,false);
    var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".exe");
    File.Copy(Uninstaller,temp);Process.Start(temp,"/cleanup");
    return 0;
   }
   Extract(Root);
   string target=Path.Combine(Root,Exe);
   File.Copy(Application.ExecutablePath,Uninstaller,true);
   dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
   dynamic link=shell.CreateShortcut(Link);link.TargetPath=target;link.WorkingDirectory=Root;link.IconLocation=target+",0";link.Save();
   using(var run=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
    if(run.GetValue("FlectenGateway")!=null){
     run.SetValue(Id,"\""+target+"\" --tray");run.DeleteValue("FlectenGateway",false);
    }
   }
   using(var old=Registry.CurrentUser.OpenSubKey(Reg)){
    if(old!=null && (string)old.GetValue("DisplayName")=="Flecten API Gateway"){
     File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"Flecten API Gateway.lnk"));
     foreach(string ext in new[]{".exe",".dll",".deps.json",".runtimeconfig.json"})File.Delete(Path.Combine(Root,"FlectenGateway"+ext));
    }
   }
   using(var k=Registry.CurrentUser.CreateSubKey(Reg)){
    k.SetValue("DisplayName",Title);k.SetValue("DisplayVersion","1.5.1");
    k.SetValue("DisplayIcon",target);k.SetValue("UninstallString","\""+Uninstaller+"\" /remove");
   }
   if(MessageBox.Show("Установка завершена. Запустить приложение?",Title,MessageBoxButtons.YesNo)==DialogResult.Yes)Process.Start(target);
   return 0;
  }catch(Exception e){if(args.Length==0||args[0]!="/verify")MessageBox.Show(e.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
 }
}








